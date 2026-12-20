using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    // Raster tools are stored separately from SAI's executable and from the
    // application command shortcuts. This reader never changes the profile.
    internal sealed class SaiProfile
    {
        private const string Vendor = "SYSTEMAX Software Development";
        private const string Product = "SAIv2";
        private const string SetName = "_0.saitset";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex FilePattern = new Regex(
            @"^(?:_0\.saitset|_[0-9]+\.saitgrp|[0-9]+\.sait(?:dat|lnk))$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal string SettingsPath { get; private set; }
        internal string ToolsPath { get; private set; }
        internal string Fingerprint { get; private set; }
        internal int ToolCount { get; private set; }
        internal int CurrentGroupId { get; private set; }
        internal readonly List<SaiToolGroup> Groups = new List<SaiToolGroup>();
        internal readonly List<SaiTool> Tools = new List<SaiTool>();
        internal readonly List<SaiTool> Brushes = new List<SaiTool>();
        private volatile string stamp;
        private string materialStamp;

        internal static List<SaiProfile> Detect()
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var roots = new[] {
                docs, home.Length == 0 ? "" : Path.Combine(home, "Documents"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            };
            return DetectIn(roots);
        }

        // The Windows Documents known folder may be redirected, e.g. to OneDrive.
        // A directory named SAIv2 is not sufficient: it may contain caches only.
        internal static List<SaiProfile> DetectIn(IEnumerable<string> roots)
        {
            var result = new List<SaiProfile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                if (String.IsNullOrWhiteSpace(root)) continue;
                try
                {
                    var dir = Path.GetFullPath(Path.Combine(root, Vendor, Product, "settings"));
                    if (!seen.Add(dir) || !File.Exists(Path.Combine(dir, "custool", "nrm", SetName))) continue;
                    result.Add(Load(dir));
                }
                catch (Exception ex) { if (!IsFileProblem(ex)) throw; }
            }
            return result;
        }

        private static bool IsFileProblem(Exception e)
        {
            return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException
                || e is SecurityException || e is ArgumentException || e is NotSupportedException;
        }

        private static string Locate(string folder)
        {
            if (String.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                throw new DirectoryNotFoundException("请选择 SAI2 的 settings 文件夹。");
            var selected = new DirectoryInfo(folder);
            if (selected.Name.Equals("nrm", StringComparison.OrdinalIgnoreCase) && selected.Parent != null)
                selected = selected.Parent;
            if (selected.Name.Equals("custool", StringComparison.OrdinalIgnoreCase) && selected.Parent != null)
                selected = selected.Parent;
            string dir = selected.FullName;
            foreach (var candidate in new[] { dir, Path.Combine(dir, "settings"), Path.Combine(dir, Product, "settings"),
                Path.Combine(dir, Vendor, Product, "settings") })
                if (File.Exists(Path.Combine(candidate, "custool", "nrm", SetName)))
                    return candidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            throw new InvalidDataException("找不到 SAI2 的工具分组，请选择包含 custool 的 settings 文件夹。");
        }

        internal FileInfo[] Files()
        {
            return new DirectoryInfo(ToolsPath).GetFiles("*.sait*", SearchOption.TopDirectoryOnly)
                .Where(f => FilePattern.IsMatch(f.Name)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static string Stamp(FileInfo[] files)
        {
            var s = new StringBuilder();
            foreach (var f in files)
                s.Append(f.Name).Append(':').Append(f.Length).Append(':').Append(f.LastWriteTimeUtc.Ticks).Append('|');
            return s.ToString();
        }

        private string MaterialStamp()
        {
            // Only stat BMPs referenced by active tools. Never load the entire
            // user's texture library just to discover one replaced brush tip.
            var paths = Brushes.SelectMany(b => new[] { ResolveTip(b), ResolveTexture(b) })
                .Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
            var s = new StringBuilder();
            foreach (var path in paths)
            {
                var file = new FileInfo(path);
                s.Append(path.Substring(SettingsPath.Length)).Append(':').Append(file.Length)
                    .Append(':').Append(file.LastWriteTimeUtc.Ticks).Append('|');
            }
            return s.ToString();
        }

        // Polling only reads metadata. A second stamp check in Load
        // rejects a partially saved SAI profile rather than replacing a good one.
        internal bool HasChanged()
        {
            try { return Stamp(Files()) != stamp || MaterialStamp() != materialStamp; }
            catch (Exception ex) { if (!IsFileProblem(ex)) throw; return true; }
        }

        // SAI may rewrite identical tool files. Keep the profile and tool objects
        // held by the gallery valid without rebuilding an open comparison.
        internal bool RefreshStamp(SaiProfile latest)
        {
            if (latest == this) return true;
            if (latest.Fingerprint != Fingerprint ||
                !String.Equals(latest.SettingsPath, SettingsPath, StringComparison.OrdinalIgnoreCase)) return false;
            stamp = latest.stamp;
            return true;
        }

        internal static SaiProfile Load(string folder)
        {
            var profile = new SaiProfile { SettingsPath = Locate(folder) };
            profile.ToolsPath = Path.Combine(profile.SettingsPath, "custool", "nrm");
            var files = profile.Files();
            profile.stamp = Stamp(files);
            var records = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data, Utf8))
            using (var sha = SHA256.Create())
            {
                foreach (var file in files)
                {
                    if (file.Length > 1024 * 1024 || data.Length + file.Length > 32 * 1024 * 1024)
                        throw new InvalidDataException("SAI2 工具配置文件过大，请检查所选目录。");
                    byte[] bytes;
                    using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new BinaryReader(stream))
                    {
                        bytes = reader.ReadBytes((int)file.Length);
                        if (bytes.Length != file.Length || stream.ReadByte() != -1) throw Changing();
                    }
                    writer.Write(file.Name);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                    records.Add(file.Name, new Record(file.Name, bytes));
                }
                profile.Populate(records);
                profile.materialStamp = profile.MaterialStamp();
                writer.Write(profile.materialStamp);
                writer.Flush();
                data.Position = 0;
                profile.Fingerprint = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            }
            if (profile.HasChanged()) throw Changing();
            return profile;
        }

        private static IOException Changing()
        {
            return new IOException("SAI2 正在更新工具配置，请稍后重试。");
        }

        // Slot numbers may be sparse and may differ from the order in the file.
        private sealed class Record
        {
            internal readonly Dictionary<string, string> Values =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            internal readonly SortedDictionary<int, int> Slots = new SortedDictionary<int, int>();

            internal Record(string name, byte[] bytes)
            {
                string text;
                try { text = Utf8.GetString(bytes).TrimStart('\uFEFF'); }
                catch (DecoderFallbackException ex) { throw new InvalidDataException("无法读取工具文件 " + name, ex); }
                bool hasSlots = name.EndsWith(".saitgrp", StringComparison.OrdinalIgnoreCase)
                    || name.Equals(SetName, StringComparison.OrdinalIgnoreCase);
                using (var reader = new StringReader(text))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line == "--EOF--") return;
                        int split = line.IndexOf('=');
                        if (split < 1) continue;
                        string key = line.Substring(0, split);
                        string value = line.Substring(split + 1);
                        int slot, id;
                        if (hasSlots && Int32.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out slot))
                        {
                            if (!Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id))
                                throw new InvalidDataException("工具编号无效 " + name);
                            if (id > 0) Slots[slot] = id;
                        }
                        else if (value.Length >= 2 && value[1] == ':')
                            Values[key] = value.Substring(2).Replace('\t', ' ').Replace("\0", "").Trim();
                    }
                }
                throw new InvalidDataException("工具文件尚未写完或格式不兼容 " + name);
            }

            internal string Get(string key)
            {
                string value;
                return Values.TryGetValue(key, out value) ? value : "";
            }

            internal int Number(string key, int fallback = 0)
            {
                int n;
                return Int32.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
            }
        }

        private static Record Required(Dictionary<string, Record> records, string name)
        {
            Record record;
            if (!records.TryGetValue(name, out record)) throw new InvalidDataException("缺少工具文件 " + name);
            return record;
        }

        private void Populate(Dictionary<string, Record> records)
        {
            var set = Required(records, SetName);
            CurrentGroupId = set.Number("curgid");
            var targets = new HashSet<int>();
            foreach (int groupId in set.Slots.Values.Distinct())
            {
                var info = Required(records, "_" + groupId + ".saitgrp");
                string name = info.Get("name");
                var group = new SaiToolGroup { Id = groupId, Name = name.Length == 0 ? "分组 " + groupId : name,
                    Keys = KeyName(info.Number("vkc")), VirtualKey = info.Number("vkc",-1) };
                Groups.Add(group);
                foreach (var pair in info.Slots)
                {
                    int slot = pair.Value;
                    int id = slot;
                    Record link;
                    var visited = new HashSet<int>();
                    while (records.TryGetValue(id + ".saitlnk", out link))
                    {
                        // Only resolve raster links. IDs from ink/shapes overlap this namespace.
                        if (link.Number("tarcat") != 1) { id = 0; break; }
                        if (!visited.Add(id) || (id = link.Number("tarid")) <= 0)
                            throw new InvalidDataException("工具链接无效 " + slot + ".saitlnk");
                    }
                    if (id == 0) continue;
                    var tool = Required(records, id + ".saitdat");
                    string kind = tool.Get("tidstr").ToLowerInvariant();
                    if (kind.Length == 0) throw new InvalidDataException("缺少工具类型 " + id + ".saitdat");
                    int density = tool.Number("curdens", (int)Math.Round(tool.Number("opacity", 255) * (100.0 / 255)));
                    var item = new SaiTool {
                        Id = slot, GridIndex = pair.Key, TargetId = id, Group = group.Name, GroupId = group.Id,
                        Name = tool.Get("name").Length == 0 ? kind : tool.Get("name"),
                        Kind = kind, Keys = KeyName(tool.Number("vkc")), VirtualKey = tool.Number("vkc",-1),
                        Size = Math.Max(0, tool.Number("cursize")) / 10.0,
                        Density = Math.Max(0, Math.Min(100, density)),
                        MinSize = Math.Max(0, Math.Min(100, tool.Number("minsize"))),
                        Tip = tool.Get("fomnam"), Texture = tool.Get("texnam"), Parameters = tool.Values
                    };
                    group.Tools.Add(item);
                    Tools.Add(item);
                    if (item.IsBrush) Brushes.Add(item);
                    targets.Add(id);
                }
            }
            ToolCount = targets.Count;
            if (ToolCount == 0) throw new InvalidDataException("这份配置没有可读取的 SAI2 普通图层工具。");
        }

        // vkc is a virtual key for the individual tool. Never invent a modifier
        // or map opaque application commands to guessed shortcuts.
        internal static string KeyName(int key)
        {
            if ((key >= 'A' && key <= 'Z') || (key >= '0' && key <= '9')) return ((char)key).ToString();
            if (key >= 0x70 && key <= 0x87) return "F" + (key - 0x6F);
            if (key >= 0x60 && key <= 0x69) return "NumPad" + (key - 0x60);
            switch (key)
            {
                case 0x08: return "Backspace"; case 0x09: return "Tab"; case 0x0D: return "Enter";
                case 0x1B: return "Esc"; case 0x20: return "Space"; case 0x21: return "PageUp";
                case 0x22: return "PageDown"; case 0x23: return "End"; case 0x24: return "Home";
                case 0x25: return "Left"; case 0x26: return "Up"; case 0x27: return "Right";
                case 0x28: return "Down"; case 0x2D: return "Insert"; case 0x2E: return "Delete";
                case 0x6A: return "NumPad*"; case 0x6B: return "NumPadAdd"; case 0x6D: return "NumPad-";
                case 0x6E: return "NumPad."; case 0x6F: return "NumPad/";
                case 0xBA: return ";"; case 0xBB: return "="; case 0xBC: return ",";
                case 0xBD: return "-"; case 0xBE: return "."; case 0xBF: return "/";
                case 0xC0: return "\x60"; case 0xDB: return "["; case 0xDC: return "\\";
                case 0xDD: return "]"; case 0xDE: return "'";
                default: return "";
            }
        }

        internal string ResolveTip(SaiTool tool)
        {
            string category;
            if (tool == null || !tool.Parameters.TryGetValue("fomcat", out category)) return null;
            switch (category)
            {
                case "1": return Material(@"brushfom\blotmap", tool.Tip);
                case "2": return Material(@"brushfom\bristle", tool.Tip);
                case "3": return Material(@"brushfom\brshape", tool.Tip);
                case "4": return Material("scatter", tool.Tip);
                default: return null;
            }
        }

        internal string ResolveTexture(SaiTool tool)
        {
            return tool == null ? null : Material("brushtex", tool.Texture);
        }

        private string Material(string category, string name)
        {
            // Treat profile values as filenames only. No paths, UNC references,
            // alternate streams or active content from the profile.
            if (String.IsNullOrWhiteSpace(name) || name.Length > 240 || name == "." || name == ".."
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || SettingsPath.StartsWith(@"\\"))
                return null;
            try
            {
                var file = new FileInfo(Path.Combine(SettingsPath, category, name + ".bmp"));
                return file.Exists && file.Length >= 54 && file.Length <= 32 * 1024 * 1024 ? file.FullName : null;
            }
            catch (Exception ex) { if (!IsFileProblem(ex)) throw; return null; }
        }
    }

    internal sealed class SaiToolGroup
    {
        internal int Id, VirtualKey;
        internal string Name, Keys;
        internal readonly List<SaiTool> Tools = new List<SaiTool>();
    }

    internal sealed class SaiTool
    {
        internal int Id, TargetId, GroupId, GridIndex, Density, MinSize, VirtualKey;
        internal double Size;
        internal string Group, Name, Kind, Keys, Tip, Texture;
        internal Dictionary<string, string> Parameters;
        internal bool IsLink { get { return TargetId != Id; } }
        internal bool IsBrush
        {
            get
            {
                switch (Kind)
                {
                    case "pencil": case "airbrush": case "brush": case "marker": case "water":
                    case "blur": case "smudge": case "scatter": case "effpen": case "binpen":
                    case "dotpen": return true;
                    default: return false;
                }
            }
        }
    }
}
