using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace AtriKeys
{
    // Stored on a plan. These two lengths are in Windows logical pixels,
    // independent of the size of either the sample surface or the popup.
    internal sealed class OrbitTuning
    {
        public int Hold, Travel, Slop;

        internal bool Valid()
        {
            return Hold>=150&&Hold<=390&&Slop>=7&&Slop<=23&&Travel>=20&&Travel<=96&&Travel>=Slop+9;
        }

        internal OrbitTuning Adjusted(int field,int steps)
        {
            var next=Copy();
            if(field==0)next.Hold+=steps*10;
            else if(field==1)next.Travel+=steps*2;
            else if(field==2)next.Slop+=steps;
            else return null;
            return next.Valid()?next:null;
        }

        internal OrbitTuning Copy() {return (OrbitTuning)MemberwiseClone();}
    }

    // Only the three proposed thresholds can leave this exercise. Raw
    // strokes are discarded as soon as the calibration view closes.
    internal sealed class OrbitCalibration
    {
        private sealed class Sample
        {
            internal int Time;
            internal double Peak,End;
            internal Vector Offset;
            internal readonly List<int> Crossings=new List<int>();
            internal int At(int distance){return Crossings[distance-1];}
        }

        private readonly List<Sample> measured=new List<Sample>();
        private Sample current;
        private int started;
        internal const int Repeats=3;
        internal int Count {get{return measured.Count;}}
        internal bool Collecting {get{return current!=null;}}
        internal bool Tapping {get{return Count<Repeats;}}
        internal bool Done {get{return Count==2*Repeats;}}
        internal OrbitTuning Result {get;private set;}
        internal int Duration {get;private set;}
        internal double Length {get;private set;}
        internal string Error {get;private set;}
        internal Vector Offset(int index){return measured[index].Offset;}
        internal int SampleMs(int index){return measured[index].Time;}
        internal int SamplePx(int index){return (int)Math.Round(measured[index].End);}
        internal int LastMs {get{return Count==0?0:measured.Last().Time;}}
        internal int LastDistance {get{return Count==0?0:(int)Math.Round(measured.Last().End);}}
        internal int TapMs {get{return Median(measured.Take(Repeats).Select(s=>(double)s.Time));}}
        internal int Reach {get{return Median(measured.Skip(Repeats).Select(s=>s.End));}}

        private static int Median(IEnumerable<double> values)
        {
            var series=values.OrderBy(n=>n).ToArray();
            return series.Length==0?0:(int)Math.Round(series[series.Length/2]);
        }

        internal void Undo()
        {
            Cancel(null);
            if(Count!=0)measured.RemoveAt(Count-1);
            Result=null;
        }

        internal void Cancel(string reason)
        {
            current=null;Error=reason;Duration=0;Length=0;
        }

        internal bool Start(int now)
        {
            if(Done||current!=null)return false;
            Cancel(null);
            current=new Sample();started=now;
            return true;
        }

        internal bool Move(Vector delta,int now,bool up)
        {
            var s=current;
            if(s==null)return false;
            Duration=s.Time=Math.Max(0,unchecked(now-started));
            s.Offset=delta;
            Length=s.End=delta.Length;
            if(s.Time>1200||Double.IsNaN(Length)||Length>1200)
            {Cancel("这次停留太久或移出练习区，请重试。");return false;}
            s.Peak=Math.Max(s.Peak,Length);
            while(s.Crossings.Count<96&&s.Crossings.Count+1<=Length)s.Crossings.Add(s.Time);
            if(!up)return false;
            current=null;
            if(Tapping)
            {
                if(s.Time<16)Error="只收到一瞬的按键，请检查侧键是否保持按下。";
                else if(s.Time>330)Error="这次按得太久，请像平时点按一样松开。";
                else if(s.Peak>19)Error="轻按时先别划动，松开后再移笔。";
            }
            else
            {
                double shortest=Math.Max(30,Math.Ceiling(measured.Take(Repeats).Max(t=>t.Peak))+17);
                if(s.End<shortest)Error="再划远一点，直接在终点松开。";
                else if(s.End<s.Peak*.70)Error="划到目标后直接松开，不必收回。";
                else if(s.Time<12||s.At((int)shortest)>325||s.Time>650)
                    Error="请连贯地短划一次，别等选笔环展开。";
            }
            if(Error!=null)return false;
            measured.Add(s);
            if(Done)Result=Recommend();
            return true;
        }

        private OrbitTuning Recommend()
        {
            var taps=measured.Take(Repeats).ToArray();
            var flicks=measured.Skip(Repeats).ToArray();
            int slop=Math.Max(7,(int)Math.Ceiling(taps.Max(t=>t.Peak))+4);
            int minimum=Math.Max(slop+9,20);
            // A brief hover at the end of a flick is not reaction time. Use
            // the recorded first crossing, not total time or an assumed speed.
            int travel=Math.Max(minimum,Math.Min(96,Math.Min((int)(flicks.Min(t=>t.End)*.76),
                (int)Math.Round(Reach*.45))));
            while(travel>minimum&&flicks.Max(t=>t.At(travel))>325)travel--;
            int target=Math.Max(taps.Max(t=>t.Time)+58,flicks.Max(t=>t.At(travel))+52);
            return new OrbitTuning{Hold=Math.Min(390,Math.Max(150,(target+9)/10*10)),Travel=travel,Slop=slop};
        }
    }
}
