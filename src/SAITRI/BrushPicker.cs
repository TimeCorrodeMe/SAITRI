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
    internal sealed class BrushPicker : SaitriWindow
    {
        private const int ExtendedStyle=-20,PassThrough=0x20;
        private static string conflict;
        private static OrbitBook conflictBook;
        private static int conflictOpen,conflictBack;
        internal static string Shortcut
        {
            get
            {
                var book=OrbitBook.Current;
                if(conflict!=null&&conflictBook==book&&conflictOpen==book.Open&&conflictBack==book.Previous)return conflict;
                return book.Open==0?"已关闭":ShortcutUsage.DisplayKeys(book.Open);
            }
        }
        internal static bool SetConflict(string problem)
        {
            var book=OrbitBook.Current;
            if(conflict==problem&&book==conflictBook&&conflictOpen==book.Open&&conflictBack==book.Previous)return false;
            conflictBook=book;conflictOpen=book.Open;conflictBack=book.Previous;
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
        private int chord,started;
        private OrbitCatalog catalog;
        private bool switching,previous,reading,prepared,closed;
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
            dismiss.Tick+=delegate{Cancel();};
            Closed+=delegate{closed=true;};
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

        private bool Down(int key) { return down(key); }

        private int Modifiers()
        {
            return (Down(0x11)?0x10000:0)|(Down(0x12)?0x20000:0)|(Down(0x10)?0x40000:0);
        }

        internal async void BeginPick(int trigger,bool back)
        {
            if(trigger==0||tick.IsEnabled||switching||Down(1)||Down(2)||Down(27)||Down(91)||Down(92))return;
            if(!back&&(!Down(trigger&255)||Modifiers()!=(trigger&0x70000)))return;
            Cancel();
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
                if(live==null||!live.Library.Online||!PsBridge.IsCurrent(live.Library))
                {
                    reading=true;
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
                    if(canvas!=input.PickerCanvas||!back&&(!Down(trigger&255)||Modifiers()!=(trigger&0x70000)))
                    {Cancel();return;}
                }
                if(!live.Library.Online){Notice(live.Library.Message);return;}
                catalog=new OrbitCatalog(live);
            }
            if(back)
            {
                if(catalog.Previous==null)Notice("先选用两支画笔，再切回上一支。");
                return;
            }
            var plan=OrbitBook.Current.CurrentPlan(catalog.Scope);
            if(catalog.All.Count==0){Notice("没有可用的画笔，请刷新画笔库。");return;}
            wheel.Bind(catalog,plan,false,true);
            if(!wheel.HasBrushes){Notice("当前方案没有可用画笔，请在环形选笔中更换画笔集。");return;}
            Open(true);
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
            var fit=OrbitLayout.Bounds(new Rect(area.X,area.Y,area.Width,area.Height),new Point(anchor.X,anchor.Y),dpi);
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
                if(!previous&&(!held||mods!=(chord&0x70000))||Down(1)||unchecked(now-started)>3500){Cancel();return;}
                if(!IsVisible&&unchecked(now-started)>180){status.Text="正在读取 Photoshop 画笔…";Open(false);}
                return;
            }
            if(catalog==null)return;
            var entry=catalog;
            var root=canvas;
            OrbitBrush choice;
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
                    if(!wheel.Navigating)Cancel();
                    return;
                }
                if(gesture.Locked<0)wheel.Indicate(AtPointer());
                var action=gesture.Step(wheel.Selected,true,held,mods,false,now);
                if(action==OrbitGesture.Result.Cancel){Finish();return;}
                if(action==OrbitGesture.Result.Hold)
                {
                    if(gesture.Locked>=0)wheel.Confirm("松开全部按键");
                    return;
                }
                choice=wheel.Item(gesture.Locked);
            }
            Finish();
            if(choice==null||root!=input.PickerCanvas)return;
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
                if(!String.IsNullOrEmpty(problem)&&root==input.PickerCanvas)Notice(problem);
            }
            catch(OperationCanceledException){}
            catch(Exception ex)
            {
                if(entry.Photoshop!=null&&PsOrbit.Loaded==entry.Photoshop)PsOrbit.Loaded=null;
                if(root==input.PickerCanvas)Notice(ex is InvalidOperationException?ex.Message:"画笔切换失败，请刷新画笔库。");
            }
            finally{switching=false;}
        }

        private void Notice(string text)
        {
            Cancel();status.Text=text;
            Open(false);
            OrbitArt.Fade(banner,.2,1,120);
            dismiss.Interval=TimeSpan.FromMilliseconds(2500);dismiss.Start();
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
            tick.Stop();dismiss.Stop();
            if(load!=null){load.Cancel();load=null;}
            reading=false;catalog=null;gesture=null;canvas=IntPtr.Zero;
            if(IsVisible)Hide();
            wheel.Release();
        }

        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window,StringBuilder title,int length);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window,int index,int value);
    }
}
