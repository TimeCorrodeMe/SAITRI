using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace AtriKeys
{
    // All public state belongs to the UI dispatcher. Only a snapshot of a
    // confirmed change and its original profile path cross into the writer.
    internal static partial class SaiKeySync
    {
        private static readonly string BackupRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"快捷键备份");
        private static List<SaiKeyBinding> entries = new List<SaiKeyBinding>();
        private static string folder, file;
        private static DispatcherTimer timer;
        private static readonly Dictionary<int,string> failures = new Dictionary<int,string>();
        internal static Func<bool> LibraryBusy;
        internal static Func<bool> Running = () => ChengmoImport.IsSaiRunning;
        internal static bool Writing { get; private set; }
        internal static string Error { get; private set; }
        internal static event Action Changed;

        internal static IEnumerable<SaiKeyBinding> Entries
        {
            get { return queued == null ? entries : entries.Where(e => e.Mode == KeyMode.Applied).Concat(queued.Moves).Concat(queued.Live); }
        }
        internal static int PendingCount { get { return queued == null ? entries.Count(e => e.Pending) : queued.Moves.Count; } }
        internal static string Failure(int id)
        {
            string error;
            return failures.TryGetValue(id,out error) ? error : null;
        }

        internal static void Attach(SaiProfile profile)
        {
            string path = profile == null ? null : profile.SettingsPath;
            if (!String.Equals(folder,path,StringComparison.OrdinalIgnoreCase))
            {
                Stop();
                folder = path;
                file = path == null ? null : Path.ChangeExtension(GuideData.OverrideFile(path),"keys.tsv");
                ReadBindings();
            }
            Schedule();
        }

        private static void ReadBindings()
        {
            Error = null;
            failures.Clear();
            entries = new List<SaiKeyBinding>();
            queued = undo = null;
            if (file == null) return;
            try { entries = SaiKeyStorage.Load(file,out queued,out undo); }
            catch (Exception e) { Error = "读取键位记录失败，已暂停同步。" + e.GetBaseException().Message; }
        }

        private static void Notify()
        {
            if (Changed != null) Changed();
        }

        internal static void Stop()
        {
            if (timer != null) timer.Stop();
            timer = null;
        }

        private static void Schedule()
        {
            Stop();
            if (Writing || Program.IsPreview || Error != null || !Entries.Any(e => e.Pending && Failure(e.Id) == null))
                return;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += delegate { TryApply(); };
            timer.Start();
        }

        internal static SaiKeyBinding Find(SaiKeyTarget target)
        {
            return Entries.FirstOrDefault(e => e.Mode != KeyMode.Applied && target.Id == e.Id &&
                (target.Id != 0 || e.Before == target.Key)) ??
                entries.FirstOrDefault(e => e.Mode == KeyMode.Applied && target.Matches(e) && target.Key == e.After);
        }

        internal static IEnumerable<SaiKeyBinding> Active(SaiProfile profile)
        {
            if (profile == null || folder != profile.SettingsPath || Error != null) yield break;
            if (queued != null && queued.Moves.All(m => Failure(m.Id) == null) && queued.Problem(profile,false) == null)
            {
                foreach (var item in queued.Live) yield return item;
                foreach (var item in queued.Moves) if (item.Active) yield return item;
                yield break;
            }
            foreach (var item in entries)
                if (item.Active && (queued == null || !item.Pending) && Failure(item.Id) == null && item.Problem(profile,entries) == null)
                    yield return item;
        }

        internal static string Check(SaiKeyBinding item)
        {
            string unavailable = Unavailable();
            if (unavailable != null) return unavailable;
            var orbit=OrbitBook.For(false).Conflict(item.After);
            if(orbit!=null)return orbit;
            if (queued != null) return CheckPlan(WithEdit(item));
            item.RememberPeers(ProfileSync.Current,entries.FirstOrDefault(e => e.Mode == KeyMode.Applied && item.SameSlot(e)));
            var others = entries.Where(e => !item.SameSlot(e));
            string conflict = item.Problem(ProfileSync.Current,others);
            if (conflict != null) return conflict;
            if (item.After != 0)
            {
                var existing = GuideData.Search("").FirstOrDefault(e => e.Sources == null &&
                    e.Chord == item.After && e.Title != item.Name && !entries.Any(m => item.SameSlot(m) && m.After == e.Chord));
                if (existing != null) return "手册中「" + existing.Title + "」已用此键，请先核对。";
            }
            return null;
        }

        private static void Replace(SaiKeyBinding item, bool remove)
        {
            var next = entries.Where(e => !item.SameSlot(e) || (e.Mode == KeyMode.Applied &&
                e.After == item.Before && e.Name == item.Name && e.Kind == item.Kind)).ToList();
            if (!remove) next.Add(item);
            SaiKeyStorage.Save(file,next,null,null);
            undo = null;
            entries = next;
            failures.Remove(item.Id);
            GuideData.RefreshKeyBindings();
            Schedule();
            Notify();
        }

        internal static void Set(SaiKeyBinding item)
        {
            if (queued != null) { ApplyPlan(WithEdit(item)); return; }
            string error = Check(item);
            if (error != null) throw new InvalidOperationException(error);
            Replace(item,false);
            TryApply();
        }

        internal static void Cancel(SaiKeyBinding item)
        {
            if (queued != null && queued.Moves.Contains(item)) { CancelPlan(); return; }
            if (!DrawingApps.IsSai || !ProfileSync.Linked || Writing || ProfileSync.Busy || !entries.Contains(item))
                throw new InvalidOperationException("请等待配置刷新，再重新选择此项。");
            Replace(item,true);
        }

        internal static void Retry()
        {
            if (Writing) return;
            failures.Clear();
            if (Error != null) ReadBindings();
            GuideData.RefreshKeyBindings();
            Schedule();
            TryApply();
            Notify();
        }

        internal static void TryApply()
        {
            if (Writing || Error != null || Program.IsPreview || !DrawingApps.IsSai ||
                !ProfileSync.Linked || ProfileSync.Current == null || ProfileSync.Current.SettingsPath != folder || ProfileSync.SyncError != null ||
                ProfileSync.Editing || ProfileSync.Busy || AutoPack.Busy || (LibraryBusy != null && LibraryBusy())) return;
            var change = Entries.FirstOrDefault(e => e.Pending && Failure(e.Id) == null);
            if (change == null || Running()) return;
            Stop();
            Writing = true;
            Notify();
            string path = folder;
            var batch = queued;
            var ui = Dispatcher.CurrentDispatcher;
            // The durable pending record survives a tray exit, including the
            // narrow window between replacing the file and saving the result.
            new Thread(delegate() {
                SaiProfile result = null;
                string failure = null;
                try { result = batch == null ? change.Apply(path,BackupRoot,Running) : SaiKeyBatchWriter.Apply(batch,path,BackupRoot,Running); }
                catch (Exception ex) { failure = ex.GetBaseException().Message; }
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    Writing = false;
                    if (batch != null)
                    {
                        if (path == folder && queued == batch) FinishPlan(batch,result,failure);
                        Schedule();
                        Notify();
                        return;
                    }
                    if (path != folder || !entries.Contains(change)) { Schedule(); return; }
                    if (result != null)
                    {
                        entries.RemoveAll(e => e != change && change.SameSlot(e));
                        change.Mode = KeyMode.Applied;
                        try { SaiKeyStorage.Save(file,entries,null,undo); }
                        catch (Exception e) { Error = "已写入 SAI2，未能保存回执。" + e.GetBaseException().Message; }
                        ProfileSync.AcceptKeyUpdate(result);
                    }
                    else if (!Running())
                    {
                        failures[change.Id] = failure;
                        ProfileSync.Poll(true);
                        GuideData.RefreshKeyBindings();
                    }
                    Schedule();
                    Notify();
                    if (result != null) TryApply();
                }));
            }) { Name = "SATRI SAI2 shortcuts" }.Start();
        }
    }
}
