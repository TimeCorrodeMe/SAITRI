using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed class InkPlan
    {
        private static readonly InkPlan[] builtins = new InkPlan[9];
        internal readonly int Width,Height;
        internal readonly int[] Paper,Ink,Visits,Changed;
        internal readonly double Feather;

        internal static int[] Pixels(BitmapSource bitmap)
        {
            var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Pbgra32,null,0);
            var pixels=new int[bitmap.PixelWidth*bitmap.PixelHeight];
            converted.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            return pixels;
        }

        internal InkPlan(int width,int[] paper,int[] ink,int[] visits,double feather)
        {
            Width=width;
            Height=ink.Length/width;
            Paper=paper;
            Ink=ink;
            Visits=visits;
            Feather=feather;
            var changes=new List<int>();
            for(int index=0;index<visits.Length;index++)
                if(visits[index]!=0)changes.Add(index);
            Changed=changes.ToArray();
        }

        internal static InkPlan For(BrushStudy study)
        {
            return study.Playback.Value;
        }

        // The baked travel resources describe the original chart exclusively.
        internal static InkPlan ForChart(BrushStudy study)
        {
            if(!study.HasChart)return study.Playback.Value;
            int id=study.Index;
            if(builtins[id]!=null)return builtins[id];
            return builtins[id]=Recorded(study.Chart,id==6?BrushStudy.BlendStart:null,"AtriKeys.travel."+id);
        }

        internal static InkPlan Recorded(BitmapSource finish,BitmapSource start,string resource)
        {
            using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                return FromStream(finish,start,data);
        }

        internal static InkPlan FromStream(BitmapSource finish,BitmapSource start,Stream data)
        {
            var colors=Pixels(finish);
            var paper=start==null?new int[colors.Length]:Pixels(start);
            if(start==null)
                for(int index=0;index<paper.Length;index++)paper[index]=colors[0];

            using(var deflate=new DeflateStream(data,CompressionMode.Decompress))
            using(var reader=new BinaryReader(deflate))
            {
                double feather=reader.ReadDouble();
                var visits=new int[colors.Length];
                var raw=reader.ReadBytes(visits.Length*4);
                Buffer.BlockCopy(raw,0,visits,0,visits.Length*4);
                return new InkPlan(finish.PixelWidth,paper,colors,visits,feather);
            }
        }
    }

    internal sealed class InkClock
    {
        private static readonly List<InkClock> active=new List<InkClock>();
        private static readonly Stopwatch time=Stopwatch.StartNew();
        private static readonly DispatcherTimer dwell=new DispatcherTimer(DispatcherPriority.Background)
            { Interval=TimeSpan.FromMilliseconds(180) };
        private static FrameworkElement hoverCard,hoverView;
        private static ScrollViewer hoverScroll;
        private static FrameworkElement trialCard;
        private static InkClock paused;
        private readonly DependencyObject view;
        private readonly DependencyProperty progress;
        private double start,duration;
        private int revision;

        // Invalidate each visible stroke once per presentation frame. A single
        // time base keeps the stagger between cards even when a frame is missed.
        private static void Render(object sender,EventArgs args)
        {
            double now=time.Elapsed.TotalMilliseconds;
            for(int index=active.Count-1;index>=0;index--)
            {
                var clock=active[index];
                if(clock.start>now)continue;
                double phase=(now-clock.start)/clock.duration;
                if(phase>=1)clock.Stop();
                else clock.view.SetValue(clock.progress,phase);
            }
        }

        internal InkClock(DependencyObject target,DependencyProperty property)
        {
            view=target;
            progress=property;
        }

        // One pending gesture for the entire gallery. Moving across a row must
        // neither rewind an active stroke nor start a replay on every card.
        internal static void Hover(FrameworkElement card,FrameworkElement preview)
        {
            CancelHover();
            if(trialCard!=null||preview==null||!CanHover(card))return;
            var image=preview as SwatchImage;
            if(image!=null&&image.Source==null)return;
            foreach(var clock in active)if(clock.view==preview)return;
            hoverCard=card;
            hoverView=preview;
            hoverScroll=Viewport(card);
            card.MouseLeave+=LeaveCard;
            if(hoverScroll!=null)hoverScroll.ScrollChanged+=LeaveCard;
            dwell.Tick+=StartHover;
            dwell.Start();
        }

        private static bool CanHover(FrameworkElement card)
        {
            if(!SaitriWindow.MotionEnabled||!card.IsVisible)return false;
            var studio=Window.GetWindow(card) as StudioWindow;
            return studio==null||!studio.IsScrolling;
        }

        private static void LeaveCard(object sender,EventArgs e){CancelHover();}

        private static void CancelHover()
        {
            if(hoverCard==null)return;
            dwell.Stop();
            dwell.Tick-=StartHover;
            hoverCard.MouseLeave-=LeaveCard;
            if(hoverScroll!=null)hoverScroll.ScrollChanged-=LeaveCard;
            hoverCard=hoverView=null;
            hoverScroll=null;
        }

        private static void StartHover(object sender,EventArgs e)
        {
            var preview=hoverView;
            bool ready=CanHover(hoverCard)&&InView(preview,hoverScroll);
            CancelHover();
            if(!ready)return;
            var paper=preview as BrushPaper;
            if(paper!=null)paper.Replay();
            else ((SwatchImage)preview).Replay();
        }

        internal static ScrollViewer Viewport(FrameworkElement element)
        {
            for(DependencyObject p=element;p!=null;p=VisualTreeHelper.GetParent(p))
                if(p is ScrollViewer)return (ScrollViewer)p;
            return null;
        }

        internal static void FinishIn(ScrollViewer viewport)
        {
            if(hoverScroll==viewport)CancelHover();
            for(int i=active.Count-1;i>=0;i--)
                if(Viewport(active[i].view as FrameworkElement)==viewport)active[i].Stop();
        }

        // WPF considers all children of a ScrollViewer visible, even off-screen rows.
        internal static bool InView(FrameworkElement element,ScrollViewer scroll)
        {
            if(!element.IsVisible)return false;
            if(scroll==null)return true;
            var p=element.TranslatePoint(new Point(),scroll);
            return p.X<scroll.ActualWidth&&p.Y<scroll.ActualHeight&&
                p.X+element.ActualWidth>0&&p.Y+element.ActualHeight>0;
        }

        internal void WhenInView(FrameworkElement element,Action startPlayback)
        {
            if(!SaitriWindow.MotionEnabled)return;
            int request=revision;
            element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                if(request!=revision||!SaitriWindow.MotionEnabled||active.Contains(this)||paused==this||!InView(element,Viewport(element)))return;
                var studio=Window.GetWindow(element) as StudioWindow;
                if(studio!=null&&(studio.IsScrolling||studio.DeferPlayback(delegate{
                    if(request==revision)WhenInView(element,startPlayback);
                })))return;
                startPlayback();
            }));
        }

        // A trial covers one preview. Keep its current frame and any remaining
        // stagger delay, including when its thumbnail arrives during contact.
        internal static void PauseIn(FrameworkElement card)
        {
            CancelHover();
            trialCard=card;
            for(int i=active.Count-1;i>=0;i--)
                if(card.IsAncestorOf(active[i].view)){active[i].Pause();break;}
        }

        private void Pause()
        {
            paused=this;
            start-=time.Elapsed.TotalMilliseconds;
            Detach();
        }

        internal static void ResumeIn(FrameworkElement card)
        {
            if(card!=trialCard)return;
            trialCard=null;
            if(paused==null)return;
            var clock=paused;
            paused=null;
            clock.start+=time.Elapsed.TotalMilliseconds;
            clock.Attach();
        }

        internal void Play(int milliseconds,int delay)
        {
            if(view==hoverView)CancelHover();
            start=time.Elapsed.TotalMilliseconds+delay;
            duration=milliseconds;
            // Keep the previous frame until this card's staggered start.
            if(delay<=0)view.SetValue(progress,0.0);
            if(trialCard!=null&&trialCard.IsAncestorOf(view)){Pause();return;}
            Attach();
        }

        private void Attach()
        {
            if(active.Count==0)CompositionTarget.Rendering+=Render;
            if(!active.Contains(this))active.Add(this);
        }

        private void Detach()
        {
            if(active.Remove(this)&&active.Count==0)CompositionTarget.Rendering-=Render;
        }

        internal bool Running { get { return active.Contains(this); } }

        internal void Continue(int milliseconds)
        {
            duration=milliseconds;
            start=time.Elapsed.TotalMilliseconds-duration*(double)view.GetValue(progress);
            Attach();
        }

        internal void Seek(double phase)
        {
            if(view==hoverView)CancelHover();
            revision++;
            if(paused==this)paused=null;
            Detach();
            view.SetValue(progress,phase);
        }

        internal void Stop(){Seek(1.0);}
    }

    internal sealed class InkMotion
    {
        private readonly InkPlan plan;
        private readonly WriteableBitmap surface;
        private readonly int[] pixels;
        private readonly int[] density=new int[4096];

        internal InkMotion(InkPlan source)
        {
            plan=source;
            pixels=(int[])plan.Paper.Clone();
            surface=new WriteableBitmap(plan.Width,plan.Height,96,96,PixelFormats.Pbgra32,null);
            surface.WritePixels(new Int32Rect(0,0,plan.Width,plan.Height),pixels,plan.Width*4,0);
        }

        private static int Mix(int from,int to,int amount)
        {
            const int pair=0xff00ff;
            int rest=256-amount;
            int redBlue=((from&pair)*rest+(to&pair)*amount+0x800080)>>8;
            int alphaGreen=(((from>>8)&pair)*rest+((to>>8)&pair)*amount+0x800080);
            return (redBlue&pair)|(alphaGreen&~pair);
        }

        internal BitmapSource Frame(double progress)
        {
            double now=progress*4095;
            double radius=4095*plan.Feather;
            for(int moment=0;moment<density.Length;moment++)
            {
                double begin=Math.Max(0,moment-radius);
                double end=Math.Min(4095,moment+radius);
                double fraction=(now-begin)/(end-begin);
                density[moment]=fraction<=0?0:fraction>=1?256:
                    (int)Math.Round(256*fraction*fraction*(3-2*fraction));
            }
            int left=plan.Width,top=plan.Height,right=-1,bottom=-1;
            foreach(int index in plan.Changed)
            {
                int visit=plan.Visits[index];
                int amount=density[visit&4095];
                int weight=(int)((uint)visit>>24);
                if(weight<255)
                    amount=(amount*weight+density[(visit>>12)&4095]*(255-weight)+127)/255;
                int color=amount==0?plan.Paper[index]:amount==256?plan.Ink[index]:
                    Mix(plan.Paper[index],plan.Ink[index],amount);
                if(color==pixels[index])continue;
                pixels[index]=color;
                int row=index/plan.Width,column=index-row*plan.Width;
                left=Math.Min(left,column);
                right=Math.Max(right,column);
                top=Math.Min(top,row);
                bottom=Math.Max(bottom,row);
            }
            if(right>=left)
                surface.WritePixels(new Int32Rect(left,top,right-left+1,bottom-top+1),pixels,plan.Width*4,left,top);
            return surface;
        }
    }
}
