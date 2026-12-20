using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Synthetic single-process WPF probe. Does not execute Program.Main, start host services,
// issue OS input, read personal presets, or connect to drawing software.
static class FrameProbe
{
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static Assembly lib;
    static Window studio;
    static ScrollViewer scroll;
    static bool ps,activated,offscreen;
    static string run,mode;
    static Type T(string name){return lib.GetType("AtriKeys."+name,true);}
    static object New(string name,params object[] args){return Activator.CreateInstance(T(name),I,null,args,Inv);}
    static object Get(object x,string name){return x.GetType().GetField(name,I).GetValue(x);}
    static U Field<U>(string name){return (U)Get(studio,name);}
    static void Set(object x,string name,object value){x.GetType().GetField(name,I).SetValue(x,value);}
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Pump(int ms){
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);
    }
    static BitmapSource Sample(int n){
        var v=new DrawingVisual();
        using(var d=v.RenderOpen()){
            d.DrawRectangle(Brushes.White,null,new Rect(0,0,880,352));
            var brush=new SolidColorBrush(Color.FromRgb((byte)(30+20*n),102,165));
            for(int x=50;x<830;x++){
                double t=(x-50)/780d;
                double y=170+Math.Sin(t*6.2+n*.26)*96;
                double w=2+Math.Sin(Math.PI*t)*(15+n);
                d.DrawEllipse(brush,null,new Point(x,y),w,w);
            }
        }
        var target=new RenderTargetBitmap(880,352,96,96,PixelFormats.Pbgra32);
        target.Render(v);target.Freeze();return target;
    }
    static void SaiFixture(){
        var profile=New("SaiProfile");
        string root=Directory.CreateDirectory("synthetic").FullName;
        foreach(var p in new[]{"SettingsPath","ToolsPath"})T("SaiProfile").GetProperty(p,I).SetValue(profile,root,null);
        T("SaiProfile").GetProperty("ToolCount",I).SetValue(profile,1024,null);
        var groups=(IList)Get(profile,"Groups");
        var tools=(IList)Get(profile,"Tools");
        var brushes=(IList)Get(profile,"Brushes");
        var templates=new string[8];
        for(int i=1;i<=8;i++){
            var g=New("SaiToolGroup");
            Set(g,"Id",i); Set(g,"Name","笔组 "+i); Set(g,"Keys","");
            groups.Add(g);
        }
        for(int i=1;i<=1024;i++){
            int group=(i-1)%8+1;
            var tool=New("SaiTool");
            Set(tool,"Id",i);Set(tool,"TargetId",i);Set(tool,"GridIndex",(i-1)/8);
            Set(tool,"GroupId",group);Set(tool,"Group","笔组 "+group);
            Set(tool,"Kind","pencil");Set(tool,"Name","合成样笔 "+i);
            Set(tool,"Keys",i%20==0?"D":"");Set(tool,"Tip","");Set(tool,"Texture","");
            Set(tool,"Density",90);Set(tool,"Size",6.0+group);
            Set(tool,"Parameters",new Dictionary<string,string>{{"size",group.ToString()}});
            tools.Add(tool);brushes.Add(tool);((IList)Get(groups[group-1],"Tools")).Add(tool);
            var sw=T("UserSwatch");
            string dest=(string)sw.GetMethod("Destination",S).Invoke(null,new object[]{profile,tool});
            if(i<=8)templates[group-1]=dest;
            if(File.Exists(dest))continue;
            if(i<=8)sw.GetMethod("ImportBitmap",S).Invoke(null,new object[]{profile,tool,Sample(group)});
            else File.Copy(templates[group-1],dest);
        }
        T("ProfileSync").GetProperty("Current",S).SetValue(null,profile,null);
    }
    static void PsFixture(){
        // Set before window becomes visible. PsPageShown then does not start the
        // reader or its timer. Supply previously measured *synthetic* cache entries.
        Set(studio,"psActive",true);
        var all=Field<IList>("psAll");
        var templates=new string[8];
        for(int i=1;i<=20000;i++){
            var pen=New("PsPreset");
            Set(pen,"Index",i);Set(pen,"Key","test"+i);Set(pen,"Name","合成样笔 "+i);
            Set(pen,"Group","笔组 "+(1+i%100));
            Set(pen,"SampleId",null);
            Set(pen,"Search",T("StudioWindow").GetMethod("PsSearchText",S).Invoke(null,new object[]{pen}));
            all.Add(pen);
            if(i>36)continue;
            int slot=(i-1)%8;
            string path=(string)T("PsBridge").GetMethod("PreviewPath",S).Invoke(null,new object[]{pen});
            if(i<=8)templates[slot]=path;
            if(File.Exists(path))continue;
            if(i<=8){
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Sample(i)));
                using(var f=File.Create(path))png.Save(f);
            }else File.Copy(templates[slot],path);
        }
        var measured=T("PsBridge").GetMethod("Measured",S).Invoke(null,new object[]{all,CancellationToken.None});
        Set(studio,"psMeasured",measured);
        T("StudioWindow").GetMethod("PsPopulate",I).Invoke(studio,new object[]{0});
    }
    static void Fixture(){
        var utf8=new UTF8Encoding(false);
        File.WriteAllText("绘画软件.ini",ps?"photoshop\n":"sai2\n",utf8);
        File.WriteAllText("窗口设置.ini","page="+(ps?"psbrushes":"brushes")+"\ntheme=dark\nmotion=full\ncardView="+mode+"\n",utf8);
        if(!ps)SaiFixture();
        var store=New("ShortcutUsage",Path.GetFullPath("synthetic.tsv"),new Func<DateTime>(()=>new DateTime(2024,3,1)));
        studio=(Window)New("StudioWindow",store,new Func<bool>(()=>false));
        Set(Field<IDictionary>("sections")[ps?"psbrushes":"brushes"],"Refresh",null);
        if(ps)PsFixture();
        studio.ShowActivated=false;studio.Topmost=false;studio.ShowInTaskbar=false;
        studio.WindowStartupLocation=WindowStartupLocation.Manual;
        studio.WindowState=WindowState.Normal;studio.Width=1180;studio.Height=800;
        Rect screen=SystemParameters.WorkArea;
        studio.Left=screen.Right-56;studio.Top=screen.Bottom-46;
        if(offscreen){studio.Left=-25000;studio.Top=-25000;studio.Opacity=0;}
        studio.IsHitTestVisible=false;
        studio.PreviewGotKeyboardFocus+=delegate(object sender,KeyboardFocusChangedEventArgs e){e.Handled=true;};
        studio.Activated+=delegate{activated=true;};
        studio.Show();Pump(1200);
        bool enabled=(bool)T("SaitriWindow").GetProperty("MotionEnabled",S).GetValue(null,null);
        Check(enabled && !activated&&!studio.IsActive,"non-activating full motion host required");
        if(ps)Check(!Field<DispatcherTimer>("psTimer").IsEnabled,"PS observer should be disabled");
        scroll=Field<ScrollViewer>(ps?"psScroll":"customScroll");
        Check(scroll!=null&&scroll.IsVisible&&scroll.ScrollableHeight>0,"no gallery");
        if(mode!="standard")Check(Get(Field<object>("preferences"),"CardView").Equals(mode),"wrong view");
        Console.WriteLine("requested view="+mode+" offscreen="+offscreen);
        Console.WriteLine("case={0} run={1} version={2} tier={3} root={4}x{5} viewport={6:F0}x{7:F0} maxOffset={8:F0} wheelLines={9}",
            ps?"ps":"sai",run,FileVersionInfo.GetVersionInfo(lib.Location).ProductVersion,RenderCapability.Tier>>16,
            studio.ActualWidth,studio.ActualHeight,scroll.ViewportWidth,scroll.ViewportHeight,scroll.ScrollableHeight,SystemParameters.WheelScrollLines);
    }
    static bool Ready(out int loaded,out int visible){
        loaded=visible=0;
        var map=Field<IDictionary>(ps?"psVisible":"customPreviews");
        foreach(DictionaryEntry kv in map){
            var card=(FrameworkElement)(ps?Get(kv.Value,"Root"):kv.Key);
            if(!card.IsVisible||!card.IsArrangeValid)continue;
            double top=card.TranslatePoint(new Point(),scroll).Y;
            if(top>=scroll.ViewportHeight||top+card.ActualHeight<=0)continue;
            visible++;
            var img=(ps?Get(kv.Value,"Sample"):((Border)kv.Value).Child) as Image;
            if(img!=null&&img.Source!=null)loaded++;
        }
        return visible>0&&loaded==visible;
    }
    static string Stats(IEnumerable<double> sample){
        var x=sample.OrderBy(y=>y).ToArray();
        if(x.Length==0)return "n=0";
        return String.Format(Inv,"n={0} p50={1:F2} p95={2:F2} max={3:F2} >25={4} >50={5}",x.Length,
            x[(x.Length-1)/2],x[(int)Math.Ceiling(.95*x.Length)-1],x.Last(),x.Count(y=>y>25),x.Count(y=>y>50));
    }
    static void Measure(){
        int loaded,visible;
        Check(Ready(out loaded,out visible),"starting samples missing "+loaded+"/"+visible);
        int steps=ps?(mode=="compact"?16:25):48, delta=ps?-120:-360, period=32;
        int handled=0,events=0;
        double tFinal=0,lastMovement=0,settled=-1;
        var before=new List<double>();
        var frames=new List<double>();
        var dispatch=new List<double>();
        var delays=new List<double>();
        var pending=new Queue<double>();
        var changes=new List<double>();
        var entries=new List<string>{"kind,at_ms,value"};
        var clock=Stopwatch.StartNew();
        Func<double> now=()=>clock.Elapsed.TotalMilliseconds;
        TimeSpan previous=TimeSpan.MinValue;
        EventHandler rendered=delegate(object s,EventArgs e){
            var key=((RenderingEventArgs)e).RenderingTime;
            if(previous==key)return;
            previous=key;
            (events==0?before:frames).Add(now());
        };
        ScrollChangedEventHandler changed=delegate(object s,ScrollChangedEventArgs e){
            if(e.VerticalChange==0)return;
            double t=now();lastMovement=t;
            changes.Add(t);
            while(pending.Count>0)delays.Add(t-pending.Dequeue());
            entries.Add(String.Format(Inv,"offset,{0:F3},{1:F1}",t,scroll.VerticalOffset));
        };
        CompositionTarget.Rendering+=rendered;
        scroll.ScrollChanged+=changed;
        Pump(460);
        var ui=Dispatcher.CurrentDispatcher;
        var start=now()+25;
        var thread=new Thread(delegate(){
            for(int i=0;i<steps;i++){
                double deadline=start+i*period;
                while(now()<deadline)Thread.Sleep(1);
                double t=now();
                ui.BeginInvoke(DispatcherPriority.Input,new Action(delegate(){
                    double arrived=now();
                    dispatch.Add(arrived-t);pending.Enqueue(t);
                    var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){
                        RoutedEvent=UIElement.PreviewMouseWheelEvent};
                    scroll.RaiseEvent(wheel);
                    if(wheel.Handled)handled++;
                    events++;tFinal=t;
                    entries.Add(String.Format(Inv,"wheel,{0:F3},{1:F3}",t,arrived));
                }));
            }
        }){IsBackground=true};
        thread.Start();
        Pump(period*steps+50);
        do{
            Pump(8);
            if(events==steps&&lastMovement>tFinal&&!((bool)T("StudioWindow").GetProperty("IsScrolling",I).GetValue(studio,null))
                &&now()-lastMovement>18&&Ready(out loaded,out visible)){settled=now();break;}
        }while(now()-start<period*steps+2300);
        CompositionTarget.Rendering-=rendered;
        scroll.ScrollChanged-=changed;
        bool ready=Ready(out loaded,out visible);
        var dt=frames.Zip(frames.Skip(1),(a,b)=>new{ms=b-a,t=b}).Where(x=>x.t<=lastMovement+1).Select(x=>x.ms);
        Console.WriteLine("idle frames ms "+Stats(before.Zip(before.Skip(1),(a,b)=>b-a)));
        Console.WriteLine("scroll frames ms "+Stats(dt));
        Console.WriteLine("dispatch ms "+Stats(dispatch));
        Console.WriteLine("queued wheel to next scroll change ms "+Stats(delays));
        Console.WriteLine("wheel={0}/{1} scrolls={2} delta={3} offset={4:F0} settledAfterLastWheel={5:F1}ms ready={6}/{7} activated={8}",
            handled,steps,changes.Count,delta,scroll.VerticalOffset,settled<0?-1:settled-tFinal,loaded,visible,activated);
        entries.AddRange(frames.Select(t=>String.Format(Inv,"frame,{0:F3},",t)));
        File.WriteAllLines("trace-"+run+".csv",entries);
        Check(!activated&&ready&&settled>0&&handled==steps&&pending.Count==0&&scroll.VerticalOffset>0&&dt.Any(),"probe incomplete");
    }
    [STAThread] static int Main(string[] args){
        try{
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            Thread.CurrentThread.CurrentCulture=Inv;
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            ps=args[0]=="ps";run=args[1];mode=args.Length>2?args[2]:"standard";
            offscreen=args.Length>3&&args[3]=="offscreen";
            lib=Assembly.LoadFrom("SAITRI.exe");
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            Fixture();Measure();return 0;
        }catch(Exception ex){Console.WriteLine(ex.GetBaseException());return 1;}
        finally{if(studio!=null)studio.Close();}
    }
}
