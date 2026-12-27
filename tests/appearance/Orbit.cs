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

internal static class Orbit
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
        var catalog=New("OrbitCatalog",ps);
        var all=(IList)F(catalog,"All");
        Check(F(all[0],"Id")==null&&F(all[1],"Id")==null,"duplicate pin disabled");
        Check(P(catalog,"Previous")==all[9],"previous follows confirmed history");
        var plan=New("OrbitPlan");
        var order=(IList)Call(catalog,"Order",plan);
        Check(order.Count==pens.Count&&all[8]==order[0]&&all[7]==order[1]&&all[9]==order[2],"ps favorite order");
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
            Geometry(); Positions(catalog); Gallery(catalog);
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
