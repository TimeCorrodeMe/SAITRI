using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AtriKeys
{
    // The panel position is not an identity. Prefer the saved preset UID,
    // then its catalog key. Unmatched live entries may not have either.
    internal sealed class PsShelf
    {
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        private static readonly string FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "绘画软件","photoshop","画笔收藏.tsv");
        private readonly Dictionary<PsPreset,string> ids=new Dictionary<PsPreset,string>();
        private readonly Dictionary<string,PsPreset> byId=new Dictionary<string,PsPreset>();
        private readonly HashSet<PsPreset> pinned=new HashSet<PsPreset>();
        private List<PsPreset> catalog;
        private List<string> favorites=new List<string>(),recent=new List<string>();
        private readonly bool unreadable;
        internal readonly List<PsPreset> Favorites=new List<PsPreset>(),Recent=new List<PsPreset>();
        internal string Error { get; private set; }
        internal int Revision {get;private set;}

        internal PsShelf()
        {
            try
            {
                var lines=File.ReadAllLines(FileName,Utf8);
                if(lines.Length!=2)throw new InvalidDataException();
                favorites=Row(lines[0],"favorites");
                recent=Row(lines[1],"recent");
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            catch(Exception e)
            {
                if(!LabStorage.Recoverable(e)&&!(e is DecoderFallbackException))throw;
                unreadable=true;
                favorites.Clear();recent.Clear();
                Error="无法读取 Photoshop 收藏和最近记录，已保留原文件。";
            }
        }

        private static List<string> Row(string text,string name)
        {
            string[] fields=text.Split('\t');
            if(fields[0]!=name)throw new InvalidDataException();
            var result=new List<string>();
            foreach(string field in fields.Skip(1))
            {
                string id=Utf8.GetString(Convert.FromBase64String(field));
                if(id.Length<=2||id[1]!=':'||"ukn".IndexOf(id[0])<0)throw new InvalidDataException();
                result.Add(id);
            }
            return result.Distinct().ToList();
        }

        private static string Row(string name,List<string> ids)
        {
            return name+String.Concat(ids.Select(id=>"\t"+Convert.ToBase64String(Utf8.GetBytes(id))))+Environment.NewLine;
        }

        private static string PathId(PsPreset pen){return "n:"+pen.Group+"\0"+pen.Name;}

        internal void Bind(List<PsPreset> pens)
        {
            if(catalog==pens&&ids.Count==pens.Count)return;
            catalog=pens;
            ids.Clear();byId.Clear();
            var named=new HashSet<string>(favorites.Concat(recent).Where(id=>id.StartsWith("n:",StringComparison.Ordinal)));
            var uids=pens.Where(p=>!String.IsNullOrEmpty(p.Uid)).ToLookup(p=>p.Uid);
            var paths=named.Count>0||pens.Any(p=>p.LiveOnly)?pens.ToLookup(PathId):null;
            var saved=new Dictionary<string,string>();
            foreach(var pen in pens)
            {
                string path=paths!=null?PathId(pen):null;
                string id;
                if(pen.LiveOnly&&paths[path].Count()==1)id=path;
                else if(!String.IsNullOrEmpty(pen.Uid)&&uids[pen.Uid].Count()==1)id="u:"+pen.Uid;
                else id="k:"+pen.Key;
                if(!pen.LiveOnly&&path!=null&&named.Contains(path)&&paths[path].Count()==1)saved[path]=id;
                ids[pen]=id;
                // A missing or ambiguous reference stays on disk for the next read.
                if(byId.ContainsKey(id)||id.Length<=2)byId[id]=null;
                else byId.Add(id,pen);
            }
            // A first save in Photoshop can give a live preset a stable UID.
            // Adopt it only after a unique match. Persist on the next user edit.
            if(saved.Count!=0)
            {
                Func<string,string> promote=key=>saved.ContainsKey(key)&&byId[saved[key]]!=null?saved[key]:key;
                favorites=favorites.Select(promote).Distinct().ToList();
                recent=recent.Select(promote).Distinct().ToList();
            }
            Resolve();
        }

        private void Resolve()
        {
            Revision++;
            Favorites.Clear();Recent.Clear();pinned.Clear();
            foreach(string id in favorites)
            {
                PsPreset pen;
                if(byId.TryGetValue(id,out pen)&&pen!=null){Favorites.Add(pen);pinned.Add(pen);}
            }
            foreach(string id in recent)
            {
                PsPreset pen;
                if(byId.TryGetValue(id,out pen)&&pen!=null)Recent.Add(pen);
            }
        }

        internal string Reference(PsPreset pen)
        {
            string key;
            return ids.TryGetValue(pen,out key)&&byId[key]==pen?key:null;
        }

        internal bool IsFavorite(PsPreset pen){return pinned.Contains(pen);}

        internal bool ToggleFavorite(PsPreset pen){return Change(pen,true);}
        internal bool Record(PsPreset pen){return Change(pen,false);}

        private bool Change(PsPreset pen,bool favorite)
        {
            if(unreadable)return false;
            Error=null;
            string id;
            if(pen==null||!ids.TryGetValue(pen,out id)||byId[id]!=pen)
            {
                Error="无法唯一识别这支画笔。请刷新 Photoshop 画笔库。";
                return false;
            }
            if(!favorite&&recent.FirstOrDefault()==id)return true;
            var list=new List<string>(favorite?favorites:recent);
            if(!list.Remove(id)||!favorite)list.Insert(0,id);
            if(!favorite&&list.Count>BrushShelf.RecentLimit)
                list.RemoveRange(BrushShelf.RecentLimit,list.Count-BrushShelf.RecentLimit);
            try
            {
                GuideData.WriteTextAtomically(FileName,Row("favorites",favorite?list:favorites)+Row("recent",favorite?recent:list));
            }
            catch(Exception e)
            {
                if(!LabStorage.Recoverable(e))throw;
                Error="未能保存 Photoshop 收藏和最近记录，请检查目录写入权限。";
                return false;
            }
            if(favorite)favorites=list;else recent=list;
            Resolve();
            return true;
        }
    }
}
