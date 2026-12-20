using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace AtriKeys
{
    // Opt-in for the installed character brushes in one SAI2 library.
    // Bump only when a recipe or its bundled material changes.
    internal static class AutoPack
    {
        internal const int Revision=1;
        private static readonly string FilePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"角色插画同步.ini");
        private static readonly BrushPack Pack=BrushPack.Default;
        private static DispatcherTimer timer;
        private static string folder,status;
        internal static bool Busy { get; private set; }
        internal static event Action Changed;

        // Keep a readable list of the controls at enrollment. Slot, key, current
        // diameter and open panels can change without detaching a brush.
        private static string Controls(SaiTool tool)
        {
            return String.Join("\t",tool.Parameters.Where(p=>!MeasuredBrush.IsMetadata(p.Key)&&p.Key!="cursize")
                .OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+"="+p.Value)
                .Concat(new[]{"name="+tool.Name,"tip="+tool.Tip,"texture="+tool.Texture}));
        }

        private static void Save(string path,string file,IEnumerable<KeyValuePair<int,SaiTool>> tools)
        {
            var text=new StringBuilder().AppendLine(path).AppendLine(Revision.ToString());
            foreach(var item in tools)
                text.Append(item.Key).Append('\t').Append(item.Value.TargetId).Append('\t')
                    .Append(MeasuredBrush.Recipes[item.Key].Diameter).Append('\t').AppendLine(Controls(item.Value));
            GuideData.WriteTextAtomically(file,text.ToString());
        }

        internal static int Enroll(SaiProfile profile,string file)
        {
            var tools=profile.Brushes.GroupBy(t=>t.TargetId).Select(g=>g.First()).ToArray();
            var matches=new Dictionary<int,SaiTool>();
            foreach(int index in Pack.Order)
            {
                var found=ChengmoImport.Find(profile,tools,BrushStudy.All[index]);
                if(found.Length==1)matches.Add(index,found[0]);
            }
            if(matches.Count>0)Save(profile.SettingsPath,file,matches);
            return matches.Count;
        }

        internal static void Disable(string file) { File.Delete(file); }

        private static string Native(SaiTool tool,int oldSize,int index,ChengmoImport plan,Dictionary<string,byte[]> additions)
        {
            var recipe=MeasuredBrush.Recipes[index];
            string tip=plan.AddMaterial(@"brushfom\bristle",recipe.Tip,additions);
            string texture=plan.AddMaterial("brushtex",recipe.Texture,additions);
            string data=recipe.NativeTool(tool.Name,tip,texture);
            return Regex.Replace(data,@"(?m)^(vkc|tabflt|addt|cursize|curszscl|previewbg|showf_\w+)=([UI]:).*?$",m=>{
                string key=m.Groups[1].Value,value;
                if(key=="cursize"&&tool.Size==oldSize/10.0)return m.Value;
                return tool.Parameters.TryGetValue(key,out value)?key+"="+m.Groups[2].Value+value:m.Value;
            });
        }

        internal static string Update(string file,string backupRoot,bool saiRunning)
        {
            if(!File.Exists(file))return "";
            var lines=File.ReadAllLines(file);
            if(Int32.Parse(lines[1])>=Revision)return "已是当前版本";
            if(saiRunning)return "退出 SAI2 后自动更新";
            var profile=SaiProfile.Load(lines[0]);
            var plan=ChengmoImport.PreparePack(profile,Pack);
            var additions=new Dictionary<string,byte[]>();
            var edits=new Dictionary<string,byte[]>();
            var upgrades=new Dictionary<int,int>();
            var tracked=new Dictionary<int,int>();
            foreach(string line in lines.Skip(2))
            {
                var fields=line.Split(new[]{'\t'},4);
                int index=Int32.Parse(fields[0]),id=Int32.Parse(fields[1]),oldSize=Int32.Parse(fields[2]);
                var tool=profile.Brushes.FirstOrDefault(t=>t.TargetId==id);
                if(tool==null||!Pack.Order.Contains(index)||Controls(tool)!=fields[3])continue;
                tracked.Add(index,id);
                var recipe=MeasuredBrush.Recipes[index];
                if(recipe.Matches(profile,tool,true)&&(oldSize==recipe.Diameter||tool.Size!=oldSize/10.0))continue;
                edits.Add(Path.Combine(profile.ToolsPath,id+".saitdat"),Encoding.UTF8.GetBytes(Native(tool,oldSize,index,plan,additions)));
                upgrades.Add(id,index);
            }
            if(edits.Count>0)
            {
                plan.Commit(backupRoot,additions,edits,upgrades);
                profile=SaiProfile.Load(lines[0]);
            }
            Save(lines[0],file,tracked.ToDictionary(p=>p.Key,p=>profile.Brushes.First(t=>t.TargetId==p.Value)));
            int skipped=lines.Length-2-tracked.Count;
            return "已更新 "+edits.Count+" 支"+(skipped>0?"，跳过 "+skipped+" 支已改动或移除的笔":"");
        }

        internal static bool Enabled(SaiProfile profile)
        {
            return profile!=null&&String.Equals(profile.SettingsPath,folder,StringComparison.OrdinalIgnoreCase);
        }

        internal static string Status { get { return status; } }
        internal static bool Set(SaiProfile source,bool enabled)
        {
            if(Busy)return false;
            try
            {
                if(enabled)
                {
                    int count=Enroll(SaiProfile.Load(source.SettingsPath),FilePath);
                    if(count==0){status="没有可唯一匹配的画笔，请检查是否有重复副本。";return false;}
                    folder=source.SettingsPath;
                    status=Summary(count);
                }
                else
                {
                    Disable(FilePath);
                    folder=status=null;
                }
                Stop();
                return true;
            }
            catch(Exception e){status="设置未保存 · "+e.GetBaseException().Message;return false;}
        }

        private static string Summary(int count)
        {
            return count==0?"原有画笔已移除或改动，可关闭后重新开启。":
                count+" 支 · 有新版时，退出 SAI2 后自动更新";
        }

        // Current releases do no polling. Only a pending upgrade waits for
        // SAI2 to finish saving its in-memory presets.
        internal static void Start()
        {
            if(!File.Exists(FilePath))return;
            try
            {
                var lines=File.ReadAllLines(FilePath);
                folder=lines[0];
                status=Summary(lines.Length-2);
                if(Int32.Parse(lines[1])>=Revision)return;
                status="退出 SAI2 后自动更新";
                timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(4)};
                timer.Tick+=delegate { Check(); };
                timer.Start();
                Check();
            }
            catch(Exception e){status="未能读取设置 · "+e.GetBaseException().Message;}
        }

        internal static void Stop()
        {
            if(timer!=null)timer.Stop();
            timer=null;
        }

        private static void Check()
        {
            if(ChengmoImport.IsSaiRunning||SaiKeySync.Writing)return;
            Stop();
            Busy=true;
            status="正在备份并更新画笔…";
            if(Changed!=null)Changed();
            var ui=Dispatcher.CurrentDispatcher;
            // Finish the file transaction even if the tray exits mid-update.
            new Thread(delegate(){
                string result;
                try { result=Update(FilePath,BrushArchive.Root,false); }
                catch(Exception e){result="更新暂停 · "+e.GetBaseException().Message;}
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(delegate {
                    Busy=false;
                    status=result;
                    if(ProfileSync.Linked)ProfileSync.Poll(true);
                    if(Changed!=null)Changed();
                }));
            }).Start();
        }
    }

}
