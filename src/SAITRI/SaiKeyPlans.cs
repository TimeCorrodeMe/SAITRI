using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AtriKeys
{
    internal static partial class SaiKeySync
    {
        private static SaiKeyPlan queued, undo;
        internal static SaiKeyPlan Waiting { get { return queued; } }
        internal static SaiKeyPlan Previous { get { return undo; } }
        internal static string SchemePath { get { return Path.ChangeExtension(file,"schemes.tsv"); } }

        private static string Unavailable()
        {
            if (Error != null) return Error;
            if (Writing || ProfileSync.Busy) return "正在同步配置，请稍候。";
            if (Program.IsPreview) return "动效预览窗口不修改键位，请正常启动 SATRI。";
            if (!DrawingApps.IsSai || !ProfileSync.Linked || ProfileSync.Current == null ||
                folder != ProfileSync.Current.SettingsPath || ProfileSync.SyncError != null)
                return "请先确认关联的 SAI2 配置可用。";
            return null;
        }

        internal static List<SaiKeyScheme> LoadSchemes()
        {
            return file == null ? new List<SaiKeyScheme>() : SaiKeyStorage.Schemes(SchemePath);
        }

        internal static SaiKeyScheme SaveScheme(string name,bool overwrite)
        {
            string problem = Unavailable();
            if (problem != null) throw new InvalidOperationException(problem);
            name = (name ?? "").Trim();
            SaiKeyStorage.ValidateName(name);
            var all = LoadSchemes();
            int index = all.FindIndex(s => String.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase));
            if (index >= 0 && !overwrite) throw new InvalidOperationException("已有同名方案，请换个名称或选择更新。");
            if (index < 0 && overwrite) throw new InvalidOperationException("未找到该方案，请重新选择。");
            var scheme = SaiKeyScheme.Capture(name,ProfileSync.Current,Entries);
            var check = scheme.Prepare(ProfileSync.Current);
            problem = check.Problem(ProfileSync.Current,false);
            if (problem != null) throw new InvalidOperationException(problem);
            if (index < 0) all.Add(scheme); else all[index] = scheme;
            SaiKeyStorage.SaveSchemes(SchemePath,all);
            return scheme;
        }

        internal static void DeleteScheme(string name)
        {
            string problem = Unavailable();
            if (problem != null) throw new InvalidOperationException(problem);
            var all = LoadSchemes();
            if (all.RemoveAll(s=>s.Name==name)==0) throw new InvalidOperationException("该方案已移除。");
            SaiKeyStorage.SaveSchemes(SchemePath,all);
        }

        internal static SaiKeyPlan OfferSwap(SaiKeyTarget one,SaiKeyTarget other)
        {
            if (Unavailable() != null) return null;
            var plan = SaiKeyPlan.Swap(ProfileSync.Current,one,other,Entries);
            if (plan == null) return null;
            plan.Moves.AddRange(Entries.Where(m => m.Pending));
            return CheckPlan(plan) == null ? plan : null;
        }

        // Keep the host's original key until the whole group is written.
        // Editing another brush while drawing need not cancel a pending swap.
        private static SaiKeyPlan WithEdit(SaiKeyBinding item)
        {
            var plan = new SaiKeyPlan { Name=queued.Name, Moves=queued.Moves.ToList(),
                Live=queued.Live.Where(e=>!item.SameSlot(e)).ToList() };
            if (item.Pending)
            {
                item.RememberPeers(ProfileSync.Current,entries.FirstOrDefault(e=>e.Mode==KeyMode.Applied && item.SameSlot(e)));
                plan.Moves.RemoveAll(m=>item.SameSlot(m));
                plan.Moves.Add(item);
            }
            else
            {
                var move = plan.Moves.FirstOrDefault(m=>m.Id==item.Id);
                if (move!=null) item.Before=move.After;
                plan.Live.Add(item);
            }
            return plan;
        }

        internal static string CheckPlan(SaiKeyPlan plan)
        {
            var keys=OrbitBook.For(false);
            return CheckForLayout(plan,keys.Open,keys.Previous,keys.Side);
        }

        internal static string CheckForLayout(SaiKeyPlan plan,int open,int previous,int side)
        {
            string issue = Unavailable();
            if (issue != null) return issue;
            if (plan == null) return "未找到可应用的键位。";
            issue = plan.Problem(ProfileSync.Current,false);
            if (issue != null) return issue;
            var manual = GuideData.Search("").Where(e => e.Sources == null && e.Mapping == null).ToLookup(e => e.Chord);
            foreach (var change in plan.Moves.Concat(plan.Live))
            {
                if (change.After == 0) continue;
                string reserved=OrbitBook.KeyConflict(change.After,open,previous,side);
                if(reserved!=null)return reserved;
                var owner = manual[change.After].FirstOrDefault(e => e.Title != change.Name);
                if (owner != null) return "手册中「" + owner.Title + "」已使用 " + SaiKeyBinding.Label(change.After) + "。";
            }
            return null;
        }

        internal static void ApplyPlan(SaiKeyPlan plan)
        {
            string error = CheckPlan(plan);
            if (error != null) throw new InvalidOperationException(error);
            if (plan.Moves.Count == 0)
            {
                // A mappings-only change (including a return to the on-disk
                // scheme) does not need to wait for the drawing application.
                var next = plan.Completed(entries);
                var restore = plan.LiveChanges(entries) == 0 ? undo : plan.Reverse(entries);
                SaiKeyStorage.Save(file,next,null,restore);
                entries = next;
                undo = restore;
                queued = null;
            }
            else
            {
                SaiKeyStorage.Save(file,entries,plan,undo);
                queued = plan;
            }
            PlansChanged();
            TryApply();
        }

        internal static void CancelPlan()
        {
            if (queued == null) return;
            string issue = Unavailable();
            if (issue != null) throw new InvalidOperationException(issue);
            SaiKeyStorage.Save(file,entries,null,undo);
            queued = null;
            PlansChanged();
        }

        private static void PlansChanged()
        {
            failures.Clear();
            GuideData.RefreshKeyBindings();
            Schedule();
            Notify();
        }

        private static void FinishPlan(SaiKeyPlan batch,SaiProfile result,string failure)
        {
            if (result != null)
            {
                var restore = batch.Reverse(entries);
                entries = batch.Completed(entries);
                queued = null;
                undo = restore;
                failures.Clear();
                try { SaiKeyStorage.Save(file,entries,null,undo); }
                catch (Exception e) { Error = "键位已写入，未能保存回执。" + e.GetBaseException().Message; }
                ProfileSync.AcceptKeyUpdate(result);
            }
            else if (!Running())
            {
                foreach (var m in batch.Moves) failures[m.Id] = failure;
                ProfileSync.Poll(true);
                GuideData.RefreshKeyBindings();
            }
        }
    }
}
