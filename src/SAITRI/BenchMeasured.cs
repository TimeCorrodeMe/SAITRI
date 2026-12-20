using System;
using System.Collections.Generic;
using System.Globalization;

namespace AtriKeys
{
    internal static class BenchMeasured
    {
        // Keep both scenes for a four-brush comparison. The PNGs, starting
        // papers and visit maps for other brushes stay compressed on disk.
        private sealed class Entry
        {
            internal string Key;
            internal Lazy<InkPlan> Plan;
        }
        private static readonly List<Entry> recent=new List<Entry>();

        internal static InkPlan Find(string scene,int studyIndex)
        {
            string kind=scene=="衣褶"?"fold":scene=="肤色"?"skin":null;
            if(kind==null||studyIndex<0||studyIndex>=MeasuredBrush.Recipes.Length)return null;
            string key="sai-bench-"+kind+"-"+studyIndex.ToString("00",CultureInfo.InvariantCulture);
            Entry entry;
            lock(recent)
            {
                entry=recent.Find(item=>item.Key==key);
                if(entry==null)entry=new Entry{Key=key,Plan=new Lazy<InkPlan>(()=>Read(key))};
                else recent.Remove(entry);
                recent.Add(entry);
                if(recent.Count>8)recent.RemoveAt(0);
            }
            // Loading outside the lock lets all four cards decode in parallel.
            return entry.Plan.Value;
        }

        private static InkPlan Read(string key)
        {
            var assembly=typeof(BenchMeasured).Assembly;
            string id="AtriKeys.brushes."+key;
            if(assembly.GetManifestResourceInfo(id+".png")==null||
                assembly.GetManifestResourceInfo(id+".paper.png")==null||
                assembly.GetManifestResourceInfo(id+".ink")==null)return null;
            return InkPlan.Recorded(BrushStudy.ReadImage(key+".png"),
                BrushStudy.ReadImage(key+".paper.png"),id+".ink");
        }
    }
}
