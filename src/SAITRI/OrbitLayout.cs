using System;
using System.Windows;

namespace AtriKeys
{
    // Logical coordinates are shared by the live palette and its layout editor.
    // Animation moves the paint, never the sector boundaries.
    internal sealed class OrbitLayout
    {
        internal const double Side=440, Origin=Side/2, Inner=82, Outer=200, Middle=142;
        internal readonly int Count, Start;
        internal readonly double Arc;
        internal readonly double Zone, Diameter, FlickDistance, TapRadius;
        internal readonly bool Left;

        internal OrbitLayout(OrbitPlan plan) : this(plan.Count,plan.Start)
        {
            Left=plan.Left;
            Zone=Inner+plan.Zone*12;
            Diameter=Side+plan.RingSize*72;
            FlickDistance=40+plan.Zone*12;
            if(plan.Tuning!=null)
            {
                FlickDistance=plan.Tuning.Travel*Side/Diameter;
                TapRadius=plan.Tuning.Slop*Side/Diameter;
            }
        }

        internal OrbitLayout(int count,int start)
        {
            Count=count==4||count==6?count:8;
            Start=(start%Count+Count)%Count;
            Arc=360.0/Count;Zone=Inner;Diameter=Side;FlickDistance=40;TapRadius=12;
        }

        internal Point PointAt(double degrees,double radius)
        {
            double a=degrees*Math.PI/180;
            return new Point(Origin+radius*Math.Sin(a),Origin-radius*Math.Cos(a));
        }

        internal double Angle(int slot){return (slot+Start)*Arc*(Left?-1:1);}

        internal int Hit(Point cursor,Point anchor,int previous)
        {
            if((cursor-anchor).Length<12)return -1;
            double x=cursor.X-Origin,y=cursor.Y-Origin;
            double r=x*x+y*y;
            if(r<Zone*Zone||r>(Outer+7)*(Outer+7))return -1;
            return Direction(x,y,previous);
        }

        internal int Direction(double x,double y,int previous)
        {
            double a=Math.Atan2(x,-y)*180/Math.PI;
            if(previous>=0 && previous<Count &&
                Math.Abs(Math.IEEERemainder(a-Angle(previous),360))<Arc*.5+2.5)return previous;
            return ((int)Math.Floor((Left?-a:a)/Arc+.5)-Start+Count*2)%Count;
        }

        internal Rect Fit(Rect work,Point anchor,double scale)
        {
            return Bounds(work,anchor,scale*Diameter/Side);
        }

        internal static Rect Bounds(Rect work,Point anchor,double scale)
        {
            double side=Math.Min(Math.Round(Side*scale),Math.Min(work.Width,work.Height));
            return new Rect(Math.Max(work.Left,Math.Min(work.Right-side,Math.Round(anchor.X-side/2))),
                Math.Max(work.Top,Math.Min(work.Bottom-side,Math.Round(anchor.Y-side/2))),side,side);
        }
    }

    // Lock on first release. A second key or leaving the canvas must not
    // turn an interrupted gesture into a click with an unrelated modifier.
    internal sealed class OrbitGesture
    {
        internal enum Result { Hold, Cancel, Commit }
        internal int Locked {get;private set;}
        private int firstUp;
        private readonly int chord;
        internal OrbitGesture(int keys){chord=keys;Locked=-1;}

        internal Result Step(int hovered,bool active,bool triggerDown,int mods,bool cancel,int now)
        {
            if(!active||cancel||(mods&~chord)!=0)return Result.Cancel;
            if(Locked<0)
            {
                if(triggerDown && mods==(chord&0x70000))return Result.Hold;
                if(hovered<0)return Result.Cancel;
                Locked=hovered;
                firstUp=now;
            }
            if(unchecked(now-firstUp)>3000)return Result.Cancel;
            return !triggerDown&&mods==0 ? Result.Commit : Result.Hold;
        }
    }
}
