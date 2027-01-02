using System;
using System.Windows;

namespace AtriKeys
{
    // Shared by the actual painter and the rehearsal in the editor. Distances
    // use the ring's logical scale but originate at the real press, even
    // when the visible window would have been clamped to a monitor edge.
    internal sealed class OrbitPress
    {
        internal enum Mode { Waiting, Ring, Flick, Previous, Cancel }
        internal readonly OrbitLayout Layout;
        internal readonly int HoldMs;
        internal readonly bool Tap, Quick;
        private readonly int start;
        private bool moved;
        internal bool CanTap {get{return Tap&&!moved;}}
        internal Mode State {get;private set;}
        internal int Direction {get;private set;}
        internal int Elapsed {get;private set;}
        internal double Distance {get;private set;}

        internal OrbitPress(OrbitPlan plan,bool tap,int hold,int now)
        {
            Layout=new OrbitLayout(plan);
            Tap=tap;Quick=plan.Flick;HoldMs=plan.Tuning==null?hold:plan.Tuning.Hold;start=now;Direction=-1;
            State=tap||Quick?Mode.Waiting:Mode.Ring;
        }

        internal Mode Sample(Vector delta,bool released,int now)
        {
            Elapsed=Math.Max(0,unchecked(now-start));
            Distance=delta.Length;
            if(State==Mode.Waiting)
            {
                // A short attempt that turns back is never a request for the
                // previous brush, even if its end point is the original pixel.
                if(Distance>=Layout.TapRadius)moved=true;
                if(Elapsed>=HoldMs)State=Mode.Ring;
                else if(Quick&&Distance>=Layout.FlickDistance)State=Mode.Flick;
                else if(!Quick&&moved)State=Mode.Ring;
                else if(released)State=CanTap?Mode.Previous:Mode.Cancel;
            }
            if(State==Mode.Flick)
            {
                double minimum=Layout.FlickDistance*(Direction<0?1:.8);
                Direction=Distance<minimum?-1:Layout.Direction(delta.X,delta.Y,Direction);
            }
            return State;
        }
    }
}
