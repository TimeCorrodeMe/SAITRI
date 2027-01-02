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
        // Zero values reproduce the 4.4 layout, including its hit area.
        public int RingSize, Zone;
        public bool Left, Flick;
        public string[] Pins=new string[8];
        public bool[] Once=new bool[8];
        public OrbitTuning Tuning;

        internal bool Temporary(int slot,OrbitBrush brush)
        {
            return slot>=0&&slot<Count&&brush!=null&&brush.Id!=null&&Pins[slot]==brush.Id&&
                (Once[slot]||brush.Eraser);
        }

        internal OrbitPlan Copy()
        {
            var p=(OrbitPlan)MemberwiseClone();
            p.Pins=(string[])Pins.Clone();
            p.Once=(bool[])Once.Clone();
            if(Tuning!=null)p.Tuning=Tuning.Copy();
            return p;
        }

        internal void Assign(int slot,string id)
        {
            int earlier=id==null?-1:Array.IndexOf(Pins,id);
            if(earlier==slot)return;
            bool borrow=earlier>=0&&Once[earlier];
            if(earlier>=0)
            {
                Pins[earlier]=Pins[slot];
                Once[earlier]=Once[slot];
            }
            Pins[slot]=id;
            Once[slot]=borrow;
        }

        internal void Rotate() { Start=(Start+(Left?Count-1:1))%Count; }

        internal bool Valid()
        {
            return RingSize>=-1&&RingSize<=1&&Zone>=-1&&Zone<=1&&
                (Count==4||Count==6||Count==8)&&Start>=0&&Start<8 && Pins!=null && Pins.Length==8 &&
                Once!=null&&Once.Length==8&&(Tuning==null||Tuning.Valid())&&
                !String.IsNullOrWhiteSpace(Name)&&Name.Length<=32&&!Name.Any(Char.IsControl)&&Keys!=null&&Source!=null;
        }
    }

    internal sealed class OrbitBook
    {
        internal const int SaiDefault=0x30020, PhotoshopDefault=0x20051;
        // Follow uses the regular opener, 0 disables tap/hold, other values
        // identify a separate keyboard shortcut emitted by the tablet driver.
        internal const int Follow=-1, DefaultHold=220;
        internal sealed class Library
        {
            public string Scope;
            public int Active;
            public List<OrbitPlan> Plans=new List<OrbitPlan>{new OrbitPlan()};
        }
        internal sealed class Document
        {
            public int Open,Previous,Side,HoldMs=DefaultHold;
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
        internal int Side {get{return data.Side;}}
        internal int HoldMs {get{return data.HoldMs;}}
        internal int SideKey {get{return Side==Follow?Open:Side;}}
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
                if(loaded==null||!ValidKeys(loaded.Open,loaded.Previous)||
                    !ValidSide(loaded.Side,loaded.Open,loaded.Previous,loaded.HoldMs)||loaded.Libraries==null||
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
            return (trigger==0||trigger==SaiDefault||(!SaiKeyBinding.Reserved(trigger)&&(trigger>255||(trigger>=112&&trigger<=135))))
                &&(previous==0||(previous!=trigger&&!SaiKeyBinding.Reserved(previous)));
        }

        internal static bool ValidSide(int side,int open,int previous,int hold)
        {
            if(hold!=160&&hold!=DefaultHold&&hold!=300)return false;
            if(side==Follow)return open!=0;
            return side==0||side!=open&&side!=previous&&side!=SaiDefault&&ValidKeys(side,0);
        }

        internal string Conflict(int key)
        {
            return KeyConflict(key,Open,Previous,Side);
        }

        internal static string KeyConflict(int key,int open,int previous,int side)
        {
            if(key==0||key!=open&&key!=previous&&key!=side)return null;
            return ShortcutUsage.DisplayKeys(key)+" 已用于「"+(key==open?"呼出选笔环":key==side?"笔侧键":"上一支")+"」，可在「环形选笔」中改键。";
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
            return SaveControls(l,trigger,previous,Side,HoldMs);
        }

        internal bool SaveControls(Library l,int trigger,int previous,int side,int hold)
        {
            if(locked)return false;
            if(!ValidSide(side,trigger,previous,hold)){Error="请检查侧键是否与其他操作重复。";return false;}
            if(!ValidKeys(trigger,previous)){Error="请为选笔和上一支设置不同的可用按键。";return false;}
            if(l.Active<0||l.Active>=l.Plans.Count||l.Plans.Any(p=>!p.Valid())||
                l.Plans.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=l.Plans.Count)
            {Error="请使用不同的方案名，每个名称最多 32 个字符。";return false;}
            var next=new Document{Open=trigger,Previous=previous,Side=side,HoldMs=hold,Libraries=data.Libraries.Where(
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
