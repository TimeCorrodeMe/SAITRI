using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AtriKeys
{
    // The original single-key file stays readable until a multi-key operation
    // needs its extra state. A queue and its undo point share one atomic save.
    internal static class SaiKeyStorage
    {
        private const string StateHeader = "# SATRI SAI2 shortcuts v2";
        private const string SchemeHeader = "# SATRI SAI2 schemes v1";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);

        internal static void ValidateName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > 28 || name.Any(Char.IsControl))
                throw new InvalidDataException("方案名称请用 1 至 28 个字。");
        }

        private static int Number(string text)
        {
            int value;
            if (!Int32.TryParse(text,out value)) throw new InvalidDataException("无法读取键位编号。");
            return value;
        }

        private static List<SaiKeyBinding> ReadRows(Queue<string> lines,int count)
        {
            if (count < 0 || count > lines.Count) throw new InvalidDataException("键位记录不完整。");
            var rows = SaiKeyBinding.ReadRows(Enumerable.Range(0,count).Select(i => lines.Dequeue()));
            if (rows.Count != count) throw new InvalidDataException("键位记录有空行。");
            return rows;
        }

        private static void AppendPlan(StringBuilder text,SaiKeyPlan plan)
        {
            if (plan == null) { text.AppendLine("-"); return; }
            ValidateName(plan.Name);
            text.Append(plan.Name).Append('\t').Append(plan.Moves.Count).Append('\t').AppendLine(plan.Live.Count.ToString());
            SaiKeyBinding.AppendRows(text,plan.Moves);
            SaiKeyBinding.AppendRows(text,plan.Live);
        }

        private static SaiKeyPlan ReadPlan(Queue<string> lines)
        {
            string header = lines.Dequeue();
            if (header == "-") return null;
            var fields = header.Split('\t');
            if (fields.Length != 3) throw new InvalidDataException("待同步记录不完整。");
            ValidateName(fields[0]);
            var plan = new SaiKeyPlan { Name=fields[0], Moves=ReadRows(lines,Number(fields[1])),
                Live=ReadRows(lines,Number(fields[2])) };
            if (plan.Moves.Any(e=>!e.Pending || e.Id == 0) || plan.Live.Any(e=>e.Mode != KeyMode.Live))
                throw new InvalidDataException("键位记录类型无效。");
            return plan;
        }

        internal static List<SaiKeyBinding> Load(string file,out SaiKeyPlan queue,out SaiKeyPlan undo)
        {
            queue = undo = null;
            if (!File.Exists(file)) return new List<SaiKeyBinding>();
            var lines = new Queue<string>(File.ReadAllLines(file,Utf8));
            if (lines.Count == 0 || lines.Peek() != StateHeader) return SaiKeyBinding.Read(file);
            lines.Dequeue();
            var current = ReadRows(lines,Number(lines.Dequeue()));
            var waiting = ReadPlan(lines);
            var previous = ReadPlan(lines);
            if (lines.Count != 0 || (waiting != null && waiting.Moves.Count == 0))
                throw new InvalidDataException("待同步记录异常。");
            queue = waiting;
            undo = previous;
            return current;
        }

        internal static void Save(string file,List<SaiKeyBinding> entries,SaiKeyPlan queue,SaiKeyPlan undo)
        {
            if (queue == null && undo == null) { SaiKeyBinding.Save(file,entries); return; }
            var text = new StringBuilder().AppendLine(StateHeader).AppendLine(entries.Count.ToString());
            SaiKeyBinding.AppendRows(text,entries);
            AppendPlan(text,queue);
            AppendPlan(text,undo);
            GuideData.WriteTextAtomically(file,text.ToString());
        }

        internal static List<SaiKeyScheme> Schemes(string file)
        {
            var result = new List<SaiKeyScheme>();
            if (!File.Exists(file)) return result;
            var lines = new Queue<string>(File.ReadAllLines(file,Utf8));
            if (lines.Count == 0 || lines.Dequeue() != SchemeHeader) throw new InvalidDataException("无法读取键位方案。");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (lines.Count != 0)
            {
                var header = lines.Dequeue().Split('\t');
                if (header.Length != 3 || !names.Add(header[0])) throw new InvalidDataException("方案重复或不完整。");
                ValidateName(header[0]);
                int count = Number(header[1]);
                if (count < 0 || count > lines.Count) throw new InvalidDataException("方案中的工具数不正确。");
                var scheme = new SaiKeyScheme { Name = header[0] };
                var seen = new HashSet<int>();
                for (int i=0; i<count; i++)
                {
                    var row = lines.Dequeue().Split('\t');
                    if (row.Length != 4) throw new InvalidDataException("方案中的工具记录不完整。");
                    var t = new SaiKeyTarget { Id = Number(row[0]), Key = Number(row[1]), Kind = row[2], Name = row[3] };
                    if (t.Id == 0 || !seen.Add(t.Id) || t.Key < 0 || t.Key > 255 ||
                        (t.Key > 0 && !SaiKeyBinding.Valid(t.Key))) throw new InvalidDataException("方案中的工具或按键无效。");
                    scheme.Native.Add(t);
                }
                scheme.Live = ReadRows(lines,Number(header[2]));
                if (scheme.Live.Any(e=>e.Mode != KeyMode.Live)) throw new InvalidDataException("方案映射无效。");
                result.Add(scheme);
            }
            return result;
        }

        internal static void SaveSchemes(string file,List<SaiKeyScheme> schemes)
        {
            var text = new StringBuilder().AppendLine(SchemeHeader);
            foreach (var scheme in schemes)
            {
                ValidateName(scheme.Name);
                text.Append(scheme.Name).Append('\t').Append(scheme.Native.Count).Append('\t').AppendLine(scheme.Live.Count.ToString());
                foreach (var t in scheme.Native)
                {
                    if ((t.Name+t.Kind).IndexOfAny(new[]{'\t','\n','\r'})>=0)
                        throw new InvalidDataException("工具名称包含换行，请在 SAI2 中修改后重试。");
                    text.Append(t.Id).Append('\t').Append(t.Key).Append('\t').Append(t.Kind).Append('\t').AppendLine(t.Name);
                }
                SaiKeyBinding.AppendRows(text,scheme.Live);
            }
            GuideData.WriteTextAtomically(file,text.ToString());
        }
    }
}
