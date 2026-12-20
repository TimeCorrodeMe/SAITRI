using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    internal sealed class UsageRow
    {
        internal string Keys;
        internal string Title;
        internal long Count;
    }

    internal sealed partial class ShortcutUsage
    {
        private const int Ctrl = 1 << 16, Alt = 1 << 17, Shift = 1 << 18, Win = 1 << 19;
        private const string Header = "# SAITRI usage v1";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        // StreamReader consumes an optional UTF-8 signature while retaining strict decoding.
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(true, true);
        private static readonly Dictionary<string, int> KeyCodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, string> KeyNames = new Dictionary<int, string>();
        private string path;
        private static string AppFile { get { return Path.Combine(DrawingApps.DirectoryPath,"快捷键统计.tsv"); } }
        // A studio can be created independently of NativeHost. Track default, app-scoped
        // stores without holding closed windows alive or changing explicit file stores.
        private static readonly List<WeakReference> live = new List<WeakReference>();
        private readonly Func<DateTime> localDay;
        private readonly object sync = new object();
        private readonly Dictionary<int, string> active = new Dictionary<int, string>();
        private readonly Dictionary<string, string> titles = new Dictionary<string, string>();

        // Keep only day/chord totals. Unflushed increments stay separate so a failed write can be retried.
        private Dictionary<DateTime, Dictionary<string, UsageRow>> saved = new Dictionary<DateTime, Dictionary<string, UsageRow>>();
        private readonly Dictionary<DateTime, Dictionary<string, UsageRow>> pending = new Dictionary<DateTime, Dictionary<string, UsageRow>>();
        internal bool SaveFailed { get; private set; }

        static ShortcutUsage()
        {
            for (int vk = 'A'; vk <= 'Z'; vk++) AddKey(vk, ((char)vk).ToString());
            for (int vk = '0'; vk <= '9'; vk++) AddKey(vk, ((char)vk).ToString());
            for (int i = 1; i <= 24; i++) AddKey(0x6F + i, "F" + i.ToString(Invariant));
            for (int i = 0; i <= 9; i++)
                AddKey(0x60 + i, "NumPad" + i.ToString(Invariant), "Num" + i.ToString(Invariant), "小键盘" + i.ToString(Invariant));
            AddKey(0x08, "Backspace", "Back", "退格");
            AddKey(0x09, "Tab", "制表"); AddKey(0x0D, "Enter", "Return", "回车");
            AddKey(0x1B, "Esc", "Escape"); AddKey(0x20, "Space", "Spacebar", "空格", "空格键");
            AddKey(0x21, "PageUp", "PgUp"); AddKey(0x22, "PageDown", "PgDn", "PgDown");
            AddKey(0x23, "End"); AddKey(0x24, "Home");
            AddKey(0x25, "Left", "←", "左"); AddKey(0x26, "Up", "↑", "上");
            AddKey(0x27, "Right", "→", "右"); AddKey(0x28, "Down", "↓", "下");
            AddKey(0x2D, "Insert", "Ins"); AddKey(0x2E, "Delete", "Del", "删除");
            AddKey(0x6A, "NumPad*", "Multiply"); AddKey(0x6B, "NumPadAdd", "Add");
            AddKey(0x6D, "NumPad-", "Subtract"); AddKey(0x6E, "NumPad.", "Decimal");
            AddKey(0x6F, "NumPad/", "Divide");
            AddKey(0xBA, ";", "OemSemicolon"); AddKey(0xBB, "=", "OemPlus");
            AddKey(0xBC, ",", "OemComma"); AddKey(0xBD, "-", "OemMinus");
            AddKey(0xBE, ".", "OemPeriod"); AddKey(0xBF, "/", "OemQuestion");
            AddKey(0xC0, "`", "OemTilde"); AddKey(0xDB, "[", "OemOpenBrackets");
            AddKey(0xDC, "\\", "OemPipe"); AddKey(0xDD, "]", "OemCloseBrackets");
            AddKey(0xDE, "'", "OemQuotes");
        }

        private static void AddKey(int code, string name, params string[] aliases)
        {
            KeyNames.Add(code, name);
            KeyCodes.Add(name, code);
            foreach (string alias in aliases) KeyCodes.Add(alias, code);
        }

        internal static bool TryParseChord(string text, out int chord)
        {
            chord = 0;
            string keys = (text ?? "").Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
            if (KeyCodes.TryGetValue(keys, out chord)) return true;
            if (keys.EndsWith("+", StringComparison.Ordinal))
            {
                string prefix = keys.Substring(0, keys.Length - 1).TrimEnd();
                if (prefix.EndsWith("numpad", StringComparison.Ordinal)) keys = prefix + "add";
                else if (prefix.Length == 0 || prefix.EndsWith("+", StringComparison.Ordinal)) keys = prefix + "plus";
                else return false;
            }
            int code = 0, modifiers = 0;
            // The editor also accepts "Ctrl Shift D". Keep empty tokens around
            // repeated separators invalid, except for the literal + handled above.
            foreach (string part in Regex.Split(keys, @"\s*\+\s*|\s+"))
            {
                int flag = 0;
                switch (part)
                {
                    case "ctrl": case "control": case "ctl": flag = Ctrl; break;
                    case "alt": flag = Alt; break;
                    case "shift": flag = Shift; break;
                    case "win": case "windows": flag = Win; break;
                    default:
                        if (code != 0) return false;
                        if (part == "plus") { code = 0xBB; modifiers |= Shift; }
                        else if (!KeyCodes.TryGetValue(part, out code)) return false;
                        break;
                }
                modifiers |= flag;
            }
            if (code == 0) return false;
            chord = modifiers | code;
            return true;
        }

        // Plain words and single letters keep the guide's broader text search.
        internal static bool TryParseCombination(string query, out int chord)
        {
            chord = 0;
            return (query.Contains("+") || query.Contains(" ")) && TryParseChord(query, out chord);
        }

        internal static string DisplayKeys(int chord)
        {
            return ((chord & Ctrl) != 0 ? "Ctrl + " : "") + ((chord & Alt) != 0 ? "Alt + " : "") +
                ((chord & Shift) != 0 ? "Shift + " : "") + ((chord & Win) != 0 ? "Win + " : "") +
                KeyNames[chord & 0xFFFF];
        }

        internal ShortcutUsage() : this(AppFile, () => DateTime.Today)
        {
            lock (live) live.Add(new WeakReference(this));
        }

        internal ShortcutUsage(string path, Func<DateTime> localDay)
        {
            this.path = path;
            this.localDay = localDay;
            RefreshCatalog();
            try { saved = ReadTotals(); }
            catch (Exception ex) { if (!IsFileError(ex)) throw; SaveFailed = true; }
        }

        private static List<ShortcutUsage> LiveStores()
        {
            lock (live)
            {
                live.RemoveAll(reference => !reference.IsAlive);
                return live.Select(reference => reference.Target).OfType<ShortcutUsage>().ToList();
            }
        }

        internal static bool FlushForSwitch(out string error)
        {
            error = null;
            foreach (var store in LiveStores())
            {
                lock (store.sync)
                {
                    store.Flush();
                    if (store.pending.Count==0) continue;
                    error = "快捷键统计尚未保存，请检查统计文件和目录权限后重试。";
                    return false;
                }
            }
            return true;
        }

        internal static void RefreshLiveCatalogs()
        {
            string file=AppFile;
            foreach (var store in LiveStores())
            {
                lock (store.sync)
                {
                    if (!String.Equals(store.path,file,StringComparison.OrdinalIgnoreCase))
                    {
                        // TryLeaveApp flushed the old file before the directory changed.
                        if (store.pending.Count!=0) throw new InvalidOperationException("仍有未保存的快捷键统计。");
                        store.path=file;
                        store.saved.Clear();
                        store.SaveFailed=false;
                        try { store.saved=store.ReadTotals(); }
                        catch (Exception ex) { if (!IsFileError(ex)) throw; store.SaveFailed=true; }
                    }
                    store.RefreshCatalog();
                }
            }
        }

        internal void RefreshCatalog()
        {
            lock (sync)
            {
                var names = new Dictionary<int, List<string>>();
                categories.Clear();
                foreach (var entry in GuideData.Search(""))
                {
                    int chord = entry.Chord;
                    if (chord == 0) continue;
                    List<string> list;
                    if (!names.TryGetValue(chord, out list)) names.Add(chord, list = new List<string>());
                    if (!list.Contains(entry.Title)) list.Add(entry.Title);
                    string keys = DisplayKeys(chord);
                    string category;
                    if (!categories.TryGetValue(keys, out category)) categories.Add(keys, entry.Category);
                    else if (category != entry.Category) categories[keys] = "跨分类";
                }
                active.Clear();
                titles.Clear();
                foreach (var pair in names)
                {
                    string keys = DisplayKeys(pair.Key);
                    active.Add(pair.Key, keys);
                    titles.Add(keys, String.Join(" / ", pair.Value));
                }
                snapshots.Clear();
            }
        }

        internal string MatchChord(int chord)
        {
            lock (sync)
            {
                string keys;
                return active.TryGetValue(chord, out keys) ? keys : null;
            }
        }

        internal void Record(string chordId)
        {
            lock (sync)
            {
                string title;
                if (chordId == null || !titles.TryGetValue(chordId, out title)) return;
                AddTotal(Bucket(pending, localDay().Date), chordId, title, 1);
                snapshots.Clear();
            }
        }

        internal List<UsageRow> GetRows(bool todayOnly)
        {
            lock (sync)
            {
                var summary = new Dictionary<string, UsageRow>();
                var today = localDay().Date;
                foreach (var day in saved.Keys.Union(pending.Keys).Where(d => todayOnly ? d == today : d <= today).OrderBy(d => d))
                {
                    Dictionary<string, UsageRow> entries;
                    if (saved.TryGetValue(day, out entries)) Merge(summary, entries);
                    if (pending.TryGetValue(day, out entries)) Merge(summary, entries);
                }
                foreach (var row in summary.Values)
                {
                    string current;
                    if (titles.TryGetValue(row.Keys, out current)) row.Title = current;
                }
                return summary.Values.OrderByDescending(r => r.Count).ThenBy(r => r.Keys, StringComparer.Ordinal).ToList();
            }
        }

        internal void Flush()
        {
            lock (sync)
            {
                if (pending.Count == 0 && !SaveFailed) return;
                try
                {
                    var totals = ReadTotals();
                    if (pending.Count != 0)
                    {
                        foreach (var day in pending) Merge(Bucket(totals, day.Key), day.Value);
                        var text = new StringBuilder().AppendLine(Header);
                        foreach (var day in totals.OrderBy(p => p.Key))
                            foreach (var row in day.Value.Values.OrderBy(r => r.Keys, StringComparer.Ordinal))
                                text.Append(day.Key.ToString("yyyy-MM-dd", Invariant)).Append('\t').Append(row.Keys)
                                    .Append('\t').Append(row.Count.ToString(Invariant)).Append('\t').AppendLine(row.Title);
                        GuideData.WriteTextAtomically(path, text.ToString());
                    }
                    saved = totals;
                    pending.Clear();
                    snapshots.Clear();
                    SaveFailed = false;
                }
                catch (Exception ex) { if (!IsFileError(ex)) throw; SaveFailed = true; }
            }
        }

        private Dictionary<DateTime, Dictionary<string, UsageRow>> ReadTotals()
        {
            var totals = new Dictionary<DateTime, Dictionary<string, UsageRow>>();
            try
            {
                using (var reader = new StreamReader(path, StrictUtf8, false))
                {
                    if (reader.ReadLine() != Header) throw new InvalidDataException("统计文件格式无效。");
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var fields = line.Split('\t');
                        DateTime day;
                        int chord;
                        long count;
                        if (fields.Length != 4 || !DateTime.TryParseExact(fields[0], "yyyy-MM-dd", Invariant,
                            DateTimeStyles.None, out day) || !TryParseChord(fields[1], out chord) ||
                            !Int64.TryParse(fields[2], NumberStyles.None, Invariant, out count) || count <= 0 ||
                            String.IsNullOrWhiteSpace(fields[3])) throw new InvalidDataException("统计文件条目无效。");
                        string keys = DisplayKeys(chord);
                        var bucket = Bucket(totals, day);
                        if (bucket.ContainsKey(keys)) throw new InvalidDataException("统计文件中有重复条目。");
                        AddTotal(bucket, keys, fields[3], count);
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            return totals;
        }

        private static bool IsFileError(Exception ex)
        {
            return ex is IOException || ex is InvalidDataException || ex is DecoderFallbackException ||
                   ex is UnauthorizedAccessException || ex is SecurityException;
        }

        private static Dictionary<string, UsageRow> Bucket(Dictionary<DateTime, Dictionary<string, UsageRow>> totals, DateTime day)
        {
            Dictionary<string, UsageRow> entries;
            if (!totals.TryGetValue(day, out entries)) totals.Add(day, entries = new Dictionary<string, UsageRow>());
            return entries;
        }

        private static void AddTotal(Dictionary<string, UsageRow> entries, string keys, string title, long increment)
        {
            UsageRow row;
            if (!entries.TryGetValue(keys, out row)) entries.Add(keys, row = new UsageRow { Keys = keys });
            row.Title = title;
            row.Count += Math.Min(increment, Int64.MaxValue - row.Count);
        }

        private static void Merge(Dictionary<string, UsageRow> target, Dictionary<string, UsageRow> source)
        {
            foreach (var row in source.Values) AddTotal(target, row.Keys, row.Title, row.Count);
        }
    }
}
