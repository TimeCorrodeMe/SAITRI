using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace AtriKeys
{
    // A non-activating palette. Only the focus-checked WM_HOTKEY starts a
    // gesture. No keyboard or mouse hook is needed to follow its release.
    internal sealed partial class BrushPicker : SaitriWindow
    {
        private const int ExtendedStyle=-20,PassThrough=0x20;
        private static string conflict;
        private static OrbitBook conflictBook;
        private static int conflictOpen,conflictBack,conflictSide;
        internal static string Shortcut
        {
            get
            {
                var book=OrbitBook.Current;
                if(conflict!=null&&conflictBook==book&&conflictOpen==book.Open&&conflictBack==book.Previous&&conflictSide==book.Side)return conflict;
                return book.Open!=0?ShortcutUsage.DisplayKeys(book.Open):
                    book.SideKey!=0?ShortcutUsage.DisplayKeys(book.SideKey):"已关闭";
            }
        }
        internal static bool SetConflict(string problem)
        {
            var book=OrbitBook.Current;
            if(conflict==problem&&book==conflictBook&&conflictOpen==book.Open&&conflictBack==book.Previous&&conflictSide==book.Side)return false;
            conflictBook=book;conflictOpen=book.Open;conflictBack=book.Previous;conflictSide=book.Side;
            conflict=problem;return true;
        }

        private readonly SaiShortcutInput input;
        private readonly DispatcherTimer tick=new DispatcherTimer(DispatcherPriority.Input)
            {Interval=TimeSpan.FromMilliseconds(12)};
        private readonly DispatcherTimer dismiss=new DispatcherTimer(DispatcherPriority.Background);
        private readonly OrbitWheel wheel=new OrbitWheel();
        private readonly Viewbox scale;
        private readonly Border banner;
        private readonly TextBlock status;
        private System.Drawing.Point anchor;
        private IntPtr canvas;
        private OrbitGesture gesture;
        private OrbitPress press;
        private OrbitPlan plan;
        private readonly OrbitCue cue=new OrbitCue();
        private System.Collections.Generic.List<OrbitBrush> home;
        private double units;
        private bool side;
        private int cueSlot;
        private int chord,started;
        private OrbitCatalog catalog;
        private bool switching,previous,reading,releasedWhileReading,prepared,closed;
        private CancellationTokenSource load;

        private readonly Func<int,bool> down;
        private readonly Func<System.Drawing.Point> pointer;

        internal BrushPicker(SaiShortcutInput source) : this(source,key=>GetAsyncKeyState(key)<0,()=>Forms.Cursor.Position) {}

        internal BrushPicker(SaiShortcutInput source,Func<int,bool> held,Func<System.Drawing.Point> position)
        {
            input=source;down=held;pointer=position;
            Title="SAITRI · 环形选笔";
            WindowStyle=WindowStyle.None;
            WindowStartupLocation=WindowStartupLocation.Manual;
            ResizeMode=ResizeMode.NoResize;
            ShowInTaskbar=ShowActivated=Focusable=false;
            Topmost=AllowsTransparency=true;
            Background=Brushes.Transparent;
            FontFamily=GuideTypography.Display;
            SourceInitialized+=delegate{
                var handle=new WindowInteropHelper(this).Handle;
                const int noActivate=0x08000000,toolWindow=0x80;
                SetWindowLong(handle,ExtendedStyle,GetWindowLong(handle,ExtendedStyle)|noActivate|toolWindow);
            };
            scale=new Viewbox{Child=wheel,Stretch=Stretch.Uniform};
            status=new TextBlock{Foreground=Ink,FontSize=13,TextWrapping=TextWrapping.Wrap,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center};
            banner=new Border{Margin=new Thickness(5),Padding=new Thickness(14,6,14,6),Child=status,
                Background=Surface,BorderBrush=OutlineBrush,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13)};
            tick.Tick+=Track;
            dismiss.Tick+=delegate{
                if(stroke!=null){dismiss.Stop();if(IsVisible)Hide();}
                else Cancel();
            };
            Closed+=delegate{closed=true;DropLoan();};
        }

        // Populate the hidden window's WPF template once the painter is idle.
        // No gallery scan or host command is needed to warm the visual tree.
        internal void Prepare()
        {
            if(prepared||closed)return;
            prepared=true;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                if(closed||tick.IsEnabled||IsVisible||Dispatcher.HasShutdownStarted)return;
                Content=scale;
                new WindowInteropHelper(this).EnsureHandle();
                var bounds=new Size(OrbitLayout.Side,OrbitLayout.Side);
                scale.Measure(bounds);scale.Arrange(new Rect(bounds));
                scale.UpdateLayout();
            }));
        }

        internal static bool HasDocument(IntPtr window)
        {
            if (window==IntPtr.Zero) return false;
            var title = new StringBuilder(512);
            return GetWindowText(window,title,title.Capacity)>0 &&
                title.ToString().IndexOf(" - ",StringComparison.Ordinal)>0;
        }

        internal static SaiProfile Library()
        {
            string wanted = StudioPreferences.Current.BrushLibrary;
            var current = ProfileSync.Current;
            if(current!=null||ProfileSync.Linked)return current;
            if (!String.IsNullOrEmpty(wanted))
            {
                var match=ProfileSync.Candidates.FirstOrDefault(p =>
                    String.Equals(p.SettingsPath,wanted,StringComparison.OrdinalIgnoreCase));
                if(match!=null)return match;
            }
            return ProfileSync.Candidates.Count==1 ? ProfileSync.Candidates[0] : null;
        }

        private static int PulseLimit(OrbitBook book)
        {
            var library=DrawingApps.IsSai?Library():null;
            string scope=DrawingApps.IsSai?(library==null?null:library.SettingsPath):"photoshop";
            var tuning=scope==null?null:book.CurrentPlan(scope).Tuning;
            return tuning==null?book.HoldMs:tuning.Hold;
        }

        private bool Down(int key) { return down(key); }

        private int Modifiers()
        {
            return (Down(0x11)?0x10000:0)|(Down(0x12)?0x20000:0)|(Down(0x10)?0x40000:0);
        }

        internal async void BeginPick(int trigger,bool back)
        {
            if(trigger==0||tick.IsEnabled||switching||Down(1)||Down(2)||Down(27)||Down(91)||Down(92))return;
            var book=OrbitBook.Current;
            bool mapped=!back&&book.SideKey==trigger;
            if(!back&&(!Down(trigger&255)||Modifiers()!=(trigger&0x70000)))
            {
                // Some tablet drivers deliver both edges in a single turn.
                // Never accept an old queued notification as a fresh tap.
                if(!mapped||Down(trigger&255)||(Modifiers()&~trigger)!=0||
                    (uint)unchecked(Environment.TickCount-GetMessageTime())>=PulseLimit(book))return;
                back=true;
            }
            Cancel();side=mapped;
            canvas=input.PickerCanvas;
            if(canvas==IntPtr.Zero)return;
            anchor=pointer();
            chord=trigger;previous=back;started=Environment.TickCount;
            gesture=new OrbitGesture(chord);
            tick.Start();
            if(DrawingApps.IsSai)
            {
                var library=Library();
                if(library==null||ProfileSync.Busy)
                {
                    Notice(ProfileSync.Busy?"正在读取画笔库，请稍后再试":"请在画笔管理中选择当前 SAI2 画笔库");
                    return;
                }
                catalog=new OrbitCatalog(library);
            }
            else
            {
                var live=PsOrbit.Loaded;
                if(live==null||!PsBridge.IsCurrent(live.Library,input.PickerProcess))
                {
                    reading=true;releasedWhileReading=false;
                    var job=load=new CancellationTokenSource();
                    try
                    {
                        live=await PsOrbit.ReadAsync(job.Token);
                        if(job!=load||job.IsCancellationRequested)return;
                    }
                    catch(OperationCanceledException){return;}
                    catch(Exception)
                    {
                        if(job==load)Notice("未能读取 Photoshop 画笔。请在画笔管理中刷新。");
                        return;
                    }
                    finally{if(load==job){load=null;reading=false;}job.Dispose();}
                    if(canvas!=input.PickerCanvas||Down(1)||Down(2)||Down(27)||Down(91)||Down(92)||
                        (Modifiers()&~trigger)!=0){Cancel();return;}
                    if(live.Library.Online&&(releasedWhileReading||
                        (!back||mapped)&&(!Down(trigger&255)||Modifiers()!=(trigger&0x70000))))
                    {
                        Notice("画笔已就绪，请重新按键选笔。",1200);
                        return;
                    }
                }
                if(!live.Library.Online){Notice(live.Library.Message);return;}
                catalog=live.Catalog;
            }
            plan=book.CurrentPlan(catalog.Scope);
            if(back)
            {
                if(catalog.Previous==null)Notice("请先在 SATRI 中选用两支不同的画笔。");
                return;
            }
            if(catalog.All.Count==0){Notice("没有可用的画笔，请刷新画笔库。");return;}
            press=new OrbitPress(plan,side,book.HoldMs,started);
            var area=Forms.Screen.FromPoint(anchor).WorkingArea;
            var scaleFactor=NativeHost.MonitorScale(area,new WindowInteropHelper(this).EnsureHandle());
            units=press.Layout.Fit(new Rect(area.X,area.Y,area.Width,area.Height),
                new Point(anchor.X,anchor.Y),scaleFactor).Width/OrbitLayout.Side;
            if(plan.Tuning!=null)units=scaleFactor*press.Layout.Diameter/OrbitLayout.Side;
            if(press.State==OrbitPress.Mode.Ring)ShowRing();
            else if(IsVisible)Hide();
        }

        private bool ShowRing()
        {
            wheel.Compact=press.Layout.Diameter<380;
            wheel.Bind(catalog,plan,false,true);
            if(!wheel.HasBrushes){Notice("当前方案没有可用画笔，请在环形选笔中更换画笔集。");return false;}
            Open(true);
            return true;
        }

        private void TransparentToMouse(bool pass)
        {
            var handle=new WindowInteropHelper(this).Handle;
            if(handle==IntPtr.Zero)return;
            int style=GetWindowLong(handle,ExtendedStyle);
            SetWindowLong(handle,ExtendedStyle,pass?style|PassThrough:style&~PassThrough);
        }

        private void Open(bool ring)
        {
            Content=ring?(UIElement)scale:banner;
            var hwnd=new WindowInteropHelper(this).EnsureHandle();
            var area=Forms.Screen.FromPoint(anchor).WorkingArea;
            double dpi=NativeHost.MonitorScale(area,hwnd);
            var fit=ring?press.Layout.Fit(new Rect(area.X,area.Y,area.Width,area.Height),new Point(anchor.X,anchor.Y),dpi):Rect.Empty;
            int w=ring?(int)fit.Width:Math.Min(area.Width,(int)Math.Round(340*dpi));
            int h=ring?w:Math.Min(area.Height,(int)Math.Round(76*dpi));
            int x=ring?(int)fit.X:Math.Max(area.Left,Math.Min(anchor.X-w/2,area.Right-w));
            int y=ring?(int)fit.Y:Math.Max(area.Top,Math.Min(anchor.Y+12,area.Bottom-h));
            Width=w/dpi;Height=h/dpi;
            TransparentToMouse(!ring);
            NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
            Show();
            NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
            UpdateLayout();
        }

        private void Signal(OrbitLayout layout,int slot,OrbitBrush choice,bool applied,bool left)
        {
            if(!IsVisible||Content!=cue)
            {
                Content=cue;
                var hwnd=new WindowInteropHelper(this).EnsureHandle();
                var area=Forms.Screen.FromPoint(anchor).WorkingArea;
                double dpi=NativeHost.MonitorScale(area,hwnd);
                int w=Math.Min(area.Width,(int)Math.Round(OrbitCue.Wide*dpi));
                int h=Math.Min(area.Height,(int)Math.Round(OrbitCue.High*dpi));
                int gap=(int)Math.Round(20*dpi);
                int x=anchor.X+(left?gap:-w-gap),y=anchor.Y-h-gap;
                if(x<area.Left||x+w>area.Right)x=anchor.X+(left?-w-gap:gap);
                if(y<area.Top)y=anchor.Y+gap;
                x=Math.Max(area.Left,Math.Min(x,area.Right-w));
                y=Math.Max(area.Top,Math.Min(y,area.Bottom-h));
                Width=w/dpi;Height=h/dpi;
                TransparentToMouse(true);
                NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
                cue.Reveal();Show();
                NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
            }
            cueSlot=slot;
            cue.PointTo(layout,slot,choice,applied);
            if(!applied&&plan!=null&&plan.Temporary(slot,choice))cue.BorrowHint();
            if(applied)
            {
                cue.Dismiss();
                dismiss.Interval=TimeSpan.FromMilliseconds(470);
                dismiss.Start();
            }
        }

        private int AtPointer()
        {
            var p=pointer();
            return wheel.Hit(wheel.PointFromScreen(new Point(p.X,p.Y)),wheel.PointFromScreen(new Point(anchor.X,anchor.Y)));
        }

        private async void Track(object sender,EventArgs args)
        {
            bool invalid=canvas==IntPtr.Zero||canvas!=input.PickerCanvas||Down(27)||Down(2)||Down(91)||Down(92);
            if(invalid){Cancel();return;}
            bool held=Down(chord&255);
            int mods=Modifiers(),now=Environment.TickCount;
            if(reading)
            {
                if(Down(1)||(mods&~chord)!=0||unchecked(now-started)>3500){Cancel();return;}
                // A short first gesture must not repeatedly abort a cold
                // panel read, nor apply a stale choice once the read finishes.
                if((!previous||side)&&(!held||mods!=(chord&0x70000)))releasedWhileReading=true;
                if(!IsVisible&&unchecked(now-started)>180){status.Text="正在读取 Photoshop 画笔…";Open(false);}
                return;
            }
            if(catalog==null)return;
            var entry=catalog;
            var root=canvas;
            OrbitBrush choice;
            if(!previous&&press.State!=OrbitPress.Mode.Ring&&gesture.Locked<0)
            {
                if(Down(1)||(mods&~chord)!=0){Cancel();return;}
                var here=pointer();
                var delta=new Vector(here.X-anchor.X,here.Y-anchor.Y)/units;
                bool up=!held||mods!=(chord&0x70000);
                switch(press.Sample(delta,up,now))
                {
                    case OrbitPress.Mode.Waiting:return;
                    case OrbitPress.Mode.Cancel:Cancel();return;
                    case OrbitPress.Mode.Previous:
                        previous=true;
                        if(entry.Previous==null){Notice("请先在 SATRI 中选用两支不同的画笔。");return;}
                        break;
                    case OrbitPress.Mode.Ring:
                        if(!ShowRing())return;
                        break;
                    case OrbitPress.Mode.Flick:
                        if(home==null)home=entry.Home(plan);
                        int slot=press.Direction;
                        if(!up&&cueSlot!=slot)Signal(press.Layout,slot,slot<0?null:home[slot],false,plan.Left);
                        break;
                }
            }
            bool fast=home!=null;
            if(previous)
            {
                if(Down(1)||(mods&~chord)!=0||unchecked(now-started)>3000){Cancel();return;}
                if(held||mods!=0)return;
                choice=entry.Previous;
            }
            else
            {
                if(Down(1))
                {
                    if(fast||!wheel.Navigating)Cancel();
                    return;
                }
                int hovered;
                if(fast)hovered=press.Direction>=0&&home[press.Direction]!=null?press.Direction:-1;
                else
                {
                    if(gesture.Locked<0)wheel.Indicate(AtPointer());
                    hovered=wheel.Selected;
                }
                var action=gesture.Step(hovered,true,held,mods,false,now);
                if(action==OrbitGesture.Result.Cancel){Finish();return;}
                if(action==OrbitGesture.Result.Hold)
                {
                    if(gesture.Locked>=0&&!fast)wheel.Confirm("松开全部按键");
                    if(gesture.Locked>=0&&fast&&cueSlot!=gesture.Locked)
                        Signal(press.Layout,gesture.Locked,home[gesture.Locked],false,plan.Left);
                    return;
                }
                choice=fast?home[gesture.Locked]:wheel.Item(gesture.Locked);
            }
            bool once=!previous&&(fast||wheel.Page==0)&&plan.Temporary(gesture.Locked,choice);
            bool feedback=fast||previous&&side;
            bool left=plan.Left;
            var compass=fast?press.Layout:null;
            int target=fast?gesture.Locked:-1;
            if(once)Cancel();else Finish();
            if(choice==null||root!=input.PickerCanvas)return;
            if(once)
            {
                await StartLoan(entry,choice,left);
                return;
            }
            if(choice.Eraser)return;
            switching=true;
            try
            {
                string problem=null;
                if(entry.Photoshop==null)
                {
                    if(entry.Profile!=Library()||ProfileSync.Busy)return;
                    problem=await BrushSwitch.UseAsync(entry.Profile,choice.Sai,()=>
                        DrawingApps.IsSai&&root==input.PickerCanvas&&!Down(1)&&!Down(2)&&!Down(27));
                }
                else
                {
                    if(PsOrbit.Loaded!=entry.Photoshop)return;
                    await PsBridge.SelectOnCanvasAsync(choice.Ps,input.CheckPhotoshopCanvas(root));
                    if(!entry.Photoshop.Shelf.Record(choice.Ps))problem=entry.Photoshop.Shelf.Error;
                }
                if(root==input.PickerCanvas)
                {
                    if(!String.IsNullOrEmpty(problem))Notice(problem);
                    else if(feedback&&!closed&&!Down(1)&&!Down(2)&&!Down(27))
                        Signal(compass,target,choice,true,left);
                }
            }
            catch(OperationCanceledException){}
            catch(Exception ex)
            {
                if(entry.Photoshop!=null&&PsOrbit.Loaded==entry.Photoshop)PsOrbit.Loaded=null;
                if(root==input.PickerCanvas)Notice(ex is InvalidOperationException?ex.Message:"画笔切换失败，请刷新画笔库。");
            }
            finally{switching=false;}
        }

        private void Notice(string text,int duration=2500)
        {
            Cancel();status.Text=text;
            Open(false);
            OrbitArt.Fade(banner,.2,1,120);
            dismiss.Interval=TimeSpan.FromMilliseconds(duration);dismiss.Start();
        }

        private void Finish()
        {
            tick.Stop();
            catalog=null;
            if(!MotionEnabled||!IsVisible||Content!=scale){Cancel();return;}
            TransparentToMouse(true);
            wheel.Fold();
            dismiss.Interval=TimeSpan.FromMilliseconds(104);dismiss.Start();
        }

        internal void Cancel()
        {
            DropLoan();
            tick.Stop();dismiss.Stop();
            if(load!=null){load.Cancel();load=null;}
            reading=false;catalog=null;gesture=null;canvas=IntPtr.Zero;
            press=null;plan=null;home=null;side=false;cueSlot=-2;
            if(IsVisible)Hide();
            wheel.Release();
        }

        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window,StringBuilder title,int length);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern int GetMessageTime();
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window,int index,int value);
    }
}
