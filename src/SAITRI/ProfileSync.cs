using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AtriKeys
{
    // The profile reader stays one-way. Only an explicit request in the key
    // editor goes through SaiKeySync. Handbooks and usage stay independent.
    internal static class ProfileSync
    {
        private static readonly string PreferencePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SAI2同步.ini");
        private static DispatcherTimer timer;
        private static Dispatcher dispatcher;
        private static bool started, checkedOnce, polling;
        private static int generation;
        internal static bool Editing;
        internal static bool Busy { get; private set; }
        internal static bool Dismissed { get; private set; }
        internal static bool KeepCommands { get; private set; }
        internal static string Source { get; private set; }
        internal static bool Linked { get { return !String.IsNullOrEmpty(Source); } }
        internal static SaiProfile Current { get; private set; }
        internal static List<SaiProfile> Candidates = new List<SaiProfile>();
        internal static string Error { get; private set; }
        internal static string SyncError { get; private set; }
        internal static event Action Changed, StatusChanged;

        internal static void Start()
        {
            if (started) return;
            started = true;
            dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                if (File.Exists(PreferencePath))
                    foreach (string line in File.ReadAllLines(PreferencePath, Encoding.UTF8))
                    {
                        if (line.StartsWith("Folder=",StringComparison.Ordinal)) Source = line.Substring(7);
                        if (line == "Dismissed=1") Dismissed = true;
                        if (line == "Commands=1") KeepCommands = true;
                    }
            }
            catch (Exception e)
            {
                if (!StorageError(e)) throw;
                Error = "无法读取上次的关联设置。";
            }
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += delegate { Poll(false); };
            if (Linked)
            {
                // Do not attribute any keys to the bundled examples while loading the linked file.
                GuideData.ChangeProfile(null, true, KeepCommands, null);
                if (DrawingApps.IsSai) { timer.Start(); Poll(true); }
            }
        }

        internal static void SwitchApp()
        {
            if (!started) return;
            // A read from a cloud-backed folder may finish well after a round trip
            // through another app. Preserve the last SAI projection but retire that read.
            generation++;
            timer.Stop();
            if (Busy && !Linked) checkedOnce=false;
            Busy=polling=false;
            if (DrawingApps.IsSai && Linked)
            {
                timer.Start();
                Poll(true);
            }
        }

        internal static void Stop()
        {
            SaiKeySync.Stop();
            if (timer != null) timer.Stop();
            generation++;
            started = false;
        }

        private static bool StorageError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
                ex is ArgumentException || ex is NotSupportedException || ex is InvalidDataException || ex is FormatException;
        }

        private static void Notify()
        {
            var notify = StatusChanged;
            if (notify != null) notify();
        }

        private static bool Save(string folder, bool dismiss, bool commands)
        {
            try
            {
                string data = "Folder=" + (folder ?? "") + "\r\nDismissed=" + (dismiss ? "1" : "0") +
                    "\r\nCommands=" + (commands ? "1" : "0") + "\r\n";
                GuideData.WriteTextAtomically(PreferencePath, data);
                Source = folder;
                KeepCommands = commands;
                Dismissed = dismiss;
                Error = null;
                return true;
            }
            catch (Exception ex)
            {
                if (!StorageError(ex)) throw;
                Error = "无法保存关联，请检查 SAITRI 目录的写入权限。";
                Notify();
                return false;
            }
        }

        internal static void Dismiss()
        {
            if (!DrawingApps.IsSai) return;
            if (!Save(Source,true,KeepCommands)) Dismissed = true;
            Notify();
        }

        internal static void CheckOnDemand()
        {
            if (DrawingApps.IsSai && started && !Linked && !Busy && !checkedOnce) Detect(null);
        }

        // Move OneDrive and removable-drive IO away from the UI thread. Tokens prevent a
        // pending read from restoring a profile after a disconnect or another selection.
        private static void Read<T>(Func<T> work, Action<T> done, bool automatic, bool linkedRead = false)
        {
            int token = ++generation;
            if (automatic) polling = true;
            else
            {
                polling = false;
                Busy = true;
                Error = null;
                Notify();
            }
            var ui = dispatcher;
            Task.Run(work).ContinueWith(task => {
                var fault = task.Exception;
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (!started || !DrawingApps.IsSai || token != generation) return;
                    Busy = polling = false;
                    if (Editing && linkedRead) { if (!automatic) Notify(); return; }
                    if (fault != null)
                    {
                        if (linkedRead) SyncError = Current == null ? "暂时无法读取配置，稍后自动重试。" : "读取中断，已保留上次的同步结果。";
                        else Error = "无法读取完整配置，请选择 SAIv2 的 settings 文件夹。";
                    }
                    else done(task.Result);
                    if (!automatic || fault != null) Notify();
                }));
            });
        }

        internal static void Detect(string folder)
        {
            if (!DrawingApps.IsSai || !started || Busy || SaiKeySync.Writing) return;
            checkedOnce = true;
            Candidates.Clear();
            string remembered = StudioPreferences.Current.BrushLibrary;
            Read(() => String.IsNullOrEmpty(folder) ? DetectLibraries(remembered) :
                new List<SaiProfile> { SaiProfile.Load(folder) }, profiles => {
                    Candidates = profiles.Where(p => !String.Equals(Source,p.SettingsPath,StringComparison.OrdinalIgnoreCase)).ToList();
                    if (profiles.Count == 0) Error = "未发现 SAI2 配置。可手动选择 settings 文件夹。";
                    else if (Candidates.Count == 0 && Linked) Poll(true);
                }, false);
        }

        private static List<SaiProfile> DetectLibraries(string remembered)
        {
            var profiles = SaiProfile.Detect();
            if (!String.IsNullOrWhiteSpace(remembered) &&
                !profiles.Any(p => String.Equals(p.SettingsPath,remembered,StringComparison.OrdinalIgnoreCase)))
            {
                try { profiles.Add(SaiProfile.Load(remembered)); }
                catch (Exception ex) { if (!StorageError(ex)) throw; }
            }
            return profiles;
        }

        internal static void Link(SaiProfile candidate, bool keep)
        {
            if (!DrawingApps.IsSai || !started || Busy || SaiKeySync.Writing || candidate == null) return;
            Read(() => SaiProfile.Load(candidate.SettingsPath), profile => {
                var edits = ReadEdits(profile);
                if (edits == null || !Save(profile.SettingsPath,true,keep)) return;
                Candidates.Clear();
                timer.Start();
                Apply(profile,edits);
            }, false);
        }

        private static Dictionary<string,ShortcutEntry> ReadEdits(SaiProfile profile)
        {
            try { return GuideData.LoadProfileEdits(profile.SettingsPath); }
            catch (Exception ex)
            {
                if (!StorageError(ex)) throw;
                SyncError = "无法读取本地工具键编辑，已暂停更新。";
                Notify();
                return null;
            }
        }

        internal static void Disconnect()
        {
            if (!DrawingApps.IsSai || !Linked || SaiKeySync.Writing || !Save(null,true,false)) return;
            generation++;
            timer.Stop();
            Busy = polling = false;
            Candidates.Clear();
            if (Current != null) Candidates.Add(Current);
            Apply(null,null);
            if (Candidates.Count == 0) Detect(null);
        }

        internal static void SetCommands(bool keep)
        {
            if (!DrawingApps.IsSai || !Linked || !Save(Source,true,keep)) return;
            GuideData.SetCommands(keep);
            FireChanged();
        }

        internal static void Poll(bool force)
        {
            if (!DrawingApps.IsSai || !Linked || Busy || Editing || SaiKeySync.Writing || (!force && polling)) return;
            string folder = Source;
            var previous = Current;
            Read(() => !force && previous != null && !previous.HasChanged() ? previous : SaiProfile.Load(folder), profile => {
                if (previous == null || !previous.RefreshStamp(profile))
                {
                    var edits = ReadEdits(profile);
                    if (edits != null) Apply(profile,edits);
                }
                else if (SyncError != null)
                {
                    SyncError = null;
                    Notify();
                }
            }, !force,true);
        }

        internal static void AcceptKeyUpdate(SaiProfile profile)
        {
            if (!Linked || !DrawingApps.IsSai || !String.Equals(profile.SettingsPath,Source,StringComparison.OrdinalIgnoreCase)) return;
            generation++;
            polling = false;
            var edits = ReadEdits(profile);
            if (edits != null) Apply(profile,edits);
        }

        private static void Apply(SaiProfile profile, Dictionary<string,ShortcutEntry> edits)
        {
            Current = profile;
            SyncError = null;
            SaiKeySync.Attach(profile);
            GuideData.ChangeProfile(profile,Linked,KeepCommands,edits);
            FireChanged();
        }

        private static void FireChanged()
        {
            var changed = Changed;
            if (changed != null) changed();
            Notify();
        }
    }

    internal static partial class GuideData
    {
        private static SaiProfile sourceProfile;
        private static bool linked, keepCommands;
        private static Dictionary<string,ShortcutEntry> overrides;
        private static List<ShortcutEntry> profileView;
        private static readonly HashSet<string> CommandTitles = new HashSet<string> {
            "魔棒", "套索", "矩形选区", "反选", "收缩选区 1 px", "扩展选区 1 px", "取消选区", "显示选区边缘"
        };
        // These exact 3.0 samples were renamed in the bundled guide. An old
        // untouched table must not mask the actual Q/R/Y assignments on link.
        private static readonly HashSet<string> EarlierSamples = new HashSet<string> {
            "绘画\tQ\t纸纹起稿\t用带纸纹的浅线找头型、发束和衣褶的大走向。\t草稿 草图 铅笔 起形 qigao caogao sketch pencil",
            "绘画\tR\t叠色马克\t同色叠两笔会加深，适合分层画发束或衣褶阴影。\t半透明 马克笔 叠涂 平涂 上色 阴影 marker diese",
            "绘画\tY\t明暗塑形\t用平笔顺着发束或布料走向铺明暗，留下刷毛纹。\t平刷 明暗塑型 纹理 上色 阴影 mingan shaping bristle"
        };

        // The filename is tied to the selected profile, never to a brush name or a SAI path.
        internal static string OverrideFile(string source)
        {
            using (var sha = SHA256.Create())
            {
                byte[] id = sha.ComputeHash(Encoding.UTF8.GetBytes(source.ToUpperInvariant()));
                string tag = BitConverter.ToString(id,0,10).Replace("-","");
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SAI2手册-" + tag + ".tsv");
            }
        }

        internal static Dictionary<string,ShortcutEntry> LoadProfileEdits(string source)
        {
            string path = OverrideFile(source);
            var data = new Dictionary<string,ShortcutEntry>();
            if (!File.Exists(path)) return data;
            foreach (string line in File.ReadAllLines(path,Encoding.UTF8))
            {
                if (String.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                string[] parts = line.Split('\t');
                if (parts.Length != 1 && parts.Length != 6) throw new InvalidDataException();
                data[parts[0]] = parts.Length == 1 ? null : new ShortcutEntry(parts.Skip(1).ToArray());
            }
            return data;
        }

        internal static void ChangeProfile(SaiProfile profile,bool isLinked,bool commands,Dictionary<string,ShortcutEntry> edits)
        {
            sourceProfile = profile;
            linked = isLinked;
            overrides = edits;
            SetCommands(commands);
        }

        internal static void SetCommands(bool commands)
        {
            keepCommands = commands;
            if (DrawingApps.IsSai) SetDocument(document);
        }

        internal static void RefreshKeyBindings()
        {
            if (DrawingApps.IsSai && linked) SetDocument(document);
        }

        private static string[] Fields(ShortcutEntry item)
        {
            return new [] { item.Category,item.Keys,item.Title,item.Detail,item.Aliases };
        }

        private static void CommitProfileEdit(ShortcutEntry original, CatalogLine replacement)
        {
            if (!DrawingApps.IsSai || profileView == null || !profileView.Contains(original) || sourceProfile == null)
                throw new InvalidOperationException("配置已更新。请返回手册重新选择该工具。");
            var next = new Dictionary<string,ShortcutEntry>(overrides);
            var edit = replacement == null ? null : replacement.Entry;
            if (edit != null)
            {
                if (profileView.Any(e => e.Sources == null && (KeyIdentity(e.Keys) == KeyIdentity(edit.Keys) ||
                        Normalize(e.Title) == Normalize(edit.Title))))
                    throw new InvalidOperationException("名称或键位已由手动条目使用。请先编辑该条目。");
                // Editing a description or alias must not freeze a key that still follows SAI.
                if (KeyIdentity(edit.Keys) == KeyIdentity(original.SourceKeys))
                {
                    var fields = Fields(edit);
                    fields[1] = "";
                    edit = new ShortcutEntry(fields);
                }
            }
            foreach (string id in original.Sources) next[id] = edit;
            var text = new StringBuilder("# SAITRI per-profile overrides v1\r\n");
            foreach (var pair in next.OrderBy(p => p.Key,StringComparer.Ordinal))
            {
                text.Append(pair.Key);
                if (pair.Value != null) text.Append('\t').Append(String.Join("\t",Fields(pair.Value)));
                text.AppendLine();
            }
            WriteTextAtomically(OverrideFile(sourceProfile.SettingsPath),text.ToString());
            overrides = next;
            SetDocument(document);
        }

        private static string SafeField(string value)
        {
            return (value ?? "").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
        }

        private static string KeyIdentity(string keys)
        {
            int chord;
            return ShortcutUsage.TryParseChord(keys,out chord) ? chord.ToString(System.Globalization.CultureInfo.InvariantCulture) :
                Normalize(keys).Replace(" ","");
        }

        private static IEnumerable<SaiTool> MappedTools(SaiProfile profile)
        {
            foreach (var tool in profile.Tools) yield return tool;
            foreach (var group in profile.Groups)
                yield return new SaiTool { TargetId = -group.Id, Kind = "group", Keys = group.Keys,
                    Name = "切换到" + group.Name, Group = "切换分组" };
        }

        // The full hint must make sense without the sample image. Keep the study's
        // short caption and let searches for the previous brush name find its successor.
        private static readonly Dictionary<string,string[]> IllustrationHints = new Dictionary<string,string[]> {
            { "起稿铅笔", new[] { "用浅线找头颈和发束的走向，只压实选中的轮廓。", "素描铅笔 草图 起形 纸纹 qigao caogao sketch pencil" } },
            { "轮廓勾线", new[] { "画长发时从旧线内轻落笔，在接缝前恢复原线宽。", "长弧勾线 柔锋主线 线稿 描线 长线 接笔 gouxian xiangao lineart" } },
            { "眼线睫毛", new[] { "从眼线里起笔，向外轻挑收尖。画下睫毛时缩小笔径。", "内轮廓 细节 眼睛 勾线 yanxian jiemao eyeliner lashes" } },
            { "底色平涂", new[] { "分层铺实头发、皮肤和衣服的底色，关掉线稿检查白缝。", "硬边铺色 填色 上色 赛璐璐 色块 puse pingtu flat" } },
            { "阴影扁笔", new[] { "顺着发束或衣褶压下扁锋，转弯时逐渐提笔，留出亮面。", "扁锋塑形 明暗 暗面 硬边 投影 厚涂 yinying suxing shadow" } },
            { "半透明叠色", new[] { "薄铺一遍肤色或衣褶阴影，提笔后只在中心叠第二层。", "薄涂叠色 罩染 局部加深 上色 马克笔 diese marker glaze" } },
            { "混色水彩", new[] { "取明暗之间的肤色，在同一层沿面颊交界短扫。", "柔边水彩 皮肤 肤色过渡 混合 shuicai hunse watercolor blend" } },
            { "柔边喷枪", new[] { "在肤色上轻扫一层，再给面颊中心补一点暖色，避开眼线。", "柔光喷枪 喷笔 环境色 皮肤 光晕 penqiang airbrush blush" } },
            { "边缘模糊", new[] { "在同一层沿明暗交界短扫一段，保留两端的硬边。", "局部晕染 软化 柔边 过渡 晕开 mohu yunran blur" } },
            { "双线发丝", new[] { "沿卷发走向挑出一两缕碎发，错开相邻发束的起笔位置。", "主次发丝 头发 发梢 游丝 fasi hair strands" } },
            { "头发高光", new[] { "在剪贴层顺着头顶弧度短扫几段，让亮带在卷发转折处断开。", "碎光扁笔 发光 亮面 分段高光 gaoguang hair highlight" } },
            { "虹膜光点", new[] { "在虹膜上方建剪贴层，沿下缘轻扫，留出瞳孔和主高光。", "眼睛 眼神光 碎光 眼部细节 hongmo guangdian iris sparkle" } }
        };

        private static ShortcutEntry ProfileEntry(SaiTool tool,string title,string key,string group,
            Dictionary<string,ShortcutEntry> builtins)
        {
            string[] hint;
            if (tool.IsBrush && IllustrationHints.TryGetValue(title,out hint))
            {
                foreach (int index in BrushPack.Default.Order)
                {
                    var study = BrushStudy.All[index];
                    if (study.Name != title || MeasuredBrush.Recipes[index].Kind != tool.Kind) continue;
                    ShortDetails[hint[0]] = study.Character;
                    string words = (group + " " + tool.Kind + " " + BrushPack.Default.Name + " " + hint[1]).Trim();
                    return new ShortcutEntry(new[] { "绘画",key,title,hint[0],words,study.Character });
                }
            }
            ShortcutEntry example;
            bool known = builtins.TryGetValue(title,out example) && !CommandTitles.Contains(title);
            string detail = tool.TargetId < 0 ? "切换 SAI2 工具分组" : known ? example.Detail : (group.Length == 0 ? "SAI2" : group) +
                (tool.IsBrush && tool.Size > 0 ? " · " + tool.Size.ToString("0.##") + " px" : " · 工具");
            string aliases = (group + " " + SafeField(tool.Kind) + " " + (known ? example.Aliases : "")).Trim();
            return new ShortcutEntry(new[] { known ? example.Category :
                (group.Length == 0 || group.StartsWith("#") ? "SAI2" : group), key,title,detail,aliases });
        }

        private static void RebuildProfileView()
        {
            if (profileView != null)
                foreach (var hint in IllustrationHints.Values) ShortDetails.Remove(hint[0]);
            profileView = null;
            if (!DrawingApps.IsSai || !linked) return;
            var local = document.Where(row => row.Entry != null).Select(row => row.Entry).ToList();
            var builtins = DefaultLines().Select(line => new CatalogLine(line).Entry)
                .Where(e => e != null).ToDictionary(e => e.Title,StringComparer.Ordinal);
            var manual = new List<ShortcutEntry>();
            var commands = new List<ShortcutEntry>();
            foreach (var item in local)
            {
                if (EarlierSamples.Contains(String.Join("\t",Fields(item)))) continue;
                ShortcutEntry example;
                if (builtins.TryGetValue(item.Title,out example) && Fields(item).SequenceEqual(Fields(example)))
                {
                    if (keepCommands && CommandTitles.Contains(item.Title)) commands.Add(item);
                }
                else manual.Add(item);
            }
            var occupied = new HashSet<string>(manual.Select(e => KeyIdentity(e.Keys)));
            var names = new HashSet<string>(manual.Select(e => Normalize(e.Title)));
            var result = new List<ShortcutEntry>();
            if (sourceProfile != null)
            {
                var runtime = SaiKeySync.Active(sourceProfile).ToList();
                var liveTools = runtime.Where(e => e.Id != 0).GroupBy(e => e.Id).ToDictionary(g => g.Key,g => g.First());
                var synced = SaiKeySync.Entries.Where(e => e.Mode == KeyMode.Applied).ToDictionary(e => e.Id);
                var generated = new Dictionary<string,ShortcutEntry>();
                var visited = new HashSet<int>();
                foreach (var tool in MappedTools(sourceProfile))
                {
                    if (!visited.Add(tool.TargetId)) continue;
                    string title = SafeField(tool.Name);
                    string key = SafeField(tool.Keys);
                    SaiKeyBinding binding;
                    bool mapped = liveTools.TryGetValue(tool.TargetId,out binding);
                    if (mapped) key = SaiKeyBinding.Label(binding.After);
                    else mapped = synced.TryGetValue(tool.TargetId,out binding) && binding.Kind == tool.Kind &&
                        (tool.TargetId < 0 ? "切换到" + binding.Name : binding.Name) == title &&
                        SaiProfile.KeyName(binding.After) == key;
                    string group = SafeField(tool.Group);
                    string id = tool.TargetId + "-" + Convert.ToBase64String(Encoding.UTF8.GetBytes(tool.Kind + "\n" + title));
                    ShortcutEntry item;
                    if (!overrides.TryGetValue(id,out item))
                    {
                        int chord;
                        if (title.Length == 0 || !ShortcutUsage.TryParseChord(key,out chord)) continue;
                        item = ProfileEntry(tool,title,key,group,builtins);
                    }
                    else if (item != null)
                    {
                        var fields = Fields(item);
                        if (fields[1].Length == 0 || mapped)
                        {
                            int chord;
                            if (!ShortcutUsage.TryParseChord(key,out chord)) continue;
                            fields[1] = key;
                        }
                        item = new ShortcutEntry(fields);
                    }
                    if (item == null || occupied.Contains(KeyIdentity(item.Keys)) || names.Contains(Normalize(item.Title))) continue;
                    item.Synced = mapped;
                    item.SourceKeys = key;
                    // Keep different functions on the same shortcut visible. Collapse identical
                    // names/keys across tabs and store the edit against every contributing tool.
                    string identity = Normalize(item.Title) + "\t" + KeyIdentity(item.Keys);
                    ShortcutEntry first;
                    if (!generated.TryGetValue(identity,out first))
                    {
                        first = item;
                        first.Sources = new List<string>();
                        generated.Add(identity,first);
                        result.Add(first);
                    }
                    first.Sources.Add(id);
                }
                foreach (var command in runtime.Where(e => e.Id == 0))
                    result.Add(new ShortcutEntry(new[] { "命令映射", SaiKeyBinding.Label(command.After), command.Name,
                        "SATRI 运行时触发 " + SaiKeyBinding.Label(command.Before), "SAI2 映射" }) { Mapping = command });
            }
            result.AddRange(manual);
            foreach (var item in commands)
                if (!result.Any(row => KeyIdentity(row.Keys) == KeyIdentity(item.Keys))) result.Add(item);
            profileView = result;
        }
    }

    internal sealed partial class StudioWindow
    {
        private Border profileNotice;
        private TextBlock profileNoticeDetail;
        private StackPanel profileSection;
        private bool includeCommandExamples;

        private void AttachProfileUi()
        {
            includeCommandExamples = ProfileSync.KeepCommands;
            ProfileSync.StatusChanged += UpdateProfileUi;
            ProfileSync.Changed += ProfileChanged;
            Closed += delegate {
                ProfileSync.StatusChanged -= UpdateProfileUi;
                ProfileSync.Changed -= ProfileChanged;
                ProfileSync.Editing = false;
            };
            if (!ProfileSync.Dismissed) ProfileSync.CheckOnDemand();
            UpdateProfileUi();
        }

        private void ProfileChanged()
        {
            if(currentPage=="orbit"&&orbitPage!=null&&DrawingApps.IsSai)orbitPage.Reload(false);
            RefreshSaiKeyButton();
            if (!DrawingApps.IsSai) return;
            includeCommandExamples = ProfileSync.KeepCommands;
            if (catalogRows != null && !CatalogEditing)
            {
                RebuildCatalogCategories();
                RenderCatalog(false,null);
            }
            RefreshCustomGallery();
            if(libraryRoot!=null&&materialTab==0)ReadMaterials(0);
            if (currentPage == "brushes") RefreshBrushKeys();
            RefreshCurrentPage();
        }

        private void BuildProfileNotice(Panel parent)
        {
            var panel = new StackPanel { Margin = new Thickness(13,10,8,12) };
            var heading = new DockPanel();
            var dismiss = MakeButton("暂不提示导入", GuideIcons.Get("close",Muted,14), Transparent,Hover,Transparent,23,23);
            dismiss.ToolTip = "关闭提示，稍后可在设置中导入";
            dismiss.Click += delegate { ProfileSync.Dismiss(); };
            DockPanel.SetDock(dismiss,Dock.Right);
            heading.Children.Add(dismiss);
            var title = Label("发现 SAI2 配置",13,Ink,FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(title);
            panel.Children.Add(heading);
            profileNoticeDetail = Label("",12,Muted,FontWeights.Normal);
            profileNoticeDetail.Margin = new Thickness(0,3,0,11);
            panel.Children.Add(profileNoticeDetail);
            var review = ProfileButton("查看配置",78,false,ShowProfileSettings);
            review.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(review);
            profileNotice = new Border { Child = panel, Background = Paper, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Margin = new Thickness(1,0,1,12), Visibility = Visibility.Collapsed };
            parent.Children.Add(profileNotice);
        }

        private void RefreshProfileNotice()
        {
            if (profileNotice == null) return;
            var options = ProfileSync.Candidates;
            bool show = DrawingApps.IsSai && !preferences.Collapsed && !ProfileSync.Linked && !ProfileSync.Dismissed &&
                currentPage != "settings" && options.Count > 0;
            profileNotice.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            profileNoticeDetail.Text = options.Count == 1 ? options[0].Groups.Count + " 个分组 · " +
                options[0].ToolCount + " 个工具" : options.Count + " 份配置可供选择";
        }

        private void ShowProfileSettings()
        {
            Navigate("settings");
            Dispatcher.InvokeAsync(delegate {
                if(currentPage!="settings"||profileSection==null||!profileSection.IsVisible)return;
                var page=(ScrollViewer)sections["settings"].View;
                double y=profileSection.TranslatePoint(new Point(),(FrameworkElement)page.Content).Y;
                page.ScrollToVerticalOffset(Math.Max(0,y-68));
                Rise(profileSection,4,.65);
            },System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void BuildProfileSection(StackPanel page)
        {
            profileSection = SettingsSection(page,"SAI2 配置");
            UpdateProfileUi();
        }

        private static Button ProfileButton(string caption,double width,bool primary,Action click)
        {
            var button = MakeButton(caption,Label(caption,12.5,primary ? OnPrimary : Ink,FontWeights.Medium),
                primary ? Primary : Surface,primary ? PrimaryHover : Hover,primary ? Transparent : Frame,width,30);
            button.Click += delegate { click(); };
            return button;
        }

        private sealed class OwnerHandle : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            internal OwnerHandle(Window window) { Handle = new WindowInteropHelper(window).Handle; }
        }

        private void SelectSaiFolder()
        {
            using (var dialog = new Forms.FolderBrowserDialog {
                Description = "选择 SAI2 的 settings 文件夹或它的上级目录", ShowNewFolderButton = false,
                SelectedPath = ProfileSync.Source ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (dialog.ShowDialog(new OwnerHandle(this)) == Forms.DialogResult.OK)
                    ProfileSync.Detect(dialog.SelectedPath);
            }
        }

        private void UpdateProfileUi()
        {
            RefreshSaiKeyButton();
            RefreshProfileNotice();
            if (profileSection!=null) profileSection.Visibility=DrawingApps.IsSai ? Visibility.Visible : Visibility.Collapsed;
            if (!DrawingApps.IsSai) return;
            if (brushPage != null && !ProfileSync.Busy && GallerySource() != galleryProfile)
                RefreshCustomGallery();
            if (profileSection == null) return;
            profileSection.Children.Clear();
            bool linked = ProfileSync.Linked;
            bool busy = ProfileSync.Busy || SaiKeySync.Writing;
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var detect = ProfileButton("重新检测",80,false,delegate { ProfileSync.Detect(null); });
            var choose = ProfileButton("选择文件夹",94,false,SelectSaiFolder);
            choose.ToolTip = "选择 SAI2 配置目录，例如 SAIv2 下的 settings";
            choose.Margin = new Thickness(8,0,0,0);
            actions.Children.Add(detect);
            actions.Children.Add(choose);
            actions.IsEnabled = !busy;
            string state = busy ? "正在读取配置…" :
                linked ? (ProfileSync.SyncError == null ? "已关联 · 自动同步" : "已关联 · 同步暂停") :
                ProfileSync.Candidates.Count > 0 ? "发现 " + ProfileSync.Candidates.Count + " 份配置" : "尚未关联";
            SettingsLine(profileSection,state,actions);
            if (linked) ShowProfile(ProfileSync.Current,true);
            foreach (var profile in ProfileSync.Candidates) ShowProfile(profile,false);
            if (!String.IsNullOrWhiteSpace(ProfileSync.Error)) ProfileNote(ProfileSync.Error,Danger);
            if (!String.IsNullOrWhiteSpace(ProfileSync.SyncError)) ProfileNote(ProfileSync.SyncError,Danger);
            if (linked || ProfileSync.Candidates.Count > 0)
            {
                var toggle = ProfileButton(includeCommandExamples ? "已开启" : "已关闭",72,false,delegate {
                    if (ProfileSync.Linked) ProfileSync.SetCommands(!ProfileSync.KeepCommands);
                    else { includeCommandExamples = !includeCommandExamples; UpdateProfileUi(); }
                });
                toggle.IsEnabled = !busy;
                toggle.ToolTip = "保留原手册中的选区等示例键位。这些命令无法从工具配置中核实。";
                System.Windows.Automation.AutomationProperties.SetName(toggle,"保留手册中的命令键");
                if (includeCommandExamples)
                {
                    toggle.Background = AccentSoft;
                    ((TextBlock)toggle.Content).Foreground = Accent;
                }
                SettingsLine(profileSection,"保留手册中的命令键",toggle);
            }
            ProfileNote("关联后自动读取 SAI2 的工具键。到「快捷键 → SAI2 键位」明确选择要写入的修改。断开会暂停待同步项和命令映射，恢复原手册。",Muted);
        }

        private void ProfileNote(string text,Brush color)
        {
            var note = Label(text,12.5,color,FontWeights.Normal);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0,0,0,12);
            profileSection.Children.Add(note);
        }

        private void ShowProfile(SaiProfile profile,bool active)
        {
            var row = new DockPanel { Margin = new Thickness(0,12,0,12) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14,0,0,0), IsEnabled = !ProfileSync.Busy };
            if (active)
            {
                actions.Children.Add(ProfileButton("立即同步",80,false,delegate { ProfileSync.Poll(true); }));
                var disconnect = ProfileButton("断开关联",94,false,ProfileSync.Disconnect);
                disconnect.Margin = new Thickness(8,0,0,0);
                actions.Children.Add(disconnect);
            }
            else
            {
                string caption = ProfileSync.Linked ? "切换并同步" : "导入并同步";
                if (!ProfileSync.Linked)
                {
                    var browse=ProfileButton("浏览画笔",80,false,delegate {
                        preferences.BrushLibrary=profile.SettingsPath;
                        preferences.Save();
                        Navigate("brushes");
                        RefreshCustomGallery();
                        ShowGallery(true);
                    });
                    browse.Margin=new Thickness(0,0,8,0);
                    actions.Children.Add(browse);
                }
                actions.Children.Add(ProfileButton(caption,94,true,delegate { ProfileSync.Link(profile,includeCommandExamples); }));
            }
            DockPanel.SetDock(actions,Dock.Right);
            row.Children.Add(actions);
            string path = profile == null ? ProfileSync.Source : profile.SettingsPath;
            var info = new StackPanel();
            string summary = "等待配置";
            if (profile != null)
            {
                int keys = profile.Tools.Select(t => t.Keys).Concat(profile.Groups.Select(g => g.Keys))
                    .Where(k => !String.IsNullOrEmpty(k)).Distinct().Count();
                summary = profile.Groups.Count + " 个分组　" + profile.ToolCount + " 个工具　" +
                    profile.Brushes.Select(t => t.TargetId).Distinct().Count() + " 支画笔　" + keys + " 个键位";
            }
            info.Children.Add(Label(summary,13.5,Ink,FontWeights.Medium));
            var folder = Label(path,12,Muted,FontWeights.Normal);
            folder.TextTrimming = TextTrimming.CharacterEllipsis;
            folder.ToolTip = path;
            folder.Margin = new Thickness(0,5,0,0);
            info.Children.Add(folder);
            row.Children.Add(info);
            profileSection.Children.Add(new Border { Child = row,BorderThickness = new Thickness(0,1,0,0),BorderBrush = Frame });
        }
    }
}
