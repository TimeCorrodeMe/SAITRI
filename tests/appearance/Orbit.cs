using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static partial class Orbit
{
    const BindingFlags I=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    const BindingFlags S=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static Assembly app;
    static Type T(string name){return app.GetType("AtriKeys."+name,true);}
    static object New(string type,params object[] args){return Activator.CreateInstance(T(type),I,null,args,null);}
    static object F(object obj,string key){return obj is Type?((Type)obj).GetField(key,S).GetValue(null):obj.GetType().GetField(key,I).GetValue(obj);}
    static object P(object obj,string key){return obj.GetType().GetProperty(key,I).GetValue(obj,null);}
    static void Set(object obj,string key,object value){obj.GetType().GetField(key,I).SetValue(obj,value);}
    static object Call(object obj,string key,params object[] args)
    {
        var fields=obj is Type?((Type)obj).GetMethods(S):obj.GetType().GetMethods(I);
        return fields.Single(x=>x.Name==key&&x.GetParameters().Length==args.Length).Invoke(obj is Type?null:obj,args);
    }
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static void Pump()
    {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Wait(Func<bool> ready,string message)
    {
        var limit=DateTime.UtcNow.AddSeconds(10);
        while(!ready()&&DateTime.UtcNow<limit){Pump();Thread.Sleep(8);}
        Check(ready(),message);
    }
    static void Capture(FrameworkElement root,string name,int width=440,int height=440,double scale=1)
    {
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)(width*scale),(int)(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(name+".png"))enc.Save(f);
    }
    static object Profile()
    {
        var profile=New("SaiProfile");
        var brush=(IList)F(profile,"Brushes");
        string path=Directory.CreateDirectory("Sample").FullName;
        T("SaiProfile").GetProperty("SettingsPath",I).SetValue(profile,path,null);
        var recipes=(IList)F(T("MeasuredBrush"),"Recipes");
        var studies=(IList)F(T("BrushStudy"),"All");
        int id=0;
        foreach(int n in new[]{14,15,16,18,19,20,21,26,27,28,29,13})
        {
            var pen=New("SaiTool");
            Set(pen,"Id",++id);Set(pen,"TargetId",id);Set(pen,"Density",86);
            Set(pen,"Name",F(studies[n],"Name"));
            Set(pen,"Group",n>=25?"基础练习":"角色插画");
            Set(pen,"Tip","");Set(pen,"Texture","");
            Set(pen,"Kind",F(recipes[n],"Kind"));
            Set(pen,"Size",(int)F(recipes[n],"Diameter")/10.0);
            Set(pen,"Parameters",new Dictionary<string,string>((Dictionary<string,string>)F(recipes[n],"controls")));
            brush.Add(pen);
        }
        var tools=(IList)F(profile,"Tools");
        foreach(var p in brush)tools.Add(p);
        var eraser=New("SaiTool");
        Set(eraser,"Kind","eraser");Set(eraser,"Id",851);Set(eraser,"TargetId",851);
        Set(eraser,"Name","测试橡皮");Set(eraser,"Group","普通图层");tools.Add(eraser);
        Set(brush[11],"Name","浅色调子叠加与细节修饰超长测试");
        return profile;
    }

    static void Gallery(object catalog)
    {
        var settings=New("OrbitPlan");
        Set(settings,"Name","角色插画");
        Call(settings,"Assign",0,F(((IList)F(catalog,"All"))[0],"Id"));
        foreach(bool dark in new[]{true,false})
        {
            Call(T("SaitriWindow"),"SetPalette",dark);
            var wheel=(FrameworkElement)New("OrbitWheel");
            foreach(int count in new[]{8,6,4})
            {
                Set(settings,"Count",count);
                Call(wheel,"Bind",catalog,settings,false,false);
                Wait(()=>(int)P(wheel,"Loading")==0,"Load samples");
                Call(wheel,"Indicate",1);
                string label=(dark?"dark-":"light-")+count;
                Capture(wheel,label,440,440,1.5);
                if(count==8)Capture(wheel,label+"-normal");
                Call(wheel,"Turn",-1);
                Wait(()=>(int)P(wheel,"Loading")==0,"Turn pages");
                if(count==8){Call(wheel,"Indicate",3);Capture(wheel,label+"-last");}
            }
            Call(wheel,"Release");
        }
    }

    static void Tablet(object catalog)
    {
        var plan=New("OrbitPlan");
        var zero=new Vector(0,0);
        Func<object,Vector,bool,int,string> act=(press,d,up,t)=>Call(press,"Sample",d,up,t).ToString();
        Func<bool,object> pick=side=>New("OrbitPress",plan,side,220,0);
        Check(act(pick(false),zero,false,0)=="Ring","legacy opens immediately");
        Check(act(pick(true),new Vector(3,-8),true,219)=="Previous","tap tolerates tremor");
        Check(act(pick(true),zero,true,220)=="Ring","no tap at long press boundary");
        Check(act(pick(true),new Vector(15,0),false,23)=="Ring","early drag opens normal ring without flick");
        Set(plan,"Flick",true);
        Check(act(pick(false),zero,true,24)=="Cancel","dedicated side key does not replace normal tap");
        Check(act(pick(true),zero,true,24)=="Previous","quick side tap");
        var shortMove=pick(true);
        Check(act(shortMove,new Vector(18,10),false,46)=="Waiting"&&act(shortMove,zero,true,63)=="Cancel","short aborted stroke is not a tap");
        var fast=pick(true);
        Check(act(fast,new Vector(180,-180),false,61)=="Flick"&&(int)P(fast,"Direction")==1,"diagonal flick beyond outer rim");
        Check(act(fast,new Vector(-48,0),false,140)=="Flick"&&(int)P(fast,"Direction")==6,"correct before release");
        Check(act(fast,new Vector(-36,0),false,322)=="Flick"&&(int)P(fast,"Direction")==6,"keep the direction across the deadline");
        Check(act(fast,zero,true,360)=="Flick"&&(int)P(fast,"Direction")==-1,"return to origin cancels instead of tapping");
        var held=pick(true);
        Check(act(held,zero,false,220)=="Ring"&&act(held,new Vector(0,-77),true,308)=="Ring","held palette uses standard hit testing");
        var wrap=New("OrbitPress",plan,true,160,Int32.MaxValue-50);
        Check(act(wrap,zero,true,Int32.MinValue+21)=="Previous"&&(int)P(wrap,"Elapsed")==72,"tick counter wrap");
        var origin=new Point(220,220);
        foreach(bool left in new[]{false,true})
        foreach(int n in new[]{4,6,8})
        foreach(int z in new[]{-1,0,1})
        {
            Set(plan,"Count",n);Set(plan,"Left",left);Set(plan,"Zone",z);Set(plan,"RingSize",-z);
            for(int start=0;start<n;start++)
            {
                Set(plan,"Start",start);
                var normal=(IList)Call(catalog,"Order",plan);
                var home=(IList)Call(catalog,"Home",plan);
                Check(home.Count==n&&home.Cast<object>().SequenceEqual(normal.Cast<object>().Take(n)),"flick and wheel use identical first page");
                var layout=New("OrbitLayout",plan);
                Check((double)F(layout,"Zone")==82+12*z&&(double)F(layout,"FlickDistance")==40+12*z,"sensitivity");
                Check((int)Call(layout,"Hit",new Point(220,220-81-z*12),origin,-1)==-1,"cancel zone matches geometry");
                for(int i=0;i<n;i++)
                {
                    double angle=(i+start)*360.0/n*(left?-1:1);
                    var pt=(Point)Call(layout,"PointAt",angle,142.0);
                    Check((int)Call(layout,"Hit",pt,origin,-1)==i,"handed hit");
                    foreach(double radius in new[]{41.0+12*z,680.0})
                    {
                        var stroke=pick(true);
                        var target=(Point)Call(layout,"PointAt",angle,radius);
                        Check(act(stroke,target-origin,true,55)=="Flick"&&(int)P(stroke,"Direction")==i,"handed flick matches rotation");
                    }
                }
                Call(plan,"Rotate");
                var rotated=New("OrbitLayout",plan);
                Check(Math.Abs(Math.IEEERemainder((double)Call(rotated,"Angle",0)-(double)Call(layout,"Angle",0)-360.0/n,360.0))<.0001,"rotation always clockwise");
            }
        }
        foreach(double dpi in new[]{1.0,1.25,1.5,2.0})
        foreach(int size in new[]{-1,0,1})
        foreach(var area in new[]{new Rect(-1920,-120,1920,1080),new Rect(0,0,1440,900),new Rect(4,2,320,368)})
        {
            Set(plan,"RingSize",size);
            var layout=New("OrbitLayout",plan);
            foreach(var corner in new[]{area.TopLeft,area.TopRight,area.BottomLeft,area.BottomRight})
            {
                var fit=(Rect)Call(layout,"Fit",area,corner,dpi);
                Check(area.Contains(fit)&&fit.Width==Math.Min(Math.Round((440+72*size)*dpi),Math.Min(area.Width,area.Height)),"fit size and DPI");
                var swipe=pick(false);
                double unit=fit.Width/440;
                Check(act(swipe,new Vector((corner.X==area.Left?62:-62)*unit,0)/unit,true,15)=="Flick","clamped edges still use pointer origin");
            }
        }
        var json=Path.GetFullPath("legacy-orbit.json");
        File.WriteAllText(json,"{\"Open\":196640,\"Previous\":0,\"Libraries\":[{\"Scope\":\"old\",\"Plans\":[{\"Name\":\"线稿\",\"Count\":6}]}]}");
        var book=New("OrbitBook",json,false);
        var legacy=Call(book,"CurrentPlan","old");
        Check(!(bool)F(legacy,"Left")&&!(bool)F(legacy,"Flick")&&(int)F(legacy,"Count")==6&&
            (int)P(book,"HoldMs")==220&&(int)P(book,"SideKey")==0,"existing workspaces remain unchanged");
        var draft=Call(book,"Draft","new");
        ((IList)F(draft,"Plans"))[0]=plan;
        foreach(int bad in new[]{0x71,0x72,0x7b,0x30020,65,0x300c0,-2})
            Check(!(bool)Call(book,"SaveControls",draft,0x71,0x72,bad,160),"reject invalid and conflicting side keys");
        Check(!(bool)Call(book,"SaveControls",draft,0,0,-1,220),"no follow without opener");
        Check((bool)Call(book,"SaveControls",draft,0x71,0x72,-1,300)&&(int)P(book,"SideKey")==0x71,"follow main binding");
        Check((bool)Call(book,"SaveControls",draft,0x71,0x72,0x7c,160),"driver F13 binding");
        var copy=New("OrbitBook",json,false);
        var settings=Call(copy,"CurrentPlan","new");
        Check((int)P(copy,"SideKey")==0x7c&&(int)P(copy,"HoldMs")==160&&((string)Call(copy,"Conflict",0x7c)).Contains("笔侧键")&&
            (bool)F(settings,"Left")&&(bool)F(settings,"Flick")&&(int)F(settings,"RingSize")==1&&(int)F(settings,"Zone")==1,"persist side settings");
        Check((int)F(Call(copy,"CurrentPlan","old"),"Count")==6,"preserve other layouts");
        var cue=(FrameworkElement)New("OrbitCue");
        var arrow=New("OrbitLayout",plan);
        var pen=((IList)F(catalog,"All"))[0];
        Call(cue,"Reveal");Call(cue,"PointTo",arrow,2,pen,false);Capture(cue,"flick-cue",202,62,2);
        Call(cue,"PointTo",null,-1,pen,true);Capture(cue,"tap-cue",202,62,2);
        Check(!cue.IsHitTestVisible&&((TextBlock)F(cue,"hint")).Text.Contains("上一支"),"pass-through confirmation");
    }

    static void Geometry()
    {
        var origin=new Point(220,220);
        foreach(int n in new[]{4,6,8})
        for(int offset=0;offset<n;offset++)
        {
            object layout=New("OrbitLayout",n,offset);
            for(int i=0;i<n;i++)
            {
                double angle=(double)Call(layout,"Angle",i);
                foreach(double r in new[]{89.0,142.0,197.0})
                foreach(double step in new[]{-.44,0,.44})
                {
                    var point=(Point)Call(layout,"PointAt",angle+360*step/n,r);
                    Check((int)Call(layout,"Hit",point,origin,-1)==i,"sector and rotation");
                    Check((int)Call(layout,"Hit",point,point,i)==-1,"clamped anchor cancels");
                }
                Point boundary=(Point)Call(layout,"PointAt",angle+180.0/n+1,122.0);
                Check((int)Call(layout,"Hit",boundary,origin,i)==i,"stable at boundary");
            }
            foreach(double r in new[]{0,19,77,218,340})
                Check((int)Call(layout,"Hit",new Point(220+r,220),origin,2)==-1,"dead zone or outside");
        }
        foreach(var area in new[]{new Rect(-2560,-320,2560,1390),new Rect(0,0,800,530),new Rect(1120,-900,1440,900)})
        foreach(double dpi in new[]{1,1.25,1.5,1.75,2,2.5})
        foreach(var p in new[]{area.TopLeft,area.BottomRight,area.BottomLeft,area.TopRight,
            new Point(area.Left+area.Width/2,area.Top+area.Height/2)})
        {
            var rect=(Rect)Call(T("OrbitLayout"),"Bounds",area,p,dpi);
            Check(area.Contains(rect)&&rect.Width==rect.Height&&rect.Contains(p),"monitor fitting");
        }
        object gesture=New("OrbitGesture",0x30020);
        Check(Call(gesture,"Step",3,true,true,0x30000,false,1000).ToString()=="Hold","fully pressed");
        Check(Call(gesture,"Step",1,true,true,0x10000,false,1030).ToString()=="Hold","first modifier up");
        Check(Call(gesture,"Step",5,true,false,0,false,1060).ToString()=="Commit"&&(int)P(gesture,"Locked")==1,
            "freeze on first release");
        Func<int,bool,bool,int,bool,string> action=(slot,active,held,mods,cancel)=>
            Call(New("OrbitGesture",0x30020),"Step",slot,active,held,mods,cancel,1300).ToString();
        Check(action(-1,true,false,0,false)=="Cancel"&&action(0,false,false,0,false)=="Cancel"&&
            action(3,true,true,0x30000,true)=="Cancel"&&action(3,true,false,0x40000,false)=="Cancel","cancel cases");
        Check(action(5,true,false,0,false)=="Commit","instant flick");
        Check(Call(gesture,"Step",2,true,false,0,false,4210).ToString()=="Cancel","timeout");
    }

    static void Positions(object catalog)
    {
        var plan=New("OrbitPlan");
        var all=(IList)F(catalog,"All");
        var first=F(all[0],"Id");var last=F(all[11],"Id");
        Call(plan,"Assign",0,last);Call(plan,"Assign",5,first);
        Call(plan,"Assign",3,"missing");
        IList list=(IList)Call(catalog,"Order",plan);
        Check(list[0]==all[11]&&list[5]==all[0]&&list[3]==null,"pinning, no substitution");
        Check(list.Cast<object>().Where(b=>b!=null).Distinct().Count()==all.Count,"no duplicate fillers");
        Call(plan,"Assign",5,last);
        list=(IList)Call(catalog,"Order",plan);
        Check(list[5]==all[11]&&list[0]==all[0],"swap assigned");
        Set(plan,"Source","favorite");
        list=(IList)Call(catalog,"Order",plan);
        Check(list.Cast<object>().Count(x=>x!=null)==2,"pins independent from filter");
        var file=Path.GetFullPath("work.json");
        var book=New("OrbitBook",file,false);
        var draft=Call(book,"Draft","one");
        ((IList)F(draft,"Plans")).Add(plan);
        Set(draft,"Active",1);
        Check(!(bool)Call(book,"Save",draft,0x30020,0),"prevent duplicate titles");
        Set(plan,"Name","上色");
        Check((bool)Call(book,"Save",draft,0x30020,0x71),"scheme save");
        var copy=New("OrbitBook",file,false);
        Check((string)F(Call(copy,"CurrentPlan","one"),"Name")=="上色"&&
            (string)F(Call(copy,"CurrentPlan","other"),"Name")=="常用","scheme isolation");
        Check((int)P(copy,"Previous")==0x71&&(int)P(copy,"Open")==0x30020,"chord restore");
        Check(!(bool)Call(copy,"Save",draft,0x71,0x71),"reservation");
        File.WriteAllText(file,"{broken");
        var broken=New("OrbitBook",file,false);
        Check(!(bool)Call(broken,"Save",draft,0x30020,0)&&File.ReadAllText(file)=="{broken","leave unreadable data intact");
    }

    static T Find<T>(DependencyObject root,string name) where T:FrameworkElement
    {
        var x=root as T;
        if(x!=null&&System.Windows.Automation.AutomationProperties.GetName(x)==name)return x;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var item=Find<T>(VisualTreeHelper.GetChild(root,i),name);
            if(item!=null)return item;
        }
        return null;
    }
    static void Click(DependencyObject root,string name)
    {
        var b=Find<Button>(root,name);
        Check(b!=null&&b.IsEnabled,"Missing action "+name);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));Pump();
    }
    static void PenEditor(Window studio,FrameworkElement editor,Action<string,int,int> shot)
    {
        object wheel=F(editor,"wheel");
        Action<string> choose=name=>{editor.UpdateLayout();Click(editor,name);editor.UpdateLayout();};
        var center=new Point(220,220);
        Func<int,int,bool> begin=(key,now)=>(bool)Call(editor,"BeginTrial",center,key,now);
        Action<int,int,bool,int> sample=(x,y,up,t)=>Call(editor,"SampleTrial",new Point(220+x,220+y),up,t);
        Func<string> message=()=>((TextBlock)F(editor,"message")).Text;
        choose("笔侧键与划选");
        shot("pen-off",1180,800);
        Check((bool)F(editor,"tablet")&&!(bool)F(editor,"dirty"),"switching tabs is not a change");
        choose("设置指引");
        Check(F(editor,"guide")!=null&&begin(0,50),"practice while reading onboarding steps");
        sample(0,0,false,172);
        var guide=F(editor,"guide");
        Check(((TextBlock)F(guide,"title")).Text.Contains("122 ms"),"hold time on guide");
        sample(0,0,true,188);
        Check(((TextBlock)F(guide,"detail")).Text.Contains("上一支"),"simulation tagged on guide");
        Check(begin(0,190),"start input before focus loss in guide");
        Call(editor,"EndTrial");
        Check(((TextBlock)F(guide,"title")).Text.Contains("取消")&&((ScaleTransform)F(guide,"amount")).ScaleX==0,
            "loss of focus resets input monitor");
        choose("返回设置");Check(F(editor,"guide")==null&&!(bool)F(editor,"dirty"),"guide leaves controls intact");
        foreach(string label in new[]{"演示轻按","演示长按","演示快划"})
        {
            choose(label);
            Check((int)F(editor,"demoKind")==-1&&!(bool)P(wheel,"Training")&&!(bool)F(editor,"dirty")&&
                !((DispatcherTimer)F(editor,"trainingTimer")).IsEnabled,"reduced motion leaves a static explanation");
        }
        var prefs=F(T("StudioPreferences"),"Current");
        Set(prefs,"Motion","full");
        foreach(int kind in new[]{0,1,2})
        {
            Call(editor,"PlayGesture",kind);
            var timer=(DispatcherTimer)F(editor,"trainingTimer");
            Check(timer.IsEnabled&&((FrameworkElement)F(editor,"trace")).IsHitTestVisible==false,"demonstration starts locally");
            timer.Stop();
            Call(editor,"DemoFrame",.27);
            Check((bool)P(wheel,"Training")&&(int)F(editor,"activeBadge")==kind,"preview shows active badge");
            Call(editor,"DemoFrame",.66);
            if(kind==2)shot("pen-demo",1180,800);
            var hub=(Canvas)F(wheel,"hub");
            Check(kind==0?hub.Children[2].Opacity>0:hub.Children[2].Opacity==0,"tap restores text before trace ends");
            Check(!hub.Children[2].IsHitTestVisible&&!((Button)F(wheel,"Next")).IsHitTestVisible,"demo never pages under trace");
            Call(editor,"DemoFrame",1.0);
            Check(hub.Children[2].Opacity==1&&((Button)F(wheel,"Next")).IsHitTestVisible,"restore hub after demo");
            Check(!(bool)P(wheel,"Training")&&F(editor,"examplePress")==null&&
                VisualTreeHelper.GetParent((FrameworkElement)F(editor,"trace"))==null,"demo releases temporary visual");
        }
        choose("演示手势");
        Call(editor,"Handle",System.Windows.Input.Key.Escape,System.Windows.Input.ModifierKeys.None);
        Check((int)F(editor,"demoKind")==-1&&!((DispatcherTimer)F(editor,"trainingTimer")).IsEnabled,"stop animation on escape");
        Set(prefs,"Motion","reduced");
        choose("沿用呼出键");
        Check((int)F(editor,"sideKey")==-1&&begin(0x30020,0),"use existing chord");
        sample(5,1,true,110);
        Check(message().Contains("上一支")&&message().Contains("110 ms"),"tap rehearsal");
        choose("快速划选 开");choose("长按时长 160");
        choose("录入笔侧键");
        Call(editor,"Handle",System.Windows.Input.Key.F12,System.Windows.Input.ModifierKeys.None);
        Check((int)F(editor,"sideKey")==-1&&F(editor,"recorder")!=null,"reject reserved F12");
        Call(editor,"Handle",System.Windows.Input.Key.F13,System.Windows.Input.ModifierKeys.None);
        Check((int)F(editor,"sideKey")==0x7c&&F(editor,"recorder")==null,"independent side keyboard mapping");
        Check((bool)Call(editor,"Handle",System.Windows.Input.Key.F13,System.Windows.Input.ModifierKeys.None)
            &&(bool)Call(editor,"TrialRepeat",System.Windows.Input.Key.F13),"mapped key enters editor rehearsal");
        Check((bool)Call(editor,"TrialUp",System.Windows.Input.Key.F13)&&F(editor,"trial")==null&&message().Contains("上一支"),
            "key-up completes local tap");
        Check(!(bool)Call(editor,"Handle",System.Windows.Input.Key.F14,System.Windows.Input.ModifierKeys.None),"unrelated key not intercepted");
        choose("设置指引");
        Check(begin(0x7c,10),"practice dedicated key in guide");
        sample(0,0,true,26);
        Check(((TextBlock)F(F(editor,"guide"),"detail")).Text.Contains("瞬时按键"),"quick pulse warns about driver");
        Check(begin(0x7c,200),"check held driver binding");
        sample(0,0,false,390);
        Check(((TextBlock)F(F(editor,"guide"),"detail")).Text.Contains("长按"),"hold recognized in guide");
        sample(140,0,true,446);
        shot("pen-guide",1180,800);
        Check(((TextBlock)F(F(editor,"guide"),"detail")).Text.Contains("长按"),"guide reports positive selection");
        Call(editor,"Handle",System.Windows.Input.Key.Escape,System.Windows.Input.ModifierKeys.None);
        Check(F(editor,"guide")==null&&(bool)F(editor,"tablet"),"escape only closes guide");
        choose("固定首页方向");
        Check(((string[])F(P(editor,"Plan"),"Pins")).Take(8).All(p=>p!=null),"pin displayed page");
        choose("调整位置");
        Check(!(bool)F(editor,"tablet")&&(bool)F(editor,"dirty"),"adjust fully pinned layout without discarding changes");
        choose("笔侧键与划选");
        Check(begin(0,200),"simulate with pen tip");
        sample(520,-540,true,271);
        Check(message().Contains("快划")&&message().Contains("71 ms")&&(int)P(wheel,"Selected")==1,"flick without menu");
        shot("pen-dark",1180,800);
        Check(begin(0,300),"hold to inspect");
        sample(0,0,false,490);sample(142,0,true,550);
        Check(message().Contains("长按")&&(int)P(wheel,"Selected")==2,"long hold");
        Check(begin(0,610),"return stroke");
        sample(132,0,false,636);sample(0,1,true,691);
        Check(message().Contains("取消")&&!message().Contains("上一支"),"retract cancels");
        Check(begin(0,900),"cancel with Escape");
        Call(editor,"Handle",System.Windows.Input.Key.Escape,System.Windows.Input.ModifierKeys.None);
        Check(F(editor,"trial")==null&&!(bool)P(wheel,"Training")&&!((DispatcherTimer)F(editor,"trainingTimer")).IsEnabled,"leave no training timer");
        choose("惯用手 左手");choose("取消区 大");choose("选笔环大小 小");
        Check(begin(0,1100),"left-hand gesture");sample(89,-90,true,1188);
        Check((int)P(wheel,"Selected")==7,"left-hand clockwise visual mapping");
        Call(studio,"ChooseTheme","light");
        shot("pen-left",920,660);
        shot("pen-small",760,520);
        var scroll=(ScrollViewer)F(editor,"scroll");scroll.ScrollToBottom();Pump();
        shot("pen-controls",760,520);
        choose("长按时长 300");choose("选笔环大小 大");choose("取消区 小");
        Check((int)F(editor,"holdMs")==300&&(int)F(P(editor,"Plan"),"RingSize")==1,"timing and size");
        shot("pen-large",1280,860);
        choose("停用笔侧键");
        Check((int)F(editor,"sideKey")==0,"disable side binding");
        choose("还原更改");
        Check(!(bool)F(editor,"dirty")&&!(bool)F(P(editor,"Plan"),"Flick")&&!(bool)F(P(editor,"Plan"),"Left")&&
            (int)F(editor,"holdMs")==220&&(int)F(editor,"sideKey")==0,"restore old plan and shortcuts");
        choose("布局与键位");
        Check(!(bool)F(editor,"tablet"),"return to layout");
    }

    static void Editor(object profile)
    {
        ((IList)F(T("ProfileSync"),"Candidates")).Add(profile);
        var studio=(Window)New("StudioWindow",New("ShortcutUsage"),new Func<bool>(()=>true));
        Call(studio,"Navigate","orbit");
        var root=(FrameworkElement)studio.Content;
        var editor=(FrameworkElement)F(studio,"orbitPage");
        var wheel=F(editor,"wheel");
        Action ready=()=>Wait(()=>(int)P(wheel,"Loading")==0,"editor load");
        Action<string,int,int> shot=(path,w,h)=>{
            ready();
            Call(studio,"FitWorkArea",(double)w,(double)h);
            root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();Pump();
            Capture(root,path,w,h);
        };
        ready();
        Call(wheel,"Indicate",2);shot("studio-dark",1180,800);
        PenEditor(studio,editor,shot);
        StrokeEditor(editor,shot);
        Call(studio,"ChooseTheme","light");
        Call(wheel,"Indicate",1);shot("studio-light",920,660);
        shot("studio-small",760,520);
        Check(!(bool)Call(wheel,"StartPractice",new Point(32,7)),"practice starts only at hub");
        Check((bool)Call(wheel,"StartPractice",new Point(220,220)),"practice starts at hub");
        Check((bool)Call(wheel,"EndPractice",2,false)&&!(bool)F(editor,"dirty")&&
            ((TextBlock)F(editor,"message")).Text.Contains("试选"),"practice does not save");
        Call(wheel,"StartPractice",new Point(220,220));
        Check((bool)Call(editor,"Handle",System.Windows.Input.Key.Escape,System.Windows.Input.ModifierKeys.None)
            &&!(bool)F(wheel,"practicing"),"practice escape");
        var top=Call(wheel,"Item",0);var east=Call(wheel,"Item",2);
        Check((bool)Call(wheel,"BeginMove",0,new Point(220,78)),"pen drag starts");
        Call(wheel,"MoveTo",new Point(362,220));
        shot("studio-drag",1180,800);
        var carry=(Border)F(wheel,"carry");
        Check(carry.Visibility==Visibility.Visible&&!carry.IsHitTestVisible&&((Border)F(wheel,"carryMark")).OpacityMask!=null&&
            ((TextBlock)F(wheel,"carryName")).Text==(string)F(top,"Name"),"drag shows the source name and its sample");
        Call(wheel,"MoveTo",new Point(460,320));
        Check(carry.Visibility==Visibility.Hidden,"hide drag preview outside wheel");
        Call(wheel,"MoveTo",new Point(362,220));
        Check((bool)Call(wheel,"CancelEdit")&&top==Call(wheel,"Item",0)&&!(bool)F(editor,"dirty"),"cancel drag retains order");
        Check(carry.Visibility==Visibility.Hidden&&((Border)F(wheel,"carryMark")).OpacityMask==null,"cancel releases drag sample");
        Call(wheel,"BeginMove",0,new Point(220,78));Call(wheel,"MoveTo",new Point(362,220));
        Call(wheel,"EndMove",2,false);
        Check(carry.Visibility==Visibility.Hidden,"hide drag after exchange");
        Check(top==Call(wheel,"Item",2)&&east==Call(wheel,"Item",0)&&(bool)F(editor,"dirty"),"drag swaps and pins");
        shot("studio-pinned",1180,800);
        Click(editor,"还原更改");
        var groupPlan=New("OrbitPlan");
        Set(groupPlan,"Source","group:基础练习");
        var filtered=(IList)Call(F(editor,"catalog"),"Order",groupPlan);
        Check(filtered.Cast<object>().Count(t=>t!=null)==4&&filtered.Cast<object>().Where(t=>t!=null).All(
            t=>(string)F(t,"Group")=="基础练习"),"direct SAI2 tool groups");
        Click(editor,"每页 6 支");
        Check((int)P(wheel,"Count")==6,"six-position editor");
        var current=Call(wheel,"Item",0);
        Click(editor,"顺时针旋转一格");
        Check(current==Call(wheel,"Item",0)&&(int)Call(wheel,"Hit",new Point(343,149),new Point(220,220))==0,
            "rotated hit region and upright sample");
        for(int i=0;i<6;i++)Click(editor,"顺时针旋转一格");
        Check(current==Call(wheel,"Item",0)&&(int)Call(wheel,"Hit",new Point(343,149),new Point(220,220))==0,
            "full rotation returns to same point");
        Call(editor,"ShowPins",1);
        var search=Find<TextBox>(editor,"查找要固定的画笔");
        foreach(string query in new[]{"眼","笔","高光","插画","水","轮廓",""})search.Text=query;
        Wait(()=>F(editor,"thumbnails")==null,"current query presents latest thumbnails");
        shot("studio-slot",1180,800);
        Click(editor,"固定当前画笔");
        Click(editor,"新建工作方案");
        Find<TextBox>(editor,"工作方案名称").Text="上色";
        Click(editor,"创建方案");
        Click(editor,"录入上一支");
        Call(editor,"Handle",System.Windows.Input.Key.F7,System.Windows.Input.ModifierKeys.Control);
        shot("studio-save",1180,800);
        Click(editor,"保存并应用");
        var book=F(editor,"book");
        string scope=(string)P(profile,"SettingsPath");
        var plan=Call(book,"CurrentPlan",scope);
        Check((int)F(plan,"Count")==6&&(int)F(plan,"Start")==1&&((string[])F(plan,"Pins"))[1]!=null&&
            (string)F(plan,"Name")=="上色"&&(int)P(book,"Previous")==0x10076,"saved settings from controls");
        Click(editor,"每页 4 支");
        Click(editor,"还原更改");
        Check((int)P(wheel,"Count")==6,"revert changes");
        Call(studio,"Navigate","settings");
        shot("studio-settings",1180,800);
        Click(root,"设置环形选笔");
        Check(F(studio,"orbitPage")==editor,"settings links to picker");
        Call(editor,"Leave");
    }

    static void Photoshop()
    {
        var list=New("PsLibrary");
        var pens=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("PsPreset")));
        Set(list,"Items",pens);Set(list,"Online",true);
        for(int i=0;i<5040;i++)
        {
            var pen=New("PsPreset");
            Set(pen,"Name",i<2?"同名预设":"画笔 "+i);
            Set(pen,"Group","组 "+(i/10));
            Set(pen,"Key",i<2?"same":i.ToString());Set(pen,"Tool","paintbrushTool");
            Set(pen,"Size",i%96+8.0);Set(pen,"Hardness",i%7*15.0);
            Set(pen,"PreviewFile",Path.GetFullPath(i==5?"light-8-normal.png":"absent.png"));
            pens.Add(pen);
        }
        var tips=Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),T("PsCatalog+Tip")));
        var shelf=New("PsShelf");
        var ps=New("PsOrbit",list,tips,shelf);
        Check(!(bool)Call(shelf,"Record",pens[0]),"ambiguous identity");
        Check((bool)Call(shelf,"Record",pens[9])&&(bool)Call(shelf,"Record",pens[7]),"ps history");
        Check((bool)Call(shelf,"ToggleFavorite",pens[8]),"ps favorite");
        var catalog=P(ps,"Catalog");
        var all=(IList)F(catalog,"All");
        Check(F(all[0],"Id")==null&&F(all[1],"Id")==null,"duplicate pin disabled");
        Check(P(catalog,"Previous")==all[9],"previous follows confirmed history");
        var erasers=(IList)F(catalog,"Erasers");
        Check(erasers.Count==1&&(string)F(erasers[0],"Id")=="native:eraser"&&all.Count==pens.Count,
            "native Photoshop eraser outside preset numbering");
        var plan=New("OrbitPlan");
        var order=(IList)Call(catalog,"Order",plan);
        Check(order.Count==pens.Count&&all[8]==order[0]&&all[7]==order[1]&&all[9]==order[2],"ps favorite order");
        Check((bool)Call(shelf,"Record",pens[9])&&(bool)Call(shelf,"ToggleFavorite",pens[8]),"change shelf without reloading presets");
        Check(P(ps,"Catalog")==catalog&&P(catalog,"Previous")==all[7]&&!(bool)F(all[8],"Favorite"),"refresh history and removed pin in cached catalog");
        Check((bool)Call(shelf,"Record",pens[7])&&(bool)Call(shelf,"ToggleFavorite",pens[8]),"restore history and pin");
        Check(P(ps,"Catalog")==catalog&&F(catalog,"All")==all&&P(catalog,"Previous")==all[9]&&(bool)F(all[8],"Favorite"),"no new catalog on tap");
        for(int k=0;k<24;k++)
        {
            var picks=(IList)Call(P(ps,"Catalog"),"Home",plan);
            Check(picks.Count==8&&picks.Cast<object>().SequenceEqual(order.Cast<object>().Take(8)),"fast path matches visible petals");
        }
        Check(!(bool)Call(T("PsBridge"),"IsCurrent",list,0u)&&!(bool)Call(T("PsBridge"),"IsCurrent",list,14u),"missing foreground or offline metadata never treated as live");
        var bound=New("PsLibrary");
        Set(bound,"Items",pens);
        Call(T("PsBridge"),"Merge",bound,"OK|catalog\n画笔 2|画笔 3\n",14);
        Check((bool)Call(T("PsBridge"),"IsCurrent",bound,14u)&&!(bool)Call(T("PsBridge"),"IsCurrent",bound,15u),
            "cached library must belong to the current canvas process");
        Call(plan,"Assign",1,F(all[18],"Id"));Set(plan,"Source","set:组 503");
        order=(IList)Call(catalog,"Order",plan);
        Check(order.Count==11&&all[5030]==order[0]&&all[18]==order[1],"group with external pin");
        var wheel=(FrameworkElement)New("OrbitWheel");
        Set(plan,"Source","");
        Call(wheel,"Bind",catalog,plan,false,false);
        for(int i=0;i<60;i++)Call(wheel,"Turn",1);
        Wait(()=>(int)P(wheel,"Loading")==0,"PS fast page cancel");
        Check((int)P(wheel,"Page")==60&&F(Call(wheel,"Item",2),"Ps")==pens[482],"correct after 60 turns");
        Check(!(bool)Call(wheel,"StartPractice",new Point(220,220)),"no practice during live pick");
        Set(plan,"Source","set:组 0");Call(plan,"Assign",1,null);
        Call(wheel,"Bind",catalog,plan,true,false);
        Wait(()=>(int)P(wheel,"Loading")==0,"ps samples");
        var tiles=(IList)F(wheel,"tiles");
        Check((string)F(P(tiles[0],"Sample"),"Source")=="参数模拟"&&F(P(tiles[0],"Sample"),"Mask")!=null,"ps simulated stroke");
        Check((string)F(P(tiles[5],"Sample"),"Source")=="PS 实测","ps recorded sample");
        Capture(wheel,"ps-wheel");
        Call(wheel,"Release");
        Set(plan,"Count",4);Set(plan,"Source","");
        Call(wheel,"Bind",catalog,plan,true,false);
        Call(wheel,"Turn",-1);
        Wait(()=>(int)P(wheel,"Loading")==0,"last of 1260 pages");
        Call(wheel,"Indicate",3);
        Capture(wheel,"ps-last-page");
        var counter=(TextBlock)F(wheel,"pageText");
        Check(counter.Text=="1260 / 1260"&&counter.ActualWidth>=counter.DesiredSize.Width,"complete page counter in large library");
        Call(wheel,"Release");
        T("PsOrbit").GetField("Loaded",S).SetValue(null,ps);
        var apps=(IList)F(T("DrawingApps"),"All");
        Check((bool)Call(T("DrawingApps"),"Select",apps[1],null),"switch to Photoshop");
        var studio=(Window)New("StudioWindow",New("ShortcutUsage"),new Func<bool>(()=>true));
        Call(studio,"Navigate","orbit");
        var root=(FrameworkElement)studio.Content;
        var editor=(FrameworkElement)F(studio,"orbitPage");
        var preview=F(editor,"wheel");
        Wait(()=>(int)P(preview,"Loading")==0,"ps editor load");
        Call(studio,"FitWorkArea",1160.0,760.0);
        Capture(root,"studio-ps",1160,760);
        Click(editor,"选择画笔来源");
        Find<TextBox>(editor,"筛选项目").Text="组 503";Pump();
        Click(editor,"分组 · 组 503");
        Click(editor,"保存并应用");
        Check((string)F(Call(F(editor,"book"),"CurrentPlan","photoshop"),"Source")=="set:组 503","ps scheme saved");
        Check((int)P(F(editor,"book"),"Open")==0x20051,"ps trigger");
        editor.UpdateLayout();Click(editor,"笔侧键与划选");editor.UpdateLayout();Click(editor,"沿用呼出键");
        editor.UpdateLayout();Click(editor,"快速划选 开");editor.UpdateLayout();Click(editor,"惯用手 左手");
        editor.UpdateLayout();Click(editor,"保存并应用");
        var psKeys=F(editor,"book");
        var saved=Call(psKeys,"CurrentPlan","photoshop");
        Check((int)P(psKeys,"SideKey")==0x20051&&(bool)F(saved,"Flick")&&(bool)F(saved,"Left"),"save Photoshop gesture preferences");
        Check((int)P(Call(T("OrbitBook"),"For",false),"SideKey")==0,"SAI2 retains its own controls");
        Wait(()=>(int)P(F(editor,"wheel"),"Loading")==0,"Photoshop tablet panel samples");
        Capture(root,"pen-ps",1160,760);
        Call(editor,"Leave");
    }

    [STAThread] static int Main()
    {
        try
        {
            File.WriteAllText("窗口设置.ini","theme=dark\nmotion=reduced\n");
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app=Assembly.LoadFrom("SAITRI.exe");
            var profile=Profile();
            var catalog=New("OrbitCatalog",profile);
            Geometry(); Positions(catalog); Gallery(catalog); Tablet(catalog);
            StrokePlans(catalog);MeasureGestures();SingleStroke();
            foreach(string name in new[]{"水彩边缘肌理浓淡变化与双线笔锋自定义版本 07","Natural shading pencil - variation, low opacity 07","插画🖌画笔变体与细线明暗深浅 07","超细双线🖌尖端形状三号✍️画笔透明度选项 07"})
            {
                foreach(bool hub in new[]{true,false})
                {
                    string label=(string)Call(T("OrbitArt"),"DisplayName",name,hub?106.0:82.0,hub?12.5:13.0,hub);
                    Check(label==name||label.StartsWith(name.Substring(0,1))&&label.EndsWith("07")&&label.Contains("…"),"preserve variant suffix");
                    Check(System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(label))==label,"avoid splitting surrogate pairs");
                }
            }
            var demo=New("OrbitCatalog");var wheel=(FrameworkElement)New("OrbitWheel");
            Call(wheel,"Bind",demo,New("OrbitPlan"),true,false);
            Wait(()=>(int)P(wheel,"Loading")==0,"demo thumbnails");
            var sample=F(P(((IList)F(wheel,"tiles"))[2],"Sample"),"Mask") as BitmapSource;
            Check(sample!=null,"fine hair sample");
            int stride=sample.PixelWidth*4;
            var pixels=new byte[sample.PixelHeight*stride];sample.CopyPixels(pixels,stride,0);
            int solid=0;
            for(int i=3;i<pixels.Length;i+=4)if(pixels[i]>100)solid++;
            Check(solid>360,"fine hair survives icon scaling");
            Call(wheel,"Indicate",2);Capture(wheel,"demo-ink");Call(wheel,"Release");
            Editor(profile); Photoshop();
            Console.WriteLine("PASS orbit "+checks+" checks");
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
