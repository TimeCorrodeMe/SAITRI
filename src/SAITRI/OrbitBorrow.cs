using System;
using System.Threading.Tasks;

namespace AtriKeys
{
    // The source is the live tool. The shelf's most recent entry is not
    // necessarily what the artist was using when the gesture started.
    internal sealed class OrbitBorrow
    {
        internal string Original;
        internal Func<Func<bool>,bool> Return;

        internal static Task<OrbitBorrow> TakeAsync(OrbitCatalog catalog,OrbitBrush target,Func<bool> ready)
        {
            return Task.Run(delegate{
                if(!ready())throw new OperationCanceledException();
                if(catalog.Photoshop!=null)
                    return PsBridge.Borrow(catalog.Photoshop.Library,target,ready);
                var profile=catalog.Profile;
                if(!BrushSwitch.TryReserve())throw new InvalidOperationException("正在使用工具面板，请稍后再试。");
                try
                {
                    if(!BrushBatch.Matches(profile)||profile.HasChanged())
                        throw new InvalidOperationException("画笔库与 SAI2 不一致，请先刷新。");
                    using(var grid=SaiGrid.Open(profile))
                    {
                        var source=grid.Selected;
                        if(!grid.Ready||!SaiGrid.StrokeTool(source)||!grid.IsSelected(source))
                            throw new InvalidOperationException("请先在普通图层选中一支可见画笔。");
                        if(source.TargetId==target.Sai.TargetId)
                            throw new InvalidOperationException("已在使用这支笔，无需临时切换。");
                        if(!ready())throw new OperationCanceledException();
                        if(!grid.SelectStrokeTool(target.Sai,ready)||!grid.CommitSelection(target.Sai))
                            throw new InvalidOperationException(grid.Error??"未能确认临时工具，请检查 SAI2。");
                        var snapshot=grid.Bookmark();
                        return new OrbitBorrow{Original=source.Name,Return=active=>
                            PutBack(profile,source,target.Sai,snapshot,active)};
                    }
                }
                finally{BrushSwitch.Release();}
            });
        }

        private static bool PutBack(SaiProfile profile,SaiTool original,SaiTool temporary,SaiGrid.Position before,Func<bool> ready)
        {
            if(!ready()||!BrushSwitch.TryReserve())return false;
            try
            {
                if(!ready()||profile.HasChanged())return false;
                using(var grid=SaiGrid.Open(profile))
                {
                    if(!ready()||!grid.Ready||grid.Selected!=temporary||!grid.IsSelected(temporary))return false;
                    return grid.ReturnTo(original,before,ready);
                }
            }
            finally{BrushSwitch.Release();}
        }
    }

    // A capture notification may describe an entire short dot between two
    // input timer ticks. Wait for both the button and capture to be up. A
    // second stroke must never receive a delayed tool change.
    internal sealed class OrbitContact
    {
        internal enum Phase { Ready, Drawing, Return, Cancel }
        internal Phase State {get;private set;}
        private bool capture,ended;

        internal void Edge(bool start)
        {
            if(State==Phase.Cancel)return;
            if(start)
            {
                if(ended||State==Phase.Return){State=Phase.Cancel;return;}
                capture=true;
                State=Phase.Drawing;
            }
            else if(capture){capture=false;ended=true;}
        }

        internal Phase Read(bool valid,bool pressed,bool captured,bool overCanvas)
        {
            if(!valid||State==Phase.Cancel)return State=Phase.Cancel;
            if(State==Phase.Return)return pressed||captured?State=Phase.Cancel:State;
            if(pressed||captured)
            {
                if(!overCanvas&&State==Phase.Ready)return State=Phase.Cancel;
                State=Phase.Drawing;
            }
            else if(State==Phase.Drawing&&!capture)State=Phase.Return;
            return State;
        }
    }
}
