using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    // Explicit imports append tools. Opted-in recipe upgrades only edit
    // registered tools, sharing the same material and rollback logic.
    internal sealed class ChengmoImport
    {
        private static readonly Encoding Utf8=new UTF8Encoding(false);
        private readonly SaiProfile profile;
        private readonly BrushPack pack;
        private readonly Dictionary<int,string> shortcuts=new Dictionary<int,string>();
        internal string Shortcut(int index)
        {
            string value;
            return shortcuts.TryGetValue(index,out value)?value:"";
        }
        private readonly List<BrushStudy> missing=new List<BrushStudy>();
        internal bool NeedsImport(BrushStudy study) { return missing.Contains(study); }
        internal int Total { get { return pack.Order.Length; } }
        internal int Present { get { return Total-Missing; } }
        internal int Missing { get { return missing.Count; } }
        internal int Resized { get; private set; }
        internal int Conflicts { get; private set; }
        internal string[] AddNames { get { return missing.Select(b=>b.Name).ToArray(); } }
        internal string BackupPath { get; private set; }

        internal ChengmoImport SelectMissing(int[] indices)
        {
            var selected=new ChengmoImport(profile,pack);
            selected.missing.AddRange(missing.Where(s=>indices.Contains(s.Index)));
            selected.Conflicts=selected.missing.Count(s=>profile.Tools.Any(t=>t.Name==s.Name));
            return selected;
        }

        private ChengmoImport(SaiProfile source,BrushPack selected)
        {
            profile=source;
            pack=selected;
        }

        internal static ChengmoImport Prepare(SaiProfile profile)
        {
            return PreparePack(profile,BrushPack.Classic);
        }

        internal static ChengmoImport PreparePack(SaiProfile profile,BrushPack pack)
        {
            var plan=new ChengmoImport(profile,pack);
            var brushes=profile.Brushes.GroupBy(t=>t.TargetId).Select(g=>g.First()).ToArray();
            foreach(int i in pack.Order)
            {
                var study=BrushStudy.All[i];
                var matches=Find(profile,brushes,study);
                if(matches.Length>0)
                {
                    if(matches[0].Size!=MeasuredBrush.Recipes[i].Diameter/10.0)plan.Resized++;
                    if(matches.Length==1)plan.shortcuts.Add(i,matches[0].Keys);
                    continue;
                }
                if(profile.Tools.Any(t=>t.Name==study.Name))plan.Conflicts++;
                plan.missing.Add(study);
            }
            return plan;
        }

        // Stable study IDs also identify the old labels of resized installs.
        private static readonly Dictionary<int,string> LegacyBrushNames=new Dictionary<int,string>{
            {13,"雾铅起形"},{14,"游丝长线"},{15,"翎尖眼线"},{16,"合色铺底"},{17,"弦月切面"},{18,"薄绢罩色"},
            {19,"润色水彩"},{20,"空气柔光"},{21,"轻揉边界"},{22,"双梢发丝"},{23,"折光发带"},{24,"虹膜碎晶"}
        };

        // A resized copy is usable for switching. It cannot supply a measured
        // preview at a different size. Prefer an exact match in all cases.
        internal static SaiTool[] Find(SaiProfile source,IEnumerable<SaiTool> tools,BrushStudy study)
        {
            var exact=tools.Where(t=>MeasuredBrush.Matches(source,t,study.Index)).Take(2).ToArray();
            if(exact.Length>0)return exact;
            var owner=BrushPack.ForStudy(study.Index);
            string oldName;
            if(!LegacyBrushNames.TryGetValue(study.Index,out oldName))oldName=study.Name;
            string prefix=study.Name+"（"+owner.Name;
            string oldPrefix=oldName+"（"+owner.LegacyName;
            return tools.Where(t=>(t.Name==study.Name||t.Name==oldName||t.Name.StartsWith(prefix,StringComparison.Ordinal)
                ||t.Name.StartsWith(oldPrefix,StringComparison.Ordinal))
                && MeasuredBrush.Recipes[study.Index].Matches(source,t,true)).Take(2).ToArray();
        }

        internal string TargetGroupName(bool special)
        {
            string title=pack.GroupName(special);
            if(profile.Groups.Any(g=>g.Name==title))return title;
            string legacy=pack.GroupName(special,true);
            return profile.Groups.Any(g=>g.Name==legacy)?legacy:title;
        }

        internal static bool IsSaiRunning
        {
            get
            {
                var processes=Process.GetProcessesByName("sai2");
                foreach(var process in processes)process.Dispose();
                return processes.Length>0;
            }
        }

        internal void Apply()
        {
            if(IsSaiRunning)throw new IOException("请保存画布并正常退出 SAI2，再导入"+pack.Name+"。");
            Install(BrushArchive.Root);
        }

        private static int NextId(string dir,string pattern)
        {
            // Unlisted tools, links and inactive groups still own their IDs.
            return Directory.EnumerateFiles(dir).Select(f=>Regex.Match(Path.GetFileName(f),pattern,RegexOptions.IgnoreCase))
                .Where(m=>m.Success).Select(m=>Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)).DefaultIfEmpty().Max()+1;
        }

        private static byte[] AppendSlots(string file,IList<int> ids)
        {
            // Keep the original BOM, line endings, slot gaps, current group and selection.
            string text=Utf8.GetString(File.ReadAllBytes(file));
            string newline=text.Contains("\r\n")?"\r\n":"\n";
            int end=text.LastIndexOf(newline+"."+newline+"--EOF--",StringComparison.Ordinal);
            if(end<0)throw new InvalidDataException("无法追加工具分组，请确认已选择 SAI2 普通图层的画笔库。");
            int slot=Regex.Matches(text,@"(?m)^(\d+)=").Cast<Match>()
                .Select(m=>Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)).DefaultIfEmpty(-1).Max()+1;
            var lines=new StringBuilder();
            foreach(int id in ids)lines.Append(newline).Append(slot++).Append('=').Append(id);
            return Utf8.GetBytes(text.Insert(end,lines.ToString()));
        }

        private static byte[] NewGroup(string name,IList<int> ids)
        {
            int first=unchecked((int)0x90000000)+ids[0];
            var group=new StringBuilder("vsbpos=I:0\nname=U:"+name+"\nvkc=I:0\ncsrbid0=I:"+first+
                "\ncsrbid1=I:0\ncsrbid2=I:0\nprvbid0=I:"+first+"\nprvbid1=I:0\nprvbid2=I:0\n.\n");
            for(int i=0;i<ids.Count;i++)group.Append(i).Append('=').Append(ids[i]).Append('\n');
            return Utf8.GetBytes(group.Append(".\n--EOF--\n").ToString());
        }

        private static readonly Dictionary<string,string> MaterialNames=new Dictionary<string,string>{
            {"flat.bmp","基础练习-弧角扁锋"},{"hair.bmp","基础练习-主次丝"},{"dry.bmp","基础练习-断锋"},{"glint.bmp","基础练习-碎光扁锋"},
            {"paper.bmp","基础练习-素描纸"},{"fiber.bmp","基础练习-枯纤"},{"halftone.bmp","基础练习-漫画网点"},
            {"qs-grain.bmp","角色插画-铅笔纸纹"},{"qs-plane.bmp","角色插画-弧形扁锋"},{"qs-hair.bmp","角色插画-双线发丝"},
            {"qs-light.bmp","角色插画-分段高光"},{"qs-ice.bmp","角色插画-虹膜光点"}
        };
        private static readonly Dictionary<string,string> LegacyMaterialNames=new Dictionary<string,string>{
            {"flat.bmp","澄墨-弧角扁锋"},{"hair.bmp","墨试-主次丝"},{"dry.bmp","澄墨-断锋"},{"glint.bmp","澄墨-碎光扁锋"},
            {"paper.bmp","澄墨-素描纸"},{"fiber.bmp","澄墨-枯纤"},{"halftone.bmp","澄墨-漫画网点"},
            {"qs-grain.bmp","晴汐-细绒纸"},{"qs-plane.bmp","晴汐-弦月锋"},{"qs-hair.bmp","晴汐-双梢"},
            {"qs-light.bmp","晴汐-碎刃"},{"qs-ice.bmp","晴汐-碎晶"}
        };

        private static string MaterialPath(string directory,string stem,byte[] bytes)
        {
            for(int i=1;;i++)
            {
                string name=i==1?stem:stem+"-"+i;
                string path=Path.Combine(directory,name+".bmp");
                if(!File.Exists(path)||(new FileInfo(path).Length==bytes.Length && File.ReadAllBytes(path).SequenceEqual(bytes)))return path;
            }
        }

        internal string AddMaterial(string folder,string resource,Dictionary<string,byte[]> additions)
        {
            if(resource==null)return "";
            byte[] bytes;
            using(var src=typeof(ChengmoImport).Assembly.GetManifestResourceStream("AtriKeys.brushes."+resource))
            using(var reader=new BinaryReader(src))bytes=reader.ReadBytes((int)src.Length);
            string directory=Path.Combine(profile.SettingsPath,folder);
            string legacy;
            if(LegacyMaterialNames.TryGetValue(resource,out legacy))
            {
                string existing=MaterialPath(directory,legacy,bytes);
                if(File.Exists(existing))return Path.GetFileNameWithoutExtension(existing);
            }
            string path=MaterialPath(directory,MaterialNames[resource],bytes);
            if(!File.Exists(path))additions[path]=bytes;
            return Path.GetFileNameWithoutExtension(path);
        }

        private void Install(string backupRoot)
        {
            if(Missing==0)return;
            if(profile.HasChanged())throw new IOException("画笔库有变化，请重新检查本次导入。");
            string dir=profile.ToolsPath;
            int toolId=NextId(dir,@"^(\d+)\.sait(?:dat|lnk)$");
            int groupId=NextId(dir,@"^_(\d+)\.saitgrp$");
            var additions=new Dictionary<string,byte[]>();
            var edits=new Dictionary<string,byte[]>();
            var newGroups=new List<int>();
            var names=new HashSet<string>(profile.Tools.Select(t=>t.Name));
            foreach(var section in missing.GroupBy(b=>pack.IsSpecial(b.Index)))
            {
                string title=TargetGroupName(section.Key);
                var group=profile.Groups.FirstOrDefault(g=>g.Name==title);
                var ids=new List<int>();
                foreach(var study in section)
                {
                    string name=study.Name;
                    for(int n=1;!names.Add(name);n++)name=study.Name+"（"+pack.Name+(n==1?"":n.ToString())+"）";
                    var recipe=MeasuredBrush.Recipes[study.Index];
                    string tip=AddMaterial(@"brushfom\bristle",recipe.Tip,additions);
                    string texture=AddMaterial("brushtex",recipe.Texture,additions);
                    additions.Add(Path.Combine(dir,toolId+".saitdat"),Utf8.GetBytes(recipe.NativeTool(name,tip,texture)));
                    ids.Add(toolId++);
                }
                string file=Path.Combine(dir,"_"+(group==null?groupId:group.Id)+".saitgrp");
                if(group!=null)edits.Add(file,AppendSlots(file,ids));
                else
                {
                    additions.Add(file,NewGroup(title,ids));
                    newGroups.Add(groupId++);
                }
            }
            if(newGroups.Count>0)
            {
                string set=Path.Combine(dir,"_0.saitset");
                edits.Add(set,AppendSlots(set,newGroups));
            }

            Commit(backupRoot,additions,edits,null);
        }

        internal void Commit(string backupRoot,Dictionary<string,byte[]> additions,Dictionary<string,byte[]> edits,
            Dictionary<int,int> upgrades)
        {
            string label=upgrades==null?"导入"+pack.Name+" "+Missing+" 支前":"自动更新"+pack.Name+" "+edits.Count+" 支前";
            string backup=BrushArchive.Save(profile,backupRoot,label).Folder;
            foreach(string path in edits.Keys)File.Copy(path,Path.Combine(backup,Path.GetFileName(path)));
            if(upgrades==null)File.WriteAllText(Path.Combine(backup,"还原说明.txt"),
                "本次只追加了"+pack.Name+"画笔。需要撤销时，请先退出 SAI2。若导入后又改动过分组，请先另存现有配置。\r\n将本目录的分组文件复制回 "+
                profile.ToolsPath+"，再移走下列本次新增的文件。\r\n"+String.Join("\r\n",additions.Keys),Encoding.UTF8);
            if(backupRoot==BrushArchive.Root&&IsSaiRunning)throw new IOException("请先退出 SAI2。");
            var created=new List<string>();
            var changed=new List<string>();
            try
            {
                foreach(var pair in additions)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(pair.Key));
                    using(var output=new FileStream(pair.Key,FileMode.CreateNew,FileAccess.Write))
                    {
                        created.Add(pair.Key);
                        output.Write(pair.Value,0,pair.Value.Length);
                    }
                }
                // Publish references only after every preset and material exists.
                foreach(var pair in edits)
                {
                    using(var output=File.Create(pair.Key))
                    {
                        changed.Add(pair.Key);
                        output.Write(pair.Value,0,pair.Value.Length);
                    }
                }
                var latest=SaiProfile.Load(profile.SettingsPath);
                if(upgrades!=null)
                {
                    foreach(var pair in upgrades)
                        if(!latest.Brushes.Any(t=>t.TargetId==pair.Key&&MeasuredBrush.Recipes[pair.Value].Matches(latest,t,true)))
                            throw new IOException("画笔更新未通过核对，已撤回本次改动。");
                }
                else if(missing.Any(PreparePack(latest,pack).NeedsImport))
                    throw new IOException("导入后仍有缺笔，已撤回本次改动。");
                BackupPath=backup;
            }
            catch
            {
                foreach(string path in changed)File.Copy(Path.Combine(backup,Path.GetFileName(path)),path,true);
                foreach(string path in created)File.Delete(path);
                throw;
            }
        }
    }
}
