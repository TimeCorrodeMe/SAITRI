using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace AtriKeys
{
    // SAI assigns each tool (including each link) its own numbered file. Names,
    // groups, layouts, shortcuts and brush parameters are all mutable.
    internal static class BrushShelf
    {
        internal const int RecentLimit = 24;
        internal const int NameLimit = 32;
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Dictionary<string, Shelf> Cache =
            new Dictionary<string, Shelf>(StringComparer.OrdinalIgnoreCase);
        internal static string Error { get; private set; }

        private sealed class Shelf
        {
            internal readonly List<int> Favorites = new List<int>();
            internal readonly List<int> Recent = new List<int>();
            internal readonly List<int> Layout = new List<int>();
            internal readonly Dictionary<int,string[]> Tags = new Dictionary<int,string[]>();
            internal readonly Dictionary<string,List<int>> Collections =
                new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
            internal string FilePath;
            internal bool Unreadable;

            internal Shelf Copy()
            {
                var copy = new Shelf { FilePath = FilePath };
                copy.Favorites.AddRange(Favorites);
                copy.Recent.AddRange(Recent);
                copy.Layout.AddRange(Layout);
                foreach (var item in Tags) copy.Tags.Add(item.Key, item.Value);
                foreach (var item in Collections) copy.Collections.Add(item.Key, new List<int>(item.Value));
                return copy;
            }
        }

        private static bool FileProblem(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException
                || error is ArgumentException || error is InvalidDataException || error is NotSupportedException;
        }

        private static string PathFor(string profile)
        {
            using (var sha = SHA256.Create())
            {
                string key = BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(profile.ToUpperInvariant()))).Replace("-", "");
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "画笔集", key + ".tsv");
            }
        }

        private static bool ValidName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= NameLimit && !name.Any(Char.IsControl);
        }

        private static Shelf Get(SaiProfile profile)
        {
            Shelf shelf;
            if (Cache.TryGetValue(profile.SettingsPath, out shelf)) return shelf;
            shelf = new Shelf { FilePath = PathFor(profile.SettingsPath) };
            try
            {
                var lines = File.ReadAllLines(shelf.FilePath, Utf8);
                if (lines.Length < 2) throw new InvalidDataException();
                for (int i = 0; i < lines.Length; i++)
                {
                    var fields = lines[i].Split('\t');
                    if (fields.Length < 2) throw new InvalidDataException();
                    if (i > 1 && fields[0] == "tags")
                    {
                        int id;
                        if (!Int32.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                            id <= 0 || fields.Skip(2).Any(name => !ValidName(name))) throw new InvalidDataException();
                        shelf.Tags.Add(id, fields.Skip(2).ToArray());
                        continue;
                    }
                    bool layout = i > 1 && fields[0] == "layout";
                    if (!layout && fields[0] != (i == 0 ? "favorites" : i == 1 ? "recent" : "set"))
                        throw new InvalidDataException();
                    var ids = i == 0 ? shelf.Favorites : i == 1 ? shelf.Recent : layout ? shelf.Layout : new List<int>();
                    if (i > 1 && !layout)
                    {
                        if (!ValidName(fields[1])) throw new InvalidDataException();
                        shelf.Collections.Add(fields[1], ids);
                    }
                    var seen = new HashSet<int>();
                    for (int j = 2; j < fields.Length; j++)
                    {
                        int id;
                        if (!Int32.TryParse(fields[j], NumberStyles.None, CultureInfo.InvariantCulture, out id)
                            || id <= 0) throw new InvalidDataException();
                        if (seen.Add(id)) ids.Add(id);
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex)
            {
                if (!FileProblem(ex)) throw;
                // Never replace a file that we could not completely read.
                shelf = new Shelf { FilePath = shelf.FilePath, Unreadable = true };
                Error = "无法读取画笔集，已保留原文件。";
            }
            Cache.Add(profile.SettingsPath, shelf);
            return shelf;
        }

        private static void Append(StringBuilder text, string kind, string name, IEnumerable<int> ids)
        {
            text.Append(kind).Append('\t').Append(name);
            foreach (var id in ids) text.Append('\t').Append(id.ToString(CultureInfo.InvariantCulture));
            text.AppendLine();
        }

        private static bool Change(SaiProfile profile, Action<Shelf> edit)
        {
            lock (Gate)
            {
                if (profile == null || Get(profile).Unreadable)
                {
                    Error = "画笔集不可用，已保留原文件。";
                    return false;
                }
                var next = Get(profile).Copy();
                Error = null;
                edit(next);
                if (Error != null) return false;
                var text = new StringBuilder();
                Append(text, "favorites", "", next.Favorites);
                Append(text, "recent", "", next.Recent);
                foreach (var item in next.Collections) Append(text, "set", item.Key, item.Value);
                if (next.Layout.Count != 0) Append(text, "layout", "", next.Layout);
                foreach (var item in next.Tags)
                    text.Append("tags\t").Append(item.Key.ToString(CultureInfo.InvariantCulture)).Append('\t')
                        .AppendLine(String.Join("\t", item.Value));
                try { GuideData.WriteTextAtomically(next.FilePath, text.ToString()); }
                catch (Exception ex)
                {
                    if (!FileProblem(ex)) throw;
                    Error = "未保存。请检查 SAITRI 画笔集目录的写入权限。";
                    return false;
                }
                Cache[profile.SettingsPath] = next;
                return true;
            }
        }

        internal static bool IsFavorite(SaiProfile profile, SaiTool tool)
        {
            lock (Gate) return profile != null && tool != null && Get(profile).Favorites.Contains(tool.Id);
        }

        internal static bool ToggleFavorite(SaiProfile profile, SaiTool tool)
        {
            return Change(profile, shelf => {
                if (tool == null || !tool.IsBrush || tool.Id <= 0) Error = "未找到可收藏的画笔。";
                else if (!shelf.Favorites.Remove(tool.Id)) shelf.Favorites.Insert(0, tool.Id);
            });
        }

        internal static void Record(SaiProfile profile, SaiTool tool)
        {
            if (profile == null || tool == null || !tool.IsBrush || tool.Id <= 0) return;
            lock (Gate)
            {
                if (Get(profile).Recent.FirstOrDefault() == tool.Id) return;
                Change(profile, shelf => {
                    shelf.Recent.Remove(tool.Id);
                    shelf.Recent.Insert(0, tool.Id);
                    if (shelf.Recent.Count > RecentLimit) shelf.Recent.RemoveRange(RecentLimit, shelf.Recent.Count - RecentLimit);
                });
            }
        }

        internal static SaiTool Previous(SaiProfile profile)
        {
            if(profile==null)return null;
            lock(Gate)
            {
                var ids=Get(profile).Recent;
                if(ids.Count<2)return null;
                bool first=true;
                foreach(int id in ids)
                {
                    var brush=profile.Brushes.Find(t=>t.Id==id);
                    if(brush==null)continue;
                    if(!first)return brush;
                    first=false;
                }
                return null;
            }
        }

        internal static List<SaiTool> QuickList(SaiProfile profile)
        {
            if (profile == null) return new List<SaiTool>();
            lock (Gate)
            {
                var shelf = Get(profile);
                return Order(profile.Brushes, shelf.Favorites.Concat(shelf.Recent), true);
            }
        }

        private static List<SaiTool> Order(List<SaiTool> tools, IEnumerable<int> ids, bool includeOthers)
        {
            var grouped = tools.ToLookup(tool => tool.Id);
            var placed = new HashSet<int>();
            var ordered = new List<SaiTool>(includeOthers ? tools.Count : 0);
            foreach (var id in ids)
            {
                if (placed.Add(id)) ordered.AddRange(grouped[id]);
            }
            if (includeOthers) foreach (var tool in tools) if (!placed.Contains(tool.Id)) ordered.Add(tool);
            return ordered;
        }

        internal static int Count(SaiProfile profile, HashSet<int> active, bool recent, string name)
        {
            lock (Gate)
            {
                var shelf = Get(profile);
                var ids = recent ? shelf.Recent : shelf.Favorites;
                if (name != null && !shelf.Collections.TryGetValue(name, out ids)) return 0;
                return ids.Count(active.Contains);
            }
        }

        internal static bool Contains(SaiProfile profile, string name, int id)
        {
            lock (Gate)
            {
                List<int> ids;
                return Get(profile).Collections.TryGetValue(name, out ids) && ids.Contains(id);
            }
        }

        internal static bool HasLayout(SaiProfile profile)
        {
            lock (Gate) return Get(profile).Layout.Count > 0;
        }

        internal static List<SaiTool> Arranged(SaiProfile profile)
        {
            lock (Gate)
            {
                var layout = Get(profile).Layout;
                return layout.Count == 0 ? profile.Brushes : Order(profile.Brushes, layout, true);
            }
        }

        internal static bool ResetLayout(SaiProfile profile)
        {
            return Change(profile, shelf => shelf.Layout.Clear());
        }

        // Dragging in a subset repositions the source relative to its neighbour
        // in the full list. No SAI group, tool file or slot is reordered.
        internal static bool Move(SaiProfile profile, int source, int target, bool after, bool favorites, string collection)
        {
            return Change(profile, shelf => {
                List<int> ids;
                if (favorites) ids = shelf.Favorites;
                else if (collection != null)
                {
                    if (!shelf.Collections.TryGetValue(collection, out ids)) { Error = "画笔集已不存在。"; return; }
                }
                else
                {
                    ids = shelf.Layout;
                    var known = new HashSet<int>(ids);
                    foreach (var tool in profile.Brushes) if (known.Add(tool.Id)) ids.Add(tool.Id);
                }
                if (!ids.Remove(source) || !ids.Contains(target)) { Error = "请在当前列表中拖动画笔。"; return; }
                ids.Insert(ids.IndexOf(target) + (after ? 1 : 0), source);
            });
        }

        // Snapshots are replaced on save and are shared by searches and visible cards.
        internal static Dictionary<int,string[]> TagIndex(SaiProfile profile)
        {
            lock (Gate) return Get(profile).Tags;
        }

        internal static bool SetTags(SaiProfile profile, SaiTool tool, string text)
        {
            var names = text.Split(new[]{' ', '\t', ',', '，', '、', '＃', '#', '　'}, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return Change(profile, shelf => {
                if (names.Any(name => !ValidName(name))) Error = "每个标签最多 32 个字符。";
                else if (names.Length == 0) shelf.Tags.Remove(tool.Id);
                else shelf.Tags[tool.Id] = names;
            });
        }

        internal static List<SaiTool> Filter(SaiProfile profile, List<SaiTool> tools, bool recent, string name)
        {
            lock (Gate)
            {
                var shelf = Get(profile);
                if (name == null) return Order(tools, recent ? shelf.Recent : shelf.Favorites, false);
                List<int> ids;
                return shelf.Collections.TryGetValue(name, out ids) ? Order(tools, ids, false) : new List<SaiTool>();
            }
        }

        internal static List<string> Names(SaiProfile profile)
        {
            lock (Gate) return Get(profile).Collections.Keys.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        internal static bool Create(SaiProfile profile, string name, SaiTool first)
        {
            return Change(profile, shelf => {
                if (!ValidName(name)) Error = "请输入 1 至 32 个字符的名称。";
                else if (shelf.Collections.ContainsKey(name)) Error = "已有同名画笔集。";
                else shelf.Collections.Add(name, first == null ? new List<int>() : new List<int> { first.Id });
            });
        }

        internal static bool Delete(SaiProfile profile, string name)
        {
            return Change(profile, shelf => {
                if (!shelf.Collections.Remove(name)) Error = "画笔集已不存在。";
            });
        }

        internal static bool ToggleMember(SaiProfile profile, string name, SaiTool tool)
        {
            return Change(profile, shelf => {
                List<int> ids;
                if (!shelf.Collections.TryGetValue(name, out ids)) Error = "画笔集已不存在。";
                else if (!ids.Remove(tool.Id)) ids.Add(tool.Id);
            });
        }
    }
}
