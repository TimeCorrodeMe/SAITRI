using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Button saiKeysButton;
        private TextBlock saiKeysCaption;
        private SaiKeySheet keySheet;

        private Button BuildSaiKeyButton()
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(GuideIcons.Get("sync",Accent,16));
            saiKeysCaption = Label("SAI2 键位",13,Accent,FontWeights.SemiBold);
            saiKeysCaption.Margin = new Thickness(6,0,0,0);
            line.Children.Add(saiKeysCaption);
            saiKeysButton = MakeButton("SAI2 键位",line,AccentSoft,Hover,Transparent,114,36);
            saiKeysButton.Margin = new Thickness(0,0,8,0);
            saiKeysButton.Click += delegate { OpenSaiKeys(null,saiKeysButton); };
            SaiKeySync.Changed += RefreshSaiKeyButton;
            Closed += delegate {
                SaiKeySync.Changed -= RefreshSaiKeyButton;
                if (keySheet != null) keySheet.Detach();
            };
            RefreshSaiKeyButton();
            return saiKeysButton;
        }

        private void RefreshSaiKeyButton()
        {
            if (saiKeysButton == null) return;
            saiKeysButton.Visibility = DrawingApps.IsSai ? Visibility.Visible : Visibility.Collapsed;
            int n = SaiKeySync.PendingCount;
            saiKeysCaption.Text = n == 0 ? "SAI2 键位" : "待同步 " + n;
            saiKeysButton.ToolTip = n == 0 ? "录入画笔或分组快捷键，设置命令映射" : "查看等待同步的 SAI2 键位";
        }

        private void OpenSaiKeys(ShortcutEntry hint, UIElement origin, int proposedKey = 0)
        {
            if (!DrawingApps.IsSai || CatalogEditing || UpdatingLibrary) return;
            catalogOrigin = origin;
            catalogContent.IsEnabled = false;
            editorPanel = new Grid { Background = Paper };
            KeyboardNavigation.SetTabNavigation(editorPanel,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(editorPanel,KeyboardNavigationMode.Cycle);
            catalogLayer.Children.Add(editorPanel);
            keySheet = new SaiKeySheet(this,hint,proposedKey);
            var frame = new Border { Background = Surface, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Child = keySheet, MaxWidth = 916, MaxHeight = 676, Margin = new Thickness(16) };
            AutomationProperties.SetName(frame,"设置 SAI2 键位");
            editorPanel.Children.Add(frame);
            editorPanel.GotKeyboardFocus += delegate(object sender,KeyboardFocusChangedEventArgs e) {
                if (e.NewFocus is UIElement) editorFocus = (UIElement)e.NewFocus;
            };
            CatalogEntrance(frame,10,190);
            editorFocus = keySheet.CloseButton;
            keySheet.Attach();
            FocusCatalogEditor();
        }

        private void CloseSaiKeys()
        {
            if (keySheet == null) return;
            keySheet.Detach();
            keySheet = null;
            catalogLayer.Children.Remove(editorPanel);
            Tint(editorShade,Border.BackgroundProperty,Transparent,120);
            catalogContent.IsEnabled = true;
            editorPanel = null;
            editorFocus = catalogOrigin = null;
            RebuildCatalogCategories();
            RenderCatalog(false,null);
            saiKeysButton.Focus();
        }

        private sealed partial class SaiKeySheet : Grid
        {
            private readonly StudioWindow owner;
            internal readonly Button CloseButton;
            private readonly Grid body = new Grid();
            private readonly TextBlock summary = Label("",12,Muted,FontWeights.Normal);
            private readonly Button refresh;
            private readonly KeyList list = new KeyList();
            private readonly StackPanel details = new StackPanel();
            private readonly StackPanel actionRow = new StackPanel { Orientation = Orientation.Horizontal };
            private readonly TextBox filter = CatalogTextBox("搜索 SAI2 键位","");
            private readonly List<SaiKeyTarget> targets = new List<SaiKeyTarget>();
            private readonly SaiKeyPad keyboard;
            private ShortcutEntry hint;
            private int requestedKey;
            private SaiProfile profile;
            private Button tools,commands,record,oldRecord,accept,alternate;
            private TextBox commandName;
            private TextBlock message;
            private SaiKeyTarget selected;
            private SaiKeyBinding existing;
            private int proposed, original;
            private bool commandMode, building, recording, captureOriginal;
            private ScrollViewer form;

            private static Button ActionButton(string caption,string icon,double width,bool primary,Action run)
            {
                var text = primary ? OnPrimary : Ink;
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                if (icon != null) line.Children.Add(GuideIcons.Get(icon,primary ? OnPrimary : Accent,16));
                var title = Label(caption,12.5,text,FontWeights.SemiBold);
                if (icon != null) title.Margin = new Thickness(6,0,0,0);
                line.Children.Add(title);
                var button = MakeButton(caption,line,primary ? Primary : Surface,primary ? PrimaryHover : Hover,
                    primary ? Transparent : Frame,width,34);
                button.Click += delegate { run(); };
                return button;
            }

            private static TextBlock Note(string text,Brush brush,double size = 12)
            {
                var note = Label(text,size,brush,FontWeights.Normal);
                note.TextWrapping = TextWrapping.Wrap;
                note.LineHeight = size + 6;
                return note;
            }

            internal SaiKeySheet(StudioWindow owner,ShortcutEntry hint,int proposedKey)
            {
                this.owner = owner;
                this.hint = hint;
                requestedKey = proposedKey;
                keyboard = new SaiKeyPad(PickKey);
                Margin = new Thickness(18,14,18,12);
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                RowDefinitions.Add(new RowDefinition());
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var header = new DockPanel { Margin = new Thickness(0,0,0,12) };
                CloseButton = MakeButton("关闭键位设置",GuideIcons.Get("close",Muted,17),Transparent,Hover,Transparent,32,32);
                CloseButton.ToolTip = "返回快捷键手册  Esc";
                CloseButton.Click += delegate { owner.CloseSaiKeys(); };
                DockPanel.SetDock(CloseButton,Dock.Right);
                header.Children.Add(CloseButton);
                BuildSections(header);
                header.Children.Add(new Border { Background = AccentSoft, Child = GuideIcons.Get("keyboard",Accent,21),
                    CornerRadius = new CornerRadius(7), Width = 36, Height = 36, Margin = new Thickness(0,0,10,0) });
                var label = Label("SAI2 键位",18,Ink,FontWeights.SemiBold);
                label.VerticalAlignment = VerticalAlignment.Center;
                header.Children.Add(label);
                AddAt(this,header,0);
                AddAt(this,body,1);
                AddAt(this,manager,1);
                var bottom = new DockPanel { Margin = new Thickness(0,10,0,0) };
                refresh = ActionButton("刷新配置","sync",100,false,Refresh);
                DockPanel.SetDock(refresh,Dock.Right);
                bottom.Children.Add(refresh);
                summary.VerticalAlignment = VerticalAlignment.Center;
                summary.TextTrimming = TextTrimming.CharacterEllipsis;
                summary.Margin = new Thickness(0,0,8,0);
                bottom.Children.Add(summary);
                AddAt(this,bottom,2);
                filter.TextChanged += delegate { if (!building) Filter(false); };
                list.SelectionChanged += delegate {
                    if (!building) Select(list.SelectedItem as SaiKeyTarget);
                };
            }

            internal void Attach()
            {
                SaiKeySync.Changed += OnKeysChanged;
                ProfileSync.StatusChanged += OnProfile;
                if (!ProfileSync.Linked && !ProfileSync.Busy && ProfileSync.Candidates.Count == 0) ProfileSync.Detect(null);
                OnProfile();
            }

            internal void Detach()
            {
                ProfileSync.StatusChanged -= OnProfile;
                SaiKeySync.Changed -= OnKeysChanged;
            }

            private void Refresh()
            {
                if (!ProfileSync.Linked) ProfileSync.Detect(null);
                else
                {
                    ProfileSync.Poll(true);
                    if (SaiKeySync.Error != null || SaiKeySync.PendingCount > 0) SaiKeySync.Retry();
                }
            }

            private void OnProfile()
            {
                refresh.IsEnabled = !ProfileSync.Busy && !SaiKeySync.Writing;
                if (ProfileSync.Current == null || !ProfileSync.Linked)
                {
                    profile = null;
                    SetSection(0);
                    ShowConnection();
                    return;
                }
                bool first = profile == null;
                bool changed = profile != ProfileSync.Current;
                profile = ProfileSync.Current;
                if (first) BuildEditor();
                if (changed) Rebuild();
                sectionLinks.Visibility = Visibility.Visible;
                UpdateSummary();
                Validate();
                RefreshSection();
            }

            private void UpdateSummary()
            {
                int pending = SaiKeySync.PendingCount;
                int failed = SaiKeySync.Entries.Count(e => e.Pending && SaiKeySync.Failure(e.Id) != null);
                string status = SaiKeySync.Error ?? ProfileSync.SyncError ??
                    (SaiKeySync.Writing ? "正在备份并写入…" : ProfileSync.Busy ? "正在核对配置…" :
                    failed > 0 ? failed + " 项暂停 · 检查原键后点刷新配置" :
                    pending > 0 ? pending + " 项待同步 · 退出 SAI2 后自动写入" :
                    "已关联 · " + profile.ToolCount + " 个工具  /  " + profile.Groups.Count + " 个分组");
                summary.Text = status;
                summary.Foreground = failed > 0 || SaiKeySync.Error != null || ProfileSync.SyncError != null ? Danger : Muted;
                summary.ToolTip = status + "\n" + profile.SettingsPath;
                refresh.IsEnabled = !ProfileSync.Busy && !SaiKeySync.Writing;
            }

            private void OnKeysChanged()
            {
                if (profile == null) return;
                Rebuild();
                UpdateSummary();
                RefreshSection();
            }

            internal void Recheck()
            {
                if(profile==null)return;
                list.Receipts=SaiKeyReceipt.Read(profile);
                building=true;
                try
                {
                    list.Items.Refresh();
                    if(list.SelectedItem!=selected&&selected!=null&&list.Items.Contains(selected))list.SelectedItem=selected;
                }
                finally{building=false;}
                Validate();
                if(section==2)RefreshSection();
            }

            private void ShowConnection()
            {
                body.Children.Clear();
                body.ColumnDefinitions.Clear();
                var panel = new StackPanel { MaxWidth = 600, Margin = new Thickness(10,12,10,10),
                    VerticalAlignment = VerticalAlignment.Center };
                panel.Children.Add(Label("先选择 SAI2 配置",18,Ink,FontWeights.SemiBold));
                var note = Note("关联会读取普通图层的工具和分组。只有你点击同步时，SATRI 才会修改选中的键位。",Muted,13);
                note.Margin = new Thickness(0,8,0,12);
                panel.Children.Add(note);
                foreach (var candidate in ProfileSync.Candidates)
                {
                    var row = new StackPanel();
                    row.Children.Add(Label(candidate.ToolCount + " 个工具  ·  " + candidate.Groups.Count + " 个分组",14,Ink,FontWeights.SemiBold));
                    var path = Note(candidate.SettingsPath,Muted);
                    path.Margin = new Thickness(0,5,0,9);
                    row.Children.Add(path);
                    var use = ActionButton("关联并设置","sync",122,true,delegate { ProfileSync.Link(candidate,true); });
                    use.HorizontalAlignment = HorizontalAlignment.Left;
                    use.IsEnabled = !ProfileSync.Busy;
                    row.Children.Add(use);
                    panel.Children.Add(new Border { Background = Paper, Child = row, Padding = new Thickness(14),
                        Margin = new Thickness(0,0,0,10), CornerRadius = new CornerRadius(8) });
                }
                if (!String.IsNullOrEmpty(ProfileSync.Error ?? ProfileSync.SyncError))
                    panel.Children.Add(Note(ProfileSync.Error ?? ProfileSync.SyncError,Danger));
                var choose = ActionButton("选择配置文件夹","folder",148,false,delegate {
                    if (ProfileSync.Linked) { owner.CloseSaiKeys(); owner.ShowProfileSettings(); }
                    else owner.SelectSaiFolder();
                });
                choose.IsEnabled = !ProfileSync.Busy;
                choose.HorizontalAlignment = HorizontalAlignment.Left;
                choose.Margin = new Thickness(0,4,0,0);
                panel.Children.Add(choose);
                body.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
                summary.Text = ProfileSync.Busy ? "正在读取配置…" : "关联后可在设置里断开，原手册会保留。";
            }

            private void BuildEditor()
            {
                body.Children.Clear();
                body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(43,GridUnitType.Star) });
                body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(57,GridUnitType.Star) });
                var side = new DockPanel { Margin = new Thickness(0,0,13,0) };
                var tabs = new Grid { Margin = new Thickness(0,0,0,10) };
                tabs.ColumnDefinitions.Add(new ColumnDefinition());
                tabs.ColumnDefinitions.Add(new ColumnDefinition());
                tools = ActionButton("工具与分组",null,double.NaN,false,() => Mode(false));
                commands = ActionButton("命令映射",null,double.NaN,false,() => Mode(true));
                tools.Margin = new Thickness(0,0,3,0);
                commands.Margin = new Thickness(3,0,0,0);
                Grid.SetColumn(commands,1);
                tabs.Children.Add(tools);
                tabs.Children.Add(commands);
                DockPanel.SetDock(tabs,Dock.Top);
                side.Children.Add(tabs);
                var find = new DockPanel();
                find.Children.Add(new Border { Child = GuideIcons.Get("search",Muted,16), Margin = new Thickness(10,0,0,0) });
                var clear = MakeButton("清除键位搜索",GuideIcons.Get("close",Muted,14),Transparent,Hover,Transparent,26,26);
                clear.Click += delegate { filter.Clear(); filter.Focus(); };
                DockPanel.SetDock(clear,Dock.Right);
                find.Children.Add(clear);
                var input = new Grid();
                var prompt = Label("搜索名称、分组或键位",12,Muted,FontWeights.Normal);
                prompt.IsHitTestVisible = false;
                prompt.TextTrimming = TextTrimming.CharacterEllipsis;
                prompt.VerticalAlignment = VerticalAlignment.Center;
                prompt.Margin = new Thickness(9,0,0,0);
                input.Children.Add(prompt);
                input.Children.Add(filter);
                find.Children.Add(input);
                clear.Visibility = Visibility.Collapsed;
                filter.TextChanged += delegate {
                    prompt.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                    clear.Visibility = filter.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                };
                var search = new Border { Background = Paper, BorderBrush = Frame, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6), Child = find, Margin = new Thickness(0,0,0,8) };
                FieldMotion(search,filter);
                DockPanel.SetDock(search,Dock.Top);
                side.Children.Add(search);
                side.Children.Add(list);
                body.Children.Add(side);
                var right = new DockPanel { Margin = new Thickness(16,14,12,14) };
                actionRow.HorizontalAlignment = HorizontalAlignment.Right;
                actionRow.Margin = new Thickness(0,9,2,0);
                DockPanel.SetDock(actionRow,Dock.Bottom);
                right.Children.Add(actionRow);
                details.Margin = new Thickness(0,0,6,0);
                form = new ScrollViewer { Content = details, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                right.Children.Add(form);
                var panel = new Border { Background = Paper, CornerRadius = new CornerRadius(9), Child = right,
                    BorderBrush = Frame, BorderThickness = new Thickness(1) };
                Grid.SetColumn(panel,1);
                body.Children.Add(panel);
            }

            private void Mode(bool commandsOnly)
            {
                if (commandMode == commandsOnly) return;
                building = true;
                filter.Clear();
                building = false;
                commandMode = commandsOnly;
                selected = null;
                Rebuild();
            }

            private static void TabStyle(Button button,bool active)
            {
                Tint(button,Control.BackgroundProperty,active ? AccentSoft : Surface,145);
                Tint(button,Control.BorderBrushProperty,active ? Halo : Frame,145);
                AutomationProperties.SetItemStatus(button,active ? "已选中" : "");
            }

            private void Rebuild()
            {
                building = true;
                list.Receipts=SaiKeyReceipt.Read(profile);
                var previous = selected;
                var all = SaiKeyTarget.List(profile).ToList();
                keyboard.LoadKeys(all);
                SaiKeyTarget preferred = null;
                if (hint != null)
                {
                    preferred = all.FirstOrDefault(t => hint.Sources != null && hint.Sources.Any(id =>
                        id.StartsWith(t.Id + "-",StringComparison.Ordinal)));
                    if (preferred == null)
                    {
                        var named = all.Where(t => t.Name == hint.Title).ToList();
                        if (named.Count == 1) preferred = named[0];
                    }
                    if (preferred == null && hint.Chord != 0)
                    {
                        var matches = all.Where(t => t.Key == hint.Chord).ToList();
                        if (matches.Count == 1) preferred = matches[0];
                    }
                    commandMode = hint.Mapping != null || (preferred == null && hint.Chord != 0);
                }
                targets.Clear();
                if (commandMode)
                {
                    targets.Add(SaiKeyTarget.Command("",0));
                    var seen = new HashSet<int>();
                    foreach (var binding in SaiKeySync.Entries.Where(e => e.Id == 0))
                        if (seen.Add(binding.Before)) targets.Add(SaiKeyTarget.Command(binding.Name,binding.Before));
                    if (hint != null && hint.Mapping == null && seen.Add(hint.Chord))
                        targets.Add(SaiKeyTarget.Command(hint.Title,hint.Chord));
                    foreach (var item in GuideData.CommandChoices())
                        if (seen.Add(item.Chord) && !all.Any(t => t.Key == item.Chord))
                            targets.Add(SaiKeyTarget.Command(item.Title,item.Chord));
                    if (seen.Add(0x1005a)) targets.Add(SaiKeyTarget.Command("撤销",0x1005a));
                    if (seen.Add(0x10059)) targets.Add(SaiKeyTarget.Command("重做",0x10059));
                    if (hint != null)
                        preferred = targets.FirstOrDefault(t => t.Key == (hint.Mapping == null ? hint.Chord : hint.Mapping.Before));
                }
                else
                {
                    // Keep missing/renamed pending tools reachable for cancellation.
                    foreach (var stale in SaiKeySync.Entries.Where(e => e.Id != 0 && e.Mode != KeyMode.Applied &&
                        !all.Any(t => t.Matches(e))))
                        targets.Add(new SaiKeyTarget { Id = stale.Id, Kind = stale.Kind, Name = stale.Name,
                            Key = stale.Before, Group = "原工具已变化" });
                    targets.AddRange(all.OrderByDescending(t => {
                        var item = SaiKeySync.Find(t);
                        return item != null && item.Pending;
                    }));
                }
                if (preferred == null && previous != null)
                    preferred = targets.FirstOrDefault(t => t.Id == previous.Id &&
                        (t.Id == 0 ? t.Key == previous.Key : t.Name == previous.Name));
                if (hint == null && previous == null && preferred == null && !commandMode)
                    preferred = targets.FirstOrDefault(t => SaiKeySync.Failure(t.Id) != null) ??
                        targets.FirstOrDefault(t => { var item = SaiKeySync.Find(t); return item != null && item.Pending; }) ??
                        targets.FirstOrDefault(t => t.Id > 0 && t.Key > 0);
                var suggested = hint;
                hint = null;
                TabStyle(commands,commandMode);
                TabStyle(tools,!commandMode);
                selected = preferred;
                Filter(true,previous);
                if (requestedKey > 0 && selected != null && preferred == selected)
                {
                    proposed = requestedKey;
                    Validate();
                }
                else if (suggested != null && suggested.Sources != null && selected != null && selected.Id != 0 &&
                    selected == preferred && suggested.Chord != 0 && suggested.Chord != selected.Key && existing == null)
                {
                    proposed = suggested.Chord;
                    Validate();
                }
                requestedKey = 0;
            }

            private void Filter(bool keep,SaiKeyTarget previous = null)
            {
                building = true;
                string query = GuideData.Normalize(filter.Text).Replace(" ","");
                var results = targets.Where(t => {
                    if (query == "") return true;
                    var item = SaiKeySync.Find(t);
                    var status=list.Receipt(item);
                    return GuideData.Normalize(t.Name + " " + t.Group + " " + t.Kind + " " + SaiKeyBinding.Label(t.Key) +
                        (item == null ? "" : " " + SaiKeyBinding.Label(item.After) + (item.Pending ? " 待同步" : "") + (status==null?"":" "+status.Status)))
                        .Replace(" ","").Contains(query);
                }).ToList();
                list.ItemsSource = results;
                var chosen = keep && results.Contains(selected) ? selected : results.FirstOrDefault();
                list.SelectedItem = chosen;
                if (chosen != null) list.ScrollIntoView(chosen);
                building = false;
                // A different pending tool may finish while the artist is
                // recording this one. Keep the draft only for the same target.
                if (previous != null && chosen != null && chosen.Id == previous.Id && chosen.Key == previous.Key &&
                    chosen.Kind == previous.Kind && chosen.Name == previous.Name && chosen.Group == previous.Group &&
                    existing == SaiKeySync.Find(chosen))
                {
                    selected = chosen;
                    Validate();
                    return;
                }
                Select(chosen);
            }

            private Button Recorder(string caption,Action start)
            {
                var button = MakeButton(caption,Label("",14,Ink,FontWeights.Medium),Surface,Hover,Frame,double.NaN,46);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.ToolTip = "点击后直接按下快捷键，Esc 取消录入";
                InputMethod.SetIsInputMethodEnabled(button,false);
                button.LostKeyboardFocus += delegate { if (recording) EndRecording(); };
                button.Click += delegate { start(); };
                return button;
            }

            private void Select(SaiKeyTarget target)
            {
                recording = false;
                swap = null;
                conflictBox = null;
                selected = target;
                existing = target == null ? null : SaiKeySync.Find(target);
                commandName = null;
                details.Children.Clear();
                actionRow.Children.Clear();
                form.ScrollToHome();
                if (target == null)
                {
                    details.Children.Add(Note("找不到匹配项，试试其他名称或键位。",Muted,14));
                    return;
                }
                original = target.Key;
                proposed = existing != null && existing.Mode != KeyMode.Applied ? existing.After : -1;
                var heading = Label(commandMode && target.Key == 0 ? "新建命令映射" : target.Name,18,Ink,FontWeights.SemiBold);
                heading.TextTrimming = TextTrimming.CharacterEllipsis;
                heading.ToolTip = heading.Text;
                var titleRow=new DockPanel();
                receiptPanel=new DockPanel{Margin=new Thickness(8,0,0,0),
                    VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
                DockPanel.SetDock(receiptPanel,Dock.Right);
                titleRow.Children.Add(receiptPanel);
                titleRow.Children.Add(heading);
                details.Children.Add(titleRow);
                if (commandMode)
                {
                    if (target.Key == 0)
                    {
                        commandName = AddEntryField(details,"命令名称","命令名称","");
                        commandName.TextChanged += delegate { Validate(); };
                    }
                    var caption = Note(existing == null ? "SAI2 原键  ·  请核对或重新录入" : "SAI2 原键",Muted,12.5);
                    caption.Margin = new Thickness(0,10,0,5);
                    details.Children.Add(caption);
                    oldRecord = Recorder("录入 SAI2 原键",() => StartRecording(true));
                    oldRecord.Height = 37;
                    oldRecord.IsHitTestVisible = oldRecord.Focusable = existing == null;
                    details.Children.Add(oldRecord);
                }
                else
                {
                    var groups = profile.Tools.Where(t => t.TargetId == target.Id).Select(t => t.Group).Distinct().ToList();
                    var group = Note(target.Id < 0 ? "普通图层 · 切换分组" :
                        groups.Count > 1 ? "共用工具 · " + String.Join(" / ",groups) : target.Group,Muted,12.5);
                    group.Margin = new Thickness(0,4,0,12);
                    group.MaxHeight = 40;
                    group.TextTrimming = TextTrimming.CharacterEllipsis;
                    group.ToolTip = group.Text;
                    details.Children.Add(group);
                    var info = new DockPanel();
                    var from = Label("SAI2 当前键位",12.5,Muted,FontWeights.Normal);
                    from.VerticalAlignment = VerticalAlignment.Center;
                    from.Margin = new Thickness(0,0,14,0);
                    info.Children.Add(from);
                    info.Children.Add(CatalogKeycap(SaiKeyBinding.Label(original)));
                    details.Children.Add(info);
                }
                var next = new DockPanel { Margin = new Thickness(0,9,0,4) };
                if (!commandMode)
                {
                    var clear = MakeButton("清除工具键",Label("清除",12,Accent,FontWeights.Medium),Transparent,Hover,Transparent,46,25);
                    clear.Click += delegate { recording = false; proposed = 0; Validate(); };
                    DockPanel.SetDock(clear,Dock.Right);
                    next.Children.Add(clear);
                }
                var captionNext = Label("新快捷键",12.5,Muted,FontWeights.Medium);
                captionNext.VerticalAlignment = VerticalAlignment.Center;
                next.Children.Add(captionNext);
                details.Children.Add(next);
                record = Recorder("录入新快捷键",() => StartRecording(false));
                details.Children.Add(record);
                message = Note("",Muted,12.5);
                message.Margin = new Thickness(0,10,0,0);
                details.Children.Add(message);
                conflictBox = new StackPanel { Visibility = Visibility.Collapsed };
                details.Children.Add(conflictBox);
                details.Children.Add(keyboard);
                alternate = null;
                if (existing != null)
                {
                    bool applied = existing.Mode == KeyMode.Applied;
                    bool grouped = IsGrouped(existing);
                    string button = grouped ? "同步记录" : applied ? "恢复原键" : existing.Pending ? "取消待同步" : "移除映射";
                    alternate = ActionButton(button,null,applied ? 82 : 94,false,Secondary);
                    alternate.ToolTip = grouped ? "查看、取消或恢复整组键位" :
                        applied ? "恢复为 " + SaiKeyBinding.Label(existing.Before) + "，保留其他参数" : button;
                    alternate.Margin = new Thickness(0,0,7,0);
                    actionRow.Children.Add(alternate);
                }
                accept = ActionButton("同步到 SAI2",null,112,true,Submit);
                actionRow.Children.Add(accept);
                exchange = ActionButton("交换键位","key-exchange",112,true,Exchange);
                actionRow.Children.Add(exchange);
                Validate();
                CatalogEntrance(details,4,125);
            }

            private SaiKeyBinding Draft()
            {
                if (!commandMode) return SaiKeyBinding.Create(selected,proposed);
                string title = commandName == null ? selected.Name : commandName.Text.Trim();
                return SaiKeyBinding.Create(SaiKeyTarget.Command(title,original),proposed);
            }

            private void RecordFace(Button button,int chord,bool active)
            {
                string label = active ? "请按下快捷键…" : chord < 0 ? "点击录入" :
                    chord == 0 ? (commandMode ? "点击录入原键" : "清除当前键位") : SaiKeyBinding.Label(chord);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(GuideIcons.Get(active ? "pen-contact" : "keyboard",Accent,17));
                var text = Label(label,13,active ? Accent : Ink,FontWeights.SemiBold);
                text.Margin = new Thickness(7,0,0,0);
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.MaxWidth = 230;
                text.ToolTip = label;
                row.Children.Add(text);
                button.Content = row;
                AutomationProperties.SetItemStatus(button,label);
                button.Background = active ? AccentSoft : Surface;
                button.BorderBrush = active ? Accent : Frame;
            }

            private void Validate()
            {
                if (selected == null || accept == null) return;
                keyboard.ShowKeys(original,recording && captureOriginal ? -1 : proposed);
                if (commandMode) RecordFace(oldRecord,original,recording && captureOriginal);
                RecordFace(record,proposed,recording && !captureOriginal);
                var draft = Draft();
                string block = SaiKeySync.Error ?? ProfileSync.SyncError;
                if (block == null && existing != null && !selected.Matches(existing))
                    block = "原工具已变化，请取消旧项并重新设置。";
                if (block == null && commandMode && existing == null && SaiKeySync.Entries.Any(draft.SameSlot))
                    block = "该命令已有映射，请在左侧选择它修改。";
                if (block == null && proposed >= 0) block = SaiKeySync.Check(draft);
                bool unchanged = existing != null && existing.After == proposed && existing.Mode != KeyMode.Applied;
                if (unchanged && existing.Before != original)
                    block = "SAI2 中的原键已更改，请核对后取消旧项或改用其他键。";
                string failure = existing == null ? null : SaiKeySync.Failure(existing.Id) ?? SaiLiveKeys.Issue(existing);
                if (unchanged && failure != null) block = failure;
                bool busy = SaiKeySync.Writing || ProfileSync.Busy;
                if (alternate != null) alternate.IsEnabled = !busy && (existing.Mode != KeyMode.Applied ||
                    (selected.Matches(existing) && existing.After == original));
                accept.IsEnabled = proposed >= 0 && block == null && !unchanged && !recording && !busy;
                bool live = commandMode || proposed > 255;
                string action = live ? "保存映射" : "同步到 SAI2";
                if (unchanged && block == null) action = live ? "已保存映射" : "等待同步";
                if (SaiKeySync.Writing) action = "正在写入…";
                ((TextBlock)((StackPanel)accept.Content).Children[0]).Text = action;
                AutomationProperties.SetName(accept,action);
                message.Foreground = block != null && !busy ? Danger : Muted;
                message.Text = recording ? "按一次要设置的键或组合键，Esc 取消。" :
                    block ?? (unchanged && existing.Pending ? "已排队。退出 SAI2 后自动写入，当前画布由 SATRI 临时选取工具。" :
                    commandMode ? "仅在 SATRI 运行且 SAI2 画布有焦点时触发原键。原键仍可用，命令设置保持不变。" :
                    proposed > 255 ? "组合键由 SATRI 在 SAI2 画布上响应。普通图层工具面板需可见，原键保留。" :
                    existing != null && existing.Mode == KeyMode.Applied && existing.After == original && proposed < 0 ?
                        "已写入并核对。原键为 " + SaiKeyBinding.Label(existing.Before) + "，可随时恢复。" :
                    proposed == 0 ? "将清除此工具的原生键位。SAI2 运行时会等它退出后写入。" :
                    "单键写入前自动备份。若 SAI2 正在运行，退出后写入。组合键由 SATRI 响应。");
                if (unchanged && existing.Pending && existing.After == 0 && block == null)
                    message.Text = "已排队，退出 SAI2 后清除原键。";
                if (unchanged && existing.Pending && existing.RestorePeers.Length > 0 && block == null)
                    message.Text = "退出 SAI2 后恢复原先共用的键位，其他工具保持不变。";
                var receipt=list.Receipt(existing);
                if(unchanged&&block==null&&receipt!=null&&!recording)message.Text=receipt.Detail;
                ShowConflict(unchanged,failure,busy);
                ShowReceipt(!busy&&!recording&&proposed>0&&block!=null&&proposed!=original,recording||proposed>=0&&!unchanged);
            }

            private void StartRecording(bool source)
            {
                recording = true;
                captureOriginal = source;
                var button = source ? oldRecord : record;
                button.Focus();
                button.BringIntoView();
                Validate();
            }

            internal void EndRecording()
            {
                if (!recording) return;
                recording = false;
                Validate();
            }

            private void ChooseKey(int chord)
            {
                if (selected == null) return;
                bool source = recording && captureOriginal;
                if (source) original = chord;
                else proposed = chord;
                recording = false;
                Validate();
                CatalogEntrance(source ? oldRecord : record,3,125);
            }

            internal bool Handle(Key key,ModifierKeys modifiers)
            {
                if (section != 0)
                {
                    if (key == Key.Escape) { SetSection(0); return true; }
                    return false;
                }
                if (recording)
                {
                    if (key == Key.Escape) { EndRecording(); return true; }
                    if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                        key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return true;
                    int physical = KeyInterop.VirtualKeyFromKey(key);
                    int chord = physical | ((modifiers & ModifierKeys.Control) != 0 ? 0x10000 : 0) |
                        ((modifiers & ModifierKeys.Alt) != 0 ? 0x20000 : 0) |
                        ((modifiers & ModifierKeys.Shift) != 0 ? 0x40000 : 0);
                    if ((modifiers & ModifierKeys.Windows) != 0 || SaiKeyBinding.Reserved(chord))
                    {
                        message.Text = "该按键用于系统、窗口或输入法，请换一个键。";
                        message.Foreground = Danger;
                        return true;
                    }
                    ChooseKey(chord);
                    return true;
                }
                if (key == Key.Escape)
                {
                    if (filter.Text.Length > 0) filter.Clear();
                    else owner.CloseSaiKeys();
                    return true;
                }
                if (profile != null && key == Key.F && modifiers == ModifierKeys.Control)
                {
                    filter.Focus();
                    filter.SelectAll();
                    return true;
                }
                if (key == Key.Enter && modifiers == ModifierKeys.Control)
                {
                    if (selected != null && accept != null && accept.IsEnabled) Submit();
                    return true;
                }
                return false;
            }

            private void Submit()
            {
                if (recording || selected == null || !accept.IsEnabled) return;
                try
                {
                    var draft = Draft();
                    if (commandMode) selected = SaiKeyTarget.Command(draft.Name,draft.Before);
                    SaiKeySync.Set(draft);
                }
                catch (Exception ex) { ShowError(ex); }
            }

            private void Secondary()
            {
                if (existing == null || SaiKeySync.Writing) return;
                if (IsGrouped(existing)) { SetSection(2); return; }
                try
                {
                    if (existing.Mode == KeyMode.Applied)
                    {
                        proposed = existing.Before;
                        Validate();
                        if (accept.IsEnabled) Submit();
                    }
                    else SaiKeySync.Cancel(existing);
                }
                catch (Exception ex) { ShowError(ex); }
            }

            private void ShowError(Exception ex)
            {
                message.Text = ex.GetBaseException().Message;
                message.Foreground = Danger;
                message.BringIntoView();
            }

            // Only visible rows get a visual. Recycled containers are rebuilt
            // from the actual target ID, not a potentially duplicated name.
            private sealed class KeyList : ListBox
            {
                internal Dictionary<SaiKeyBinding,SaiKeyReceipt> Receipts=new Dictionary<SaiKeyBinding,SaiKeyReceipt>();
                internal SaiKeyReceipt Receipt(SaiKeyBinding item)
                {
                    SaiKeyReceipt row;
                    return item!=null&&Receipts.TryGetValue(item,out row)?row:null;
                }

                internal KeyList()
                {
                    Background = Transparent;
                    BorderThickness = new Thickness(0);
                    Padding = new Thickness(0);
                    VirtualizingStackPanel.SetIsVirtualizing(this,true);
                    VirtualizingStackPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
                    ScrollViewer.SetCanContentScroll(this,true);
                    ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);
                    ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Auto);
                    AutomationProperties.SetName(this,"SAI2 键位列表");
                    var style = new Style(typeof(ListBoxItem));
                    var frame = new FrameworkElementFactory(typeof(Border));
                    frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
                    frame.SetValue(Border.MarginProperty,new Thickness(0,1,4,1));
                    frame.SetValue(Border.PaddingProperty,new Thickness(10,6,10,6));
                    frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
                    frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
                    style.Setters.Add(new Setter(TemplateProperty,new ControlTemplate(typeof(ListBoxItem)) { VisualTree = frame }));
                    style.Setters.Add(new Setter(BackgroundProperty,Transparent));
                    style.Setters.Add(new Setter(CursorProperty,Cursors.Hand));
                    var over = new Trigger { Property = IsMouseOverProperty, Value = true };
                    over.Setters.Add(new Setter(BackgroundProperty,Hover));
                    style.Triggers.Add(over);
                    var chosen = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
                    chosen.Setters.Add(new Setter(BackgroundProperty,AccentSoft));
                    style.Triggers.Add(chosen);
                    ItemContainerStyle = style;
                }

                protected override void PrepareContainerForItemOverride(DependencyObject element,object item)
                {
                    base.PrepareContainerForItemOverride(element,item);
                    var row = (ListBoxItem)element;
                    var target = (SaiKeyTarget)item;
                    var change = SaiKeySync.Find(target);
                    var box = new DockPanel { Height = 36 };
                    int key = change == null || change.Mode == KeyMode.Applied ? target.Key : change.After;
                    string label = key == 0 ? "—" : SaiKeyBinding.Label(key);
                    var keyName = Label(label,12.5,key == 0 ? Quiet : Accent,FontWeights.SemiBold);
                    keyName.MaxWidth = 106;
                    keyName.TextTrimming = TextTrimming.CharacterEllipsis;
                    keyName.Margin = new Thickness(6,0,0,0);
                    keyName.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(keyName,Dock.Right);
                    box.Children.Add(keyName);
                    var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    string name = target.Id == 0 && target.Key == 0 ? "＋ 新建命令映射" : target.Name;
                    var head = Label(name,13,Ink,FontWeights.Medium);
                    head.TextTrimming = TextTrimming.CharacterEllipsis;
                    info.Children.Add(head);
                    var receipt=Receipt(change);
                    string state=receipt==null?target.Id==0&&target.Key!=0?"核对原键":target.Group:
                        receipt.Status+" · "+(change.Mode==KeyMode.Live?SaiKeyBinding.Label(change.Before):target.Group);
                    var detail=Label(state,11.5,receipt==null?Muted:StatusInk(receipt.State),FontWeights.Normal);
                    detail.TextTrimming = TextTrimming.CharacterEllipsis;
                    info.Children.Add(detail);
                    box.Children.Add(info);
                    row.Content = box;
                    row.ToolTip = name + " · " + state + " · " + label;
                    AutomationProperties.SetName(row,(string)row.ToolTip);
                }
            }
        }
    }
}
