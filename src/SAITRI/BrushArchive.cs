using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AtriKeys
{
    // A restore point belongs to one raster library. Keep the original SAI files
    // usable outside SAITRI as well, without archiving artwork or user documents.
    internal sealed class BrushArchive
    {
        internal static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"画笔导入备份");
        internal readonly string Folder, Description;
        internal readonly int Count;
        private readonly string source;
        private string Settings { get { return Path.Combine(Folder,"备份","settings"); } }

        private BrushArchive(string folder,string path,string label,int count)
        {
            Folder=folder; source=path; Description=label; Count=count;
        }

        internal static BrushArchive[] List(SaiProfile profile,string root)
        {
            var results=new List<BrushArchive>();
            if(Directory.Exists(root))
            foreach(var path in Directory.GetDirectories(root).OrderByDescending(p=>p,StringComparer.Ordinal))
            {
                var header=Path.Combine(path,"画笔库.txt");
                if(!File.Exists(header))continue;
                var lines=File.ReadAllLines(header);
                int count;
                if(lines.Length>=3&&String.Equals(lines[0],profile.SettingsPath,StringComparison.OrdinalIgnoreCase)
                    &&Int32.TryParse(lines[2],out count))
                    results.Add(new BrushArchive(path,lines[0],lines[1],count));
            }
            return results.ToArray();
        }

        private static IEnumerable<string> Materials(SaiProfile profile)
        {
            return profile.Tools.SelectMany(t=>new[]{profile.ResolveTip(t),profile.ResolveTexture(t)})
                .Where(s=>s!=null).Select(s=>s.Substring(profile.SettingsPath.Length+1))
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static void Copy(string root,string target,IEnumerable<string> relative)
        {
            foreach(var file in relative)
            {
                string path=Path.Combine(target,file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.Copy(Path.Combine(root,file),path,true);
            }
        }

        internal static BrushArchive Save(SaiProfile profile,string root,string label)
        {
            return Capture(profile,root,label,Materials(profile));
        }

        private static BrushArchive Capture(SaiProfile profile,string root,string label,IEnumerable<string> materials)
        {
            string name=DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture);
            var archive=new BrushArchive(Path.Combine(root,name),profile.SettingsPath,label,profile.Brushes.Count);
            var files=profile.Files().Select(f=>Path.Combine(@"custool\nrm",f.Name));
            Copy(profile.SettingsPath,archive.Settings,files.Concat(materials));
            if(profile.HasChanged())throw new IOException("画笔库在备份时发生变化，请刷新后再试。");
            File.WriteAllLines(Path.Combine(archive.Folder,"画笔库.txt"),new[]{profile.SettingsPath,label,archive.Count.ToString()},Encoding.UTF8);
            return archive;
        }

        private string[] SavedMaterials()
        {
            // An automatic backup may include a texture no longer used in this
            // snapshot but overwritten by a restore. Include it on undo as well.
            return new[]{"brushtex","scatter",@"brushfom\blotmap",@"brushfom\bristle",@"brushfom\brshape"}
                .Select(folder=>Path.Combine(Settings,folder)).Where(Directory.Exists)
                .SelectMany(folder=>Directory.GetFiles(folder,"*.bmp"))
                .Select(path=>path.Substring(Settings.Length+1)).ToArray();
        }

        internal void Restore(SaiProfile profile,string root)
        {
            if(!String.Equals(source,profile.SettingsPath,StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择原画笔库的备份。");
            var saved=SaiProfile.Load(Settings);
            var materials=SavedMaterials();
            var existing=Materials(profile).Union(materials.Where(p=>File.Exists(Path.Combine(source,p))),
                StringComparer.OrdinalIgnoreCase).ToArray();
            var before=Capture(profile,root,"恢复前自动备份",existing);
            var originals=saved.Files();
            var names=new HashSet<string>(originals.Select(f=>f.Name),StringComparer.OrdinalIgnoreCase);
            var previous=profile.Files();
            var changed=new List<string>();
            try
            {
                // Publish the group list last. Never unlink current-only records
                // until their replacements and the new group list are in place.
                var files=originals.OrderBy(f=>f.Name=="_0.saitset").Select(f=>Path.Combine(@"custool\nrm",f.Name));
                foreach(string file in materials.Concat(files))
                {
                    string path=Path.Combine(source,file);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var input=File.OpenRead(Path.Combine(Settings,file)))
                    using(var output=File.Create(path))
                    {
                        changed.Add(file);
                        input.CopyTo(output);
                    }
                }
                foreach(var file in previous.Where(f=>!names.Contains(f.Name)))
                {
                    file.Delete();
                    changed.Add(Path.Combine(@"custool\nrm",file.Name));
                }
                SaiProfile.Load(source);
            }
            catch
            {
                foreach(var file in changed)
                {
                    var old=Path.Combine(before.Settings,file);
                    var path=Path.Combine(source,file);
                    if(File.Exists(old))File.Copy(old,path,true);
                    else File.Delete(path);
                }
                throw;
            }
        }

        // Remove only this position, preserving sparse slots, shared targets and other links.
        internal static void Remove(SaiProfile profile,SaiTool tool,string root)
        {
            if(!profile.Brushes.Contains(tool)||profile.Tools.Count<=1)
                throw new IOException("需要保留至少一个普通图层工具。");
            var group=profile.Groups.Single(g=>g.Id==tool.GroupId);
            var fallback=group.Tools.FirstOrDefault(t=>t.Id!=tool.Id);
            string path=Path.Combine(profile.ToolsPath,"_"+tool.GroupId+".saitgrp");
            var original=File.ReadAllBytes(path);
            var text=Encoding.UTF8.GetString(original);
            string changed=Regex.Replace(text,@"(?m)^"+tool.GridIndex+"="+tool.Id+@"\r?\n","");
            if(text==changed)throw new IOException("画笔位置已更改，请刷新后重试。");
            int selected=unchecked((int)0x90000000)+tool.Id;
            int next=fallback==null?0:unchecked((int)0x90000000)+fallback.Id;
            changed=Regex.Replace(changed,@"(?m)^((?:csr|prv)bid\d+=I:)"+selected+@"(?=\r?$)",m=>m.Groups[1].Value+next);
            Save(profile,root,"移除「"+tool.Name+"」前");
            try
            {
                File.WriteAllBytes(path,Encoding.UTF8.GetBytes(changed));
                var result=SaiProfile.Load(profile.SettingsPath);
                if(result.Tools.Count!=profile.Tools.Count-1)throw new IOException("分组没有按预期更新。");
            }
            catch { File.WriteAllBytes(path,original); throw; }
        }
    }
}
