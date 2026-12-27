using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AtriKeys
{
    // Pins occupy real positions on page one. A missing pinned brush is a
    // hole, not permission to substitute a similarly named brush.
    internal sealed class OrbitPlan
    {
        public string Name="常用", Source="", Keys="";
        public int Count=8, Start;
        public string[] Pins=new string[8];

        internal OrbitPlan Copy()
        {
            var p=(OrbitPlan)MemberwiseClone();
            p.Pins=(string[])Pins.Clone();
            return p;
        }

        internal void Assign(int slot,string id)
        {
            if(id!=null)
            {
                int earlier=Array.IndexOf(Pins,id);
                if(earlier>=0)Pins[earlier]=Pins[slot];
            }
            Pins[slot]=id;
        }

        internal bool Valid()
        {
            return (Count==4||Count==6||Count==8)&&Start>=0&&Start<8 && Pins!=null && Pins.Length==8 &&
                !String.IsNullOrWhiteSpace(Name)&&Name.Length<=32&&!Name.Any(Char.IsControl)&&Keys!=null&&Source!=null;
        }
    }

    internal sealed class OrbitBook
    {
        internal const int SaiDefault=0x30020, PhotoshopDefault=0x20051;
        internal sealed class Library
        {
            public string Scope;
            public int Active;
            public List<OrbitPlan> Plans=new List<OrbitPlan>{new OrbitPlan()};
        }
        internal sealed class Document
        {
            public int Open,Previous;
            public List<Library> Libraries=new List<Library>();
        }

        private static readonly Dictionary<string,OrbitBook> books=new Dictionary<string,OrbitBook>();
        internal static event Action Changed;
        private readonly string file;
        private readonly bool locked;
        private Document data;
        internal string Error {get;private set;}
        internal int Open {get{return data.Open;}}
        internal int Previous {get{return data.Previous;}}
        internal static OrbitBook Current {get{return For(DrawingApps.IsPhotoshop);}}
        internal static OrbitBook For(bool photoshop)
        {
            string key=photoshop?"photoshop":"sai2";
            OrbitBook book;
            if(!books.TryGetValue(key,out book))books[key]=book=new OrbitBook(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"绘画软件",key,"工作方案.json"),photoshop);
            return book;
        }

        internal OrbitBook(string path,bool photoshop)
        {
            file=path;
            data=new Document{Open=photoshop?PhotoshopDefault:SaiDefault};
            try
            {
                var loaded=new JavaScriptSerializer().Deserialize<Document>(File.ReadAllText(path));
                if(loaded==null||!ValidKeys(loaded.Open,loaded.Previous)||loaded.Libraries==null||
                    loaded.Libraries.Any(l=>l==null||l.Scope==null||l.Plans==null||l.Active<0||l.Active>=l.Plans.Count||
                        l.Plans.Any(p=>p==null||!p.Valid())))throw new InvalidDataException();
                data=loaded;
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            catch(Exception ex)
            {
                if(!LabStorage.Recoverable(ex)&&!(ex is InvalidOperationException)&&!(ex is InvalidDataException))throw;
                locked=true;Error="工作方案无法读取，已保留原文件。";
            }
        }

        internal static bool ValidKeys(int trigger,int previous)
        {
            return (trigger==0||trigger==SaiDefault||(!SaiKeyBinding.Reserved(trigger)&&(trigger>255||(trigger>=112&&trigger<=122))))
                &&(previous==0||(previous!=trigger&&!SaiKeyBinding.Reserved(previous)));
        }

        internal string Conflict(int key)
        {
            return KeyConflict(key,Open,Previous);
        }

        internal static string KeyConflict(int key,int open,int previous)
        {
            if(key==0||key!=open&&key!=previous)return null;
            return ShortcutUsage.DisplayKeys(key)+" 已用于「"+(key==open?"呼出选笔环":"上一支")+"」，可在「环形选笔」中改键。";
        }

        internal Library Find(string scope)
        {
            return data.Libraries.FirstOrDefault(l=>String.Equals(l.Scope,scope,StringComparison.OrdinalIgnoreCase))
                ??new Library{Scope=scope};
        }

        internal Library Draft(string scope)
        {
            var l=Find(scope);
            return new Library{Scope=scope,Active=l.Active,Plans=l.Plans.Select(p=>p.Copy()).ToList()};
        }

        internal OrbitPlan CurrentPlan(string scope)
        {
            var l=Find(scope);
            return l.Plans[l.Active];
        }

        internal bool Save(Library l,int trigger,int previous)
        {
            if(locked)return false;
            if(!ValidKeys(trigger,previous)){Error="请为选笔和上一支设置不同的可用按键。";return false;}
            if(l.Active<0||l.Active>=l.Plans.Count||l.Plans.Any(p=>!p.Valid())||
                l.Plans.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=l.Plans.Count)
            {Error="请使用不同的方案名，每个名称最多 32 个字符。";return false;}
            var next=new Document{Open=trigger,Previous=previous,Libraries=data.Libraries.Where(
                old=>!String.Equals(old.Scope,l.Scope,StringComparison.OrdinalIgnoreCase)).ToList()};
            next.Libraries.Add(new Library{Scope=l.Scope,Active=l.Active,Plans=l.Plans.Select(p=>p.Copy()).ToList()});
            try{ GuideData.WriteTextAtomically(file,new JavaScriptSerializer().Serialize(next)); }
            catch(Exception ex)
            {
                if(!LabStorage.Recoverable(ex)&&!(ex is InvalidOperationException))throw;
                Error="工作方案未保存，请检查目录的写入权限。";return false;
            }
            data=next;Error=null;
            var notify=Changed;
            if(notify!=null)notify();
            return true;
        }
    }
}
