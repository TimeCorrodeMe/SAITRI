using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    // Positive IDs identify the original .saitdat even when a group contains a
    // link. Negative IDs identify group tabs. Zero is a user-specified command.
    internal sealed class SaiKeyTarget
    {
        internal int Id, Key;
        internal string Name, Kind, Group;
        internal static IEnumerable<SaiKeyTarget> List(SaiProfile profile)
        {
            var seen = new HashSet<int>();
            foreach (var group in profile.Groups)
            {
                yield return new SaiKeyTarget { Id = -group.Id, Name = group.Name, Kind = "group",
                    Key = group.VirtualKey, Group = "切换分组" };
                foreach (var tool in group.Tools)
                    if (seen.Add(tool.TargetId))
                        yield return new SaiKeyTarget { Id = tool.TargetId, Name = tool.Name, Kind = tool.Kind,
                            Key = tool.VirtualKey, Group = group.Name };
            }
        }

        internal static SaiKeyTarget Command(string title, int chord)
        {
            return new SaiKeyTarget { Id = 0, Name = title, Kind = "command", Group = "命令映射", Key = chord };
        }

        internal bool Matches(SaiKeyBinding item)
        {
            return item != null && item.Id == Id && item.Kind == Kind && item.Name == Name &&
                (Id != 0 || Key == item.Before);
        }
    }

    internal enum KeyMode { Pending, Applied, Live }

    internal sealed class SaiKeyBinding
    {
        internal int Id, Before, After;
        internal string Kind, Name;
        internal string OriginalPeers = "", RestorePeers = "";
        internal KeyMode Mode;
        internal bool Pending { get { return Mode == KeyMode.Pending; } }
        internal bool Active { get { return Mode != KeyMode.Applied && After != 0 && RestorePeers.Length == 0; } }

        internal static SaiKeyBinding Create(SaiKeyTarget target, int key)
        {
            return new SaiKeyBinding { Id = target.Id, Kind = target.Kind, Name = target.Name,
                Before = target.Key, After = key, Mode = target.Id == 0 || key > 255 ? KeyMode.Live : KeyMode.Pending };
        }

        internal static string Label(int key)
        {
            return key == 0 ? "未设置" : Valid(key) ? ShortcutUsage.DisplayKeys(key) : "无法识别";
        }

        internal static bool Valid(int key)
        {
            return (key & ~0x700ff) == 0 && SaiProfile.KeyName(key & 255).Length != 0;
        }

        internal static bool Reserved(int key)
        {
            // Respect Windows session/menu shortcuts and the two SATRI launchers.
            int vk = key & 255;
            return !Valid(key) || vk == 0x7b || vk == 0x1b || vk == 0x09 ||
                key == 0x300c0 || (key & 0x200ff) == 0x20073 || (key & 0x300ff) == 0x3002e ||
                key == 0x30020 || key == 0x20020 || key == 0x10020 || key == 0x20;
        }

        internal bool SameSlot(SaiKeyBinding other)
        {
            return other.Id == Id && (Id != 0 || Before == other.Before);
        }

        private string Peers(IEnumerable<SaiKeyTarget> targets,int key)
        {
            if (key == 0 || Id == 0) return "";
            return String.Join(",",targets.Where(t=>t.Id!=Id && t.Key==key).Select(t=>t.Id).OrderBy(id=>id));
        }

        // SAI2 ships with some keys shared across tool groups. Undo may
        // restore that exact existing sharing but cannot create a new one.
        internal void RememberPeers(SaiProfile profile,SaiKeyBinding previous)
        {
            OriginalPeers = Peers(SaiKeyTarget.List(profile),Before);
            RestorePeers = previous != null && previous.Mode == KeyMode.Applied && previous.Name == Name &&
                previous.Kind == Kind && previous.Id == Id && previous.Before == After && previous.After == Before ?
                previous.OriginalPeers : "";
        }

        // Validate against the on-disk assignments AND the not-yet-applied
        // choices. Never free someone else's key by writing another preset.
        internal string Problem(SaiProfile profile, IEnumerable<SaiKeyBinding> others)
        {
            if (profile == null) return "请先关联 SAI2 配置。";
            if (String.IsNullOrWhiteSpace(Name)) return "请填写命令名称。";
            var targets = SaiKeyTarget.List(profile).ToList();
            if (Id != 0)
            {
                var source = targets.FirstOrDefault(t => t.Id == Id);
                if (source == null || !source.Matches(this)) return "工具已移除或改名，请取消原修改并重新选择。";
                if (source.Key != Before) return "SAI2 中的原键已更改，请核对后重新设置。";
                if (Before > 255 || (Before != 0 && !Valid(Before))) return "此工具没有可识别的键位字段，已保留原设置。";
            }
            else if (Reserved(Before)) return "请录入 SAI2 内已有的命令键，避开系统和窗口快捷键。";
            if (After == Before) return "请录入与原键不同的快捷键。";
            if (After == 0) return Id == 0 ? "请按下新快捷键。" : null;
            if (Reserved(After)) return "这个按键用于系统或窗口操作，请换一个键。";
            var owner = targets.FirstOrDefault(t => t.Id != Id && t.Key == After);
            if (owner != null && (RestorePeers.Length == 0 || Peers(targets,After) != RestorePeers))
                return Label(After) + " 已用于「" + owner.Name + "」，请先改键或清除它。";
            if (Id == 0 && targets.Any(t => t.Key == Before))
                return "原键已有工具占用，请在「工具与分组」中选中它。";
            foreach (var other in others)
            {
                if (other == this || !other.Active) continue;
                if (After == other.After || (other.Id == 0 && After == other.Before) ||
                    (Id == 0 && Before == other.After))
                    return "和「" + other.Name + "」的键位冲突，请先取消该修改。";
            }
            return null;
        }

        internal static List<SaiKeyBinding> Read(string file)
        {
            if (!File.Exists(file)) return new List<SaiKeyBinding>();
            string[] lines = File.ReadAllLines(file, new UTF8Encoding(false,true));
            if (lines.Length == 0 || lines[0] != Header) throw new InvalidDataException("键位记录格式无法识别。");
            return ReadRows(lines.Skip(1));
        }

        internal static List<SaiKeyBinding> ReadRows(IEnumerable<string> rows)
        {
            var entries = new List<SaiKeyBinding>();
            foreach (string line in rows)
            {
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                int id, before, after, mode;
                if (parts.Length != 8 || !Int32.TryParse(parts[0],out id) || !Int32.TryParse(parts[1],out before) ||
                    !Int32.TryParse(parts[2],out after) || !Int32.TryParse(parts[3],out mode) || mode < 0 || mode > 2 ||
                    (before != 0 && !Valid(before)) || (after != 0 && !Valid(after)) || before == after ||
                    (id == 0 && (mode != (int)KeyMode.Live || Reserved(before))) ||
                    (mode != (int)KeyMode.Live && (after > 255 || before > 255)) ||
                    (mode == (int)KeyMode.Live && Reserved(after)) || parts[4].Length == 0 || parts[5].Length == 0)
                    throw new InvalidDataException("键位记录不完整。");
                var item = new SaiKeyBinding { Id = id, Before = before, After = after, Mode = (KeyMode)mode,
                    Kind = parts[4], Name = parts[5], OriginalPeers = parts[6], RestorePeers = parts[7] };
                // One native undo record can coexist with a new pending change
                // or runtime alias. Cancelling that change keeps undo intact.
                if (entries.Any(e => item.SameSlot(e) && (e.Mode == KeyMode.Applied) == (item.Mode == KeyMode.Applied)))
                    throw new InvalidDataException("键位记录重复。");
                entries.Add(item);
            }
            return entries;
        }

        private const string Header = "# SATRI SAI2 shortcuts v1";
        internal static void Save(string file, IEnumerable<SaiKeyBinding> items)
        {
            var text = new StringBuilder().AppendLine(Header);
            AppendRows(text,items);
            GuideData.WriteTextAtomically(file,text.ToString());
        }

        internal static void AppendRows(StringBuilder text,IEnumerable<SaiKeyBinding> items)
        {
            foreach (var item in items)
            {
                if ((item.Kind + item.Name).IndexOfAny(new[]{'\r','\n','\t'}) >= 0)
                    throw new InvalidDataException("请使用单行名称。");
                text.Append(item.Id).Append('\t').Append(item.Before).Append('\t').Append(item.After).Append('\t')
                    .Append((int)item.Mode).Append('\t').Append(item.Kind).Append('\t').Append(item.Name).Append('\t')
                    .Append(item.OriginalPeers).Append('\t').AppendLine(item.RestorePeers);
            }
        }

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        // Work on the numeric field alone. Preserve the original BOM, newlines,
        // all unrelated fields and everything after the SAI end marker.
        internal byte[] WithKey(byte[] bytes)
        {
            string raw = Utf8.GetString(bytes);
            int eof = Regex.Match(raw,@"(?m)^--EOF--\r?$").Index;
            var matches = Regex.Matches(raw,@"(?m)^(?:\uFEFF)?vkc=I:([0-9]+)\r?$");
            int key;
            if (eof <= 0 || matches.Count != 1 || matches[0].Index >= eof ||
                Regex.Matches(raw,@"(?im)^(?:\uFEFF)?vkc=").Count != 1 ||
                !Int32.TryParse(matches[0].Groups[1].Value,out key) || key != Before)
                throw new InvalidDataException("键位字段缺失、重复或已变化，原文件未修改。");
            var digits = matches[0].Groups[1];
            return Utf8.GetBytes(raw.Substring(0,digits.Index) + After.ToString(CultureInfo.InvariantCulture) +
                raw.Substring(digits.Index + digits.Length));
        }

        internal SaiProfile Apply(string folder, string backupRoot, Func<bool> running)
        {
            if (!Pending || Id == 0 || After > 255 || After < 0 || Id == Int32.MinValue)
                throw new InvalidOperationException("此键位不能写入工具配置。");
            if (running()) throw new IOException("等待 SAI2 退出。");
            var profile = SaiProfile.Load(folder);
            if (!String.Equals(profile.SettingsPath,folder,StringComparison.OrdinalIgnoreCase))
                throw new IOException("SAI2 配置位置已变化。");
            var target = SaiKeyTarget.List(profile).FirstOrDefault(t => t.Id == Id);
            // Recover after a successful replacement followed by an interrupted
            // status save. There is no second write or duplicate backup.
            if (target != null && target.Matches(this) && target.Key == After) return profile;
            string problem = Problem(profile,new SaiKeyBinding[0]);
            if (problem != null) throw new InvalidOperationException(problem);
            string name = Id < 0 ? "_" + (-Id) + ".saitgrp" : Id + ".saitdat";
            string path = Path.Combine(profile.ToolsPath,name);
            string temporary = Path.Combine(profile.ToolsPath,Guid.NewGuid().ToString("N") + ".tmp");
            byte[] original = File.ReadAllBytes(path);
            byte[] replacement = WithKey(original);
            string backup = Path.Combine(backupRoot,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N").Substring(0,6));
            try
            {
                Directory.CreateDirectory(backup);
                File.WriteAllBytes(Path.Combine(backup,name),original);
                File.WriteAllText(Path.Combine(backup,"原位置.txt"),path,Utf8);
                File.WriteAllBytes(temporary,replacement);
                // Exclude other writers during the final comparison and replace.
                using (var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete))
                using (var reader = new BinaryReader(stream))
                {
                    if (running() || profile.HasChanged() || stream.Length != original.Length ||
                        !reader.ReadBytes(original.Length).SequenceEqual(original))
                        throw new IOException("SAI2 已启动或配置有变化，已暂停写入。");
                    File.Replace(temporary,path,null);
                }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            var latest = SaiProfile.Load(folder);
            if (!SaiKeyTarget.List(latest).Any(t => t.Matches(this) && t.Key == After))
                throw new IOException("写入后未能核对键位，请重新读取配置。");
            return latest;
        }
    }
}
