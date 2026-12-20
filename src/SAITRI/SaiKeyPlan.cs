using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AtriKeys
{
    // A native move and a runtime alias for the same tool may coexist.
    // Moves are always relative to the linked files, never to another draft.
    internal sealed class SaiKeyPlan
    {
        internal string Name;
        internal List<SaiKeyBinding> Moves = new List<SaiKeyBinding>();
        internal List<SaiKeyBinding> Live = new List<SaiKeyBinding>();

        internal static string Peers(IEnumerable<SaiKeyTarget> all,int key,int except)
        {
            return key == 0 ? "" : String.Join(",",all.Where(t => t.Id != except && t.Key == key)
                .Select(t => t.Id).OrderBy(id => id));
        }

        internal static bool SameAlias(SaiKeyBinding a,SaiKeyBinding b)
        {
            return a.SameSlot(b) && a.After == b.After && a.Name == b.Name && a.Kind == b.Kind && a.Before == b.Before;
        }

        internal int LiveChanges(IEnumerable<SaiKeyBinding> from)
        {
            var old = from.Where(e => e.Mode == KeyMode.Live).ToList();
            return Live.Count(e => !old.Any(o => SameAlias(e,o))) + old.Count(o => !Live.Any(o.SameSlot));
        }

        internal SaiKeyPlan Reverse(IEnumerable<SaiKeyBinding> prior)
        {
            var undo = new SaiKeyPlan { Name = Name, Live = prior.Where(e => e.Mode == KeyMode.Live).ToList() };
            foreach (var m in Moves) undo.Moves.Add(new SaiKeyBinding { Id=m.Id,Name=m.Name,Kind=m.Kind,
                Mode=KeyMode.Pending,Before=m.After,After=m.Before,OriginalPeers=m.RestorePeers,RestorePeers=m.OriginalPeers });
            return undo;
        }

        internal static SaiKeyPlan Swap(SaiProfile profile, SaiKeyTarget first,SaiKeyTarget second,
            IEnumerable<SaiKeyBinding> current)
        {
            if (first == null || second == null || first.Id == 0 || second.Id == 0 || first.Id == second.Id ||
                first.Key <= 0 || second.Key <= 0 || first.Key == second.Key ||
                first.Key > 255 || second.Key > 255 || SaiKeyBinding.Reserved(first.Key) || SaiKeyBinding.Reserved(second.Key))
                return null;
            var all = SaiKeyTarget.List(profile).ToList();
            if (all.Count(t => t.Key == first.Key) != 1 || all.Count(t => t.Key == second.Key) != 1 ||
                current.Any(m => m.Mode != KeyMode.Applied && (m.Id == first.Id || m.Id == second.Id))) return null;
            var plan = new SaiKeyPlan { Name = "交换键位", Live = current.Where(m => m.Mode == KeyMode.Live).ToList() };
            plan.Moves.Add(SaiKeyBinding.Create(first,second.Key));
            plan.Moves.Add(SaiKeyBinding.Create(second,first.Key));
            return plan;
        }

        internal bool MatchesResult(SaiProfile profile)
        {
            var all = SaiKeyTarget.List(profile).ToDictionary(t=>t.Id);
            return Moves.All(m=>all.ContainsKey(m.Id) && all[m.Id].Matches(m) && all[m.Id].Key == m.After);
        }

        // Check the final layout as a whole. A cycle such as Q -> D -> P -> Q is
        // valid. A different owner outside that cycle must keep its original key.
        internal string Problem(SaiProfile profile,bool alreadyApplied)
        {
            if (profile == null) return "请先关联 SAI2 配置。";
            var all = SaiKeyTarget.List(profile).ToDictionary(t => t.Id);
            var moved = new HashSet<int>();
            foreach (var m in Moves)
            {
                SaiKeyTarget t;
                if (!m.Pending || m.Id == 0 || !moved.Add(m.Id) || !all.TryGetValue(m.Id,out t) || !t.Matches(m))
                    return "「" + m.Name + "」已移除或改名，请核对配置。";
                if (t.Key != (alreadyApplied ? m.After : m.Before))
                    return "「" + m.Name + "」的原键已更改，请刷新配置。";
                if (m.Before == m.After || m.Before < 0 || m.Before > 255 ||
                    (m.Before != 0 && !SaiKeyBinding.Valid(m.Before)) || m.After < 0 || m.After > 255 ||
                    (m.After != 0 && SaiKeyBinding.Reserved(m.After)))
                    return "「" + m.Name + "」的键位无法交换或写入。";
            }
            foreach (var m in Moves) all[m.Id].Key = m.After;
            foreach (var m in Moves)
            {
                string peers = Peers(all.Values,m.After,m.Id);
                if (peers.Length != 0 && peers != m.RestorePeers)
                    return SaiKeyBinding.Label(m.After) + " 还用于「" +
                        all.Values.First(t => t.Id != m.Id && t.Key == m.After).Name + "」。";
            }
            var native = new HashSet<int>(all.Values.Where(t=>t.Key>0).Select(t=>t.Key));
            var commands = new HashSet<int>(Live.Where(m => m.Id == 0).Select(m => m.Before));
            var assigned = new HashSet<int>();
            var seen = new HashSet<int>();
            foreach (var alias in Live)
            {
                SaiKeyTarget t;
                if (alias.Mode != KeyMode.Live || String.IsNullOrWhiteSpace(alias.Name) ||
                    (alias.Id != 0 && (!all.TryGetValue(alias.Id,out t) || !t.Matches(alias) || t.Key != alias.Before ||
                        alias.After <= 255 || !seen.Add(alias.Id))) ||
                    (alias.Id == 0 && (SaiKeyBinding.Reserved(alias.Before) || native.Contains(alias.Before))))
                    return "「" + alias.Name + "」的原键或工具已变化。";
                if (SaiKeyBinding.Reserved(alias.After) || native.Contains(alias.After) ||
                    commands.Contains(alias.After) || !assigned.Add(alias.After))
                    return "「" + alias.Name + "」的映射与其他键位冲突。";
            }
            return null;
        }

        internal List<SaiKeyBinding> Completed(IEnumerable<SaiKeyBinding> before)
        {
            var moved = new HashSet<int>(Moves.Select(m => m.Id));
            var result = before.Where(m => m.Mode == KeyMode.Applied && !moved.Contains(m.Id)).ToList();
            foreach (var m in Moves) result.Add(new SaiKeyBinding { Id=m.Id,Name=m.Name,Kind=m.Kind,
                Before=m.Before,After=m.After,Mode=KeyMode.Applied,OriginalPeers=m.OriginalPeers });
            result.AddRange(Live);
            return result;
        }
    }

    internal sealed class SaiKeyScheme
    {
        internal string Name;
        internal readonly List<SaiKeyTarget> Native = new List<SaiKeyTarget>();
        internal List<SaiKeyBinding> Live = new List<SaiKeyBinding>();
        internal int Assigned { get { return Native.Count(t => t.Key > 0) + Live.Count; } }

        internal static SaiKeyScheme Capture(string name,SaiProfile profile,IEnumerable<SaiKeyBinding> current)
        {
            var scheme = new SaiKeyScheme { Name=name };
            var rows = current.ToList();
            var pending = rows.Where(m => m.Pending).ToDictionary(m=>m.Id);
            foreach (var t in SaiKeyTarget.List(profile))
            {
                SaiKeyBinding edit;
                if (pending.TryGetValue(t.Id,out edit))
                {
                    if (!t.Matches(edit) || edit.Before != t.Key) throw new InvalidDataException("请先处理已变化的工具。");
                    t.Key = edit.After;
                    pending.Remove(t.Id);
                }
                if (t.Key == 0 || (t.Key > 0 && t.Key <= 255 && SaiKeyBinding.Valid(t.Key)))
                    scheme.Native.Add(t);
            }
            if (pending.Count > 0) throw new InvalidDataException("请先处理已移除的工具。");
            scheme.Live.AddRange(rows.Where(m => m.Mode == KeyMode.Live));
            return scheme;
        }

        internal SaiKeyPlan Prepare(SaiProfile profile)
        {
            var plan = new SaiKeyPlan { Name=Name, Live=Live.ToList() };
            var current = SaiKeyTarget.List(profile).ToDictionary(t=>t.Id);
            foreach (var saved in Native)
            {
                SaiKeyTarget t;
                if (!current.TryGetValue(saved.Id,out t) || saved.Kind != t.Kind || saved.Name != t.Name)
                {
                    if (saved.Key == 0) continue;
                    throw new InvalidOperationException("「" + saved.Name + "」已移除或改名，请核对后更新方案。");
                }
                if (t.Key == saved.Key) continue;
                var move = SaiKeyBinding.Create(t,saved.Key);
                move.OriginalPeers = SaiKeyPlan.Peers(current.Values,t.Key,t.Id);
                move.RestorePeers = SaiKeyPlan.Peers(Native,saved.Key,t.Id);
                plan.Moves.Add(move);
            }
            return plan;
        }
    }
}
