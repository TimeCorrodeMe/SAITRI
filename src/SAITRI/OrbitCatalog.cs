using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AtriKeys
{
    internal sealed class OrbitBrush
    {
        internal string Id,Name,Group;
        internal bool Favorite,Eraser;
        internal SaiTool Sai;
        internal PsPreset Ps;
        internal BrushStudy Example;
        internal object Identity {get{return (object)Sai??(object)Ps??(object)Example??this;}}
    }

    // The gallery and the floating palette share one confirmed Photoshop
    // history. Never treat a position in the panel as a persistent brush ID.
    internal sealed class PsOrbit
    {
        internal static PsOrbit Loaded;
        internal readonly PsLibrary Library;
        internal readonly Dictionary<string,PsCatalog.Tip> Tips;
        internal readonly PsShelf Shelf;
        private readonly OrbitCatalog catalog;

        // Reuse identities and group names for the lifetime of a panel read.
        // Only favorites and history can change without a new panel snapshot.
        internal OrbitCatalog Catalog
        {
            get{catalog.SyncShelf();return catalog;}
        }

        internal PsOrbit(PsLibrary library,Dictionary<string,PsCatalog.Tip> tips,PsShelf shelf)
        {
            Library=library;Tips=tips;Shelf=shelf;
            Shelf.Bind(library.Items);
            catalog=new OrbitCatalog(this);
        }

        internal static async Task<PsOrbit> ReadAsync(CancellationToken token)
        {
            var library=await PsBridge.ReadAsync(token);
            var tips=await Task.Run(delegate{
                var measured=PsBridge.Measured(library.Items,token);
                return library.Items.Any(p=>!measured.Contains(p)&&!String.IsNullOrEmpty(p.SampleId))?
                    PsCatalog.LoadTips(library.File):new Dictionary<string,PsCatalog.Tip>();
            },token);
            token.ThrowIfCancellationRequested();
            return Loaded=new PsOrbit(library,tips,new PsShelf());
        }
    }

    internal sealed class OrbitCatalog
    {
        internal readonly SaiProfile Profile;
        internal readonly PsOrbit Photoshop;
        internal readonly List<OrbitBrush> All;
        // Native erasers belong only to explicitly borrowed slots. In
        // particular, adding one must not reorder anyone's existing wheel.
        internal readonly List<OrbitBrush> Erasers=new List<OrbitBrush>();
        private void AddEraser(string id,string name,string group,SaiTool tool)
        {
            var b=new OrbitBrush{Id=id,Name=name,Group=group,Sai=tool,Eraser=true};
            Erasers.Add(b);lookup[id]=b;
        }
        internal readonly List<string> Groups;
        internal readonly string Scope;
        private readonly List<OrbitBrush> recent=new List<OrbitBrush>(), favorites=new List<OrbitBrush>();
        private readonly Dictionary<string,OrbitBrush> lookup=new Dictionary<string,OrbitBrush>();
        private int revision=-1;

        internal bool Demo {get{return Profile==null&&Photoshop==null;}}

        // The editor can be explored before a painting application is linked.
        // These are bundled studies only. They are never sent to the host.
        internal OrbitCatalog()
        {
            AddEraser("example:eraser","橡皮擦","示例工具",null);
            Scope="preview";Groups=new List<string>();
            All=new List<OrbitBrush>();
            foreach(int i in new[]{14,15,22,16,19,20,23,17,13,18,21,24})
            {
                var study=BrushStudy.All[i];
                var b=new OrbitBrush{Id="example:"+i,Name=study.Name,Group="角色插画",Example=study};
                All.Add(b);lookup[b.Id]=b;
            }
        }

        internal OrbitCatalog(SaiProfile profile)
        {
            Profile=profile;
            Scope=profile.SettingsPath;
            foreach(var t in profile.Tools.Where(p=>p.Kind=="eraser"))
                AddEraser("erase:"+t.Id+":"+t.TargetId,t.Name,t.Group,t);
            Groups=BrushShelf.Names(profile);
            All=new List<OrbitBrush>(profile.Brushes.Count);
            var byTool=new Dictionary<SaiTool,OrbitBrush>();
            foreach(var tool in BrushShelf.Arranged(profile))
            {
                var b=new OrbitBrush{Id="s:"+tool.Id+":"+tool.TargetId+":"+tool.Kind,Name=tool.Name,
                    Group=tool.Group,Sai=tool};
                All.Add(b);lookup[b.Id]=b;byTool[tool]=b;
            }
            foreach(var tool in BrushShelf.Filter(profile,profile.Brushes,false,null))
            {
                var b=byTool[tool];b.Favorite=true;favorites.Add(b);
            }
            recent.AddRange(BrushShelf.Filter(profile,profile.Brushes,true,null).Select(tool=>byTool[tool]));
        }

        internal OrbitCatalog(PsOrbit ps)
        {
            Photoshop=ps;
            Scope="photoshop";
            AddEraser("native:eraser","橡皮擦","Photoshop 工具",null);
            All=new List<OrbitBrush>(ps.Library.Items.Count);
            foreach(var p in ps.Library.Items)
            {
                var b=new OrbitBrush{Id=ps.Shelf.Reference(p),Name=p.Name,Group=p.Group,Ps=p};
                if(b.Id!=null)lookup[b.Id]=b;
                All.Add(b);
            }
            Groups=All.Select(b=>b.Group).Where(g=>!String.IsNullOrEmpty(g)).Distinct().ToList();
            SyncShelf();
        }

        internal void SyncShelf()
        {
            var shelf=Photoshop.Shelf;
            if(revision==shelf.Revision)return;
            revision=shelf.Revision;
            foreach(var b in favorites)b.Favorite=false;
            favorites.Clear();recent.Clear();
            foreach(var p in shelf.Favorites)
            {
                var b=Resolve(shelf.Reference(p));
                if(b!=null){b.Favorite=true;favorites.Add(b);}
            }
            foreach(var p in shelf.Recent)
            {
                var b=Resolve(shelf.Reference(p));
                if(b!=null)recent.Add(b);
            }
        }

        internal OrbitBrush Previous {get{return recent.Skip(1).FirstOrDefault();}}

        internal OrbitBrush Resolve(string key)
        {
            OrbitBrush b;
            return key!=null&&lookup.TryGetValue(key,out b)?b:null;
        }

        internal List<OrbitBrush> Order(OrbitPlan plan) {return Arrange(plan,false);}
        internal List<OrbitBrush> Home(OrbitPlan plan) {return Arrange(plan,true);}

        private List<OrbitBrush> Arrange(OrbitPlan plan,bool firstPage)
        {
            IEnumerable<OrbitBrush> source;
            if(plan.Source=="favorite")source=favorites;
            else if(plan.Source=="recent")source=recent;
            else if(plan.Source.StartsWith("group:",StringComparison.Ordinal))
            {
                string group=plan.Source.Substring(6);
                source=All.Where(b=>b.Group==group);
            }
            else if(plan.Source.StartsWith("set:",StringComparison.Ordinal))
            {
                string group=plan.Source.Substring(4);
                if(Photoshop!=null||Demo)source=All.Where(b=>b.Group==group);
                else
                {
                    var ids=All.ToDictionary(b=>b.Sai);
                    source=BrushShelf.Filter(Profile,Profile.Brushes,false,group).Select(t=>ids[t]);
                }
            }
            else source=favorites.Concat(recent).Concat(All);
            var pinned=new HashSet<OrbitBrush>();
            var order=new List<OrbitBrush>();
            for(int i=0;i<plan.Count;i++)
            {
                var b=Resolve(plan.Pins[i]);
                order.Add(b);
                if(b!=null)pinned.Add(b);
            }
            int slot=0;
            foreach(var b in source)
            {
                if(!pinned.Add(b))continue;
                while(slot<plan.Count&&plan.Pins[slot]!=null)slot++;
                if(slot<plan.Count)order[slot++]=b;
                else if(firstPage)break;
                else order.Add(b);
            }
            return order;
        }
    }
}
