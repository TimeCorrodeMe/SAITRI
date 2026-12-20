using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    internal sealed class ShortcutEntry
    {
        public string Category { get; private set; }
        public string Keys { get; private set; }
        public string Title { get; private set; }
        public string Detail { get; private set; }
        public string Aliases { get; private set; }
        internal string KeySearch { get; private set; }
        internal string DescriptionSearch { get; private set; }
        internal string AliasSearch { get; private set; }
        internal readonly int Chord;
        // Columns after the five editable fields include the quick card caption.
        internal readonly string ExtraColumns;
        // Only rows projected from an associated profile carry source identities.
        internal List<string> Sources;
        internal string SourceKeys;
        internal SaiKeyBinding Mapping;
        internal bool Synced;

        internal ShortcutEntry(string[] fields)
        {
            Category = String.IsNullOrWhiteSpace(fields[0]) ? "自定义" : fields[0].Trim();
            Keys = fields[1].Trim();
            ShortcutUsage.TryParseChord(Keys, out Chord);
            if (fields.Length > 5) ExtraColumns = "\t" + String.Join("\t", fields, 5, fields.Length - 5);
            Title = fields[2].Trim();
            Detail = fields[3].Trim();
            KeySearch = GuideData.Normalize(Keys).Replace(" ", "");
            DescriptionSearch = GuideData.Normalize(Category + " " + Title + " " + Detail + " " + GuideData.CardDetail(Detail));
            Aliases = fields.Length > 4 ? fields[4] : "";
            AliasSearch = GuideData.Normalize(Aliases);
        }
    }

    internal static partial class GuideData
    {
        private static string TablePath { get { return Path.Combine(DrawingApps.DirectoryPath,"快捷键.tsv"); } }
        private static readonly Dictionary<string, string> ShortDetails = SaiLines()
            .Where(line => !line.StartsWith("#")).Select(line => line.Split('\t'))
            .Where(fields => fields.Length >= 6).ToDictionary(fields => fields[3], fields => fields[5]);
        private static List<CatalogLine> document = LoadInitial();
        internal static event Action CatalogChanged;

        internal static bool TryLeaveApp(out string error)
        {
            if (ProfileSync.Editing || SaiKeySync.Writing)
            {
                error = "请先保存或取消正在编辑的快捷键。";
                return false;
            }
            return ShortcutUsage.FlushForSwitch(out error);
        }

        // DrawingApps has selected the new directory, but hasn't notified any UI yet.
        // The guide and its lookup table must already agree when observers run.
        internal static void LoadApp()
        {
            ProfileSync.SwitchApp();
            SetDocument(LoadInitial());
        }

        internal static string CardDetail(string detail)
        {
            string compact;
            return DrawingApps.IsSai && ShortDetails.TryGetValue(detail, out compact) ? compact : detail;
        }

        private static void SetDocument(List<CatalogLine> updated)
        {
            document = updated;
            RebuildProfileView();
            ShortcutUsage.RefreshLiveCatalogs();
            var changed = CatalogChanged;
            if (changed != null) changed();
        }

        private sealed class CatalogLine
        {
            public readonly string Text;
            public readonly ShortcutEntry Entry;

            public CatalogLine(string text)
            {
                Text = text;
                if (String.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith("#")) return;
                var fields = text.Split('\t');
                if (fields.Length >= 4 && !String.IsNullOrWhiteSpace(fields[1]) && !String.IsNullOrWhiteSpace(fields[2]))
                    Entry = new ShortcutEntry(fields);
            }
        }

        internal static string Normalize(string text)
        {
            return (text ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant()
                .Replace("control", "ctrl").Replace("＋", "+").Replace("　", " ").Trim();
        }

        private static List<CatalogLine> LoadInitial()
        {
            try
            {
                return ReadLines().Select(line => new CatalogLine(line)).ToList();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return DefaultLines().Select(line => new CatalogLine(line)).ToList();
        }

        private static string[] ReadLines()
        {
            try { return File.ReadAllLines(TablePath, Encoding.UTF8); }
            catch (FileNotFoundException) { return DefaultLines(); }
            catch (DirectoryNotFoundException) { return DefaultLines(); }
        }

        private static string[] DefaultLines()
        {
            return DrawingApps.IsSai ? SaiLines() : AppCatalog.Lines(DrawingApps.Id);
        }

        private static string[] SaiLines()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AtriKeys.shortcuts.tsv"))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                var lines = new List<string>();
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
                return lines.ToArray();
            }
        }

        internal static ShortcutEntry SaveEntry(ShortcutEntry original, string category, string keys, string title, string detail, string aliases)
        {
            if (String.IsNullOrWhiteSpace(keys) || String.IsNullOrWhiteSpace(title))
                throw new ArgumentException("请填写快捷键和名称。");
            string[] fields = { String.IsNullOrWhiteSpace(category) ? "自定义" : category.Trim(),
                keys.Trim(), title.Trim(), (detail ?? "").Trim(), aliases ?? "" };
            if (fields.Any(s => s.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0))
                throw new ArgumentException("每一栏请使用单行文字，并用空格代替制表符。");
            if (fields[0].StartsWith("#", StringComparison.Ordinal))
                throw new ArgumentException("类别的开头请使用文字。清单文件把 # 开头的行作为注释。");
            var replacement = new CatalogLine(String.Join("\t", fields) + (original == null ? "" : original.ExtraColumns));
            Commit(original, replacement);
            if (original != null && original.Sources != null && profileView != null)
                return profileView.FirstOrDefault(e => e.Sources != null && e.Sources.Any(original.Sources.Contains))
                    ?? replacement.Entry;
            return replacement.Entry;
        }

        internal static void DeleteEntry(ShortcutEntry entry)
        {
            if (entry == null) throw new ArgumentException("请选择要删除的条目。");
            Commit(entry, null);
        }

        private static void Commit(ShortcutEntry original, CatalogLine replacement)
        {
            try
            {
                if (original != null && original.Sources != null)
                {
                    CommitProfileEdit(original, replacement);
                    return;
                }
                // Preserve external edits to other rows, comments, and duplicate shortcuts.
                // Match rows by their complete verbatim contents, in occurrence order.
                var known = document.GroupBy(row => row.Text)
                    .ToDictionary(group => group.Key, group => new Queue<CatalogLine>(group));
                var current = new List<CatalogLine>();
                foreach (string line in ReadLines())
                {
                    Queue<CatalogLine> matches;
                    current.Add(known.TryGetValue(line, out matches) && matches.Count != 0
                        ? matches.Dequeue() : new CatalogLine(line));
                }
                if (original == null)
                {
                    current.Add(replacement);
                }
                else
                {
                    int index = current.FindIndex(row => row.Entry == original);
                    if (index < 0)
                    {
                        SetDocument(current);
                        throw new InvalidOperationException("这条快捷键已在其他位置修改或删除。请返回清单，重新选择。");
                    }
                    if (replacement == null) current.RemoveAt(index);
                    else current[index] = replacement;
                }
                string text = String.Join(Environment.NewLine, current.Select(row => row.Text));
                if (current.Count != 0) text += Environment.NewLine;
                WriteTextAtomically(TablePath, text);
                SetDocument(current);
            }
            catch (IOException ex) { throw new IOException("清单未能保存，请检查文件是否被占用或磁盘空间是否足够。", ex); }
            catch (UnauthorizedAccessException ex) { throw new IOException("清单未能保存，请检查程序目录及快捷键.tsv 的写入权限。", ex); }
        }

        internal static void WriteTextAtomically(string path, string text)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                {
                    writer.Write(text);
                    writer.Flush();
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        internal static IEnumerable<ShortcutEntry> CommandChoices()
        {
            return document.Where(c => c.Entry != null && (CommandTitles.Contains(c.Entry.Title) || c.Entry.Chord > 255))
                .Select(c => c.Entry).Where(e => !SaiKeyBinding.Reserved(e.Chord));
        }

        internal static List<ShortcutEntry> Search(string query)
        {
            string normalized = Normalize(query);
            var entries = profileView ?? document.Where(row => row.Entry != null).Select(row => row.Entry);
            if (normalized.Length == 0) return entries.ToList();
            // Resolve complete chords before treating + as a search separator.
            int parsed;
            if (ShortcutUsage.TryParseCombination(normalized, out parsed))
            {
                var exact = entries.Where(e => e.Chord == parsed).ToList();
                if (exact.Count > 0 || normalized.EndsWith("+", StringComparison.Ordinal)) return exact;
            }
            var terms = Regex.Split(normalized, @"\s+").Where(x => x != "+").ToArray();
            if (terms.Length == 0) return new List<ShortcutEntry>();
            string chord = String.Concat(terms).Replace("+", "");
            bool singleLetter = normalized.Length == 1 && normalized[0] >= 'a' && normalized[0] <= 'z';
            if (chord.StartsWith("ctrl") || chord.StartsWith("shift") || chord.StartsWith("alt"))
            {
                var exact = entries.Where(e => e.KeySearch.Replace("+", "") == chord).ToList();
                if (exact.Count > 0) return exact;
            }
            return entries.Where(e => e.KeySearch.Replace("+", "") == chord ||
                    (singleLetter ? e.KeySearch.EndsWith("+" + normalized, StringComparison.Ordinal) :
                    terms.All(t => e.KeySearch.Contains(t) || e.DescriptionSearch.Contains(t) || e.AliasSearch.Contains(t))))
                .OrderBy(e => e.KeySearch.Replace("+", "") == chord ? 0 :
                    e.Title.IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2)
                .ToList();
        }
    }
}
