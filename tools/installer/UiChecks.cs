using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Exercise the packaged windows without showing them or registering a real installation.
static class UiChecks
{
    const BindingFlags Members=BindingFlags.NonPublic|BindingFlags.Instance;
    static string fallback,registered,menu,desktop,selection;
    static int installs,removals;
    static FrameworkElement page;
    static Window activeSetup;

    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS setup UI: "+label);
    }
    static void Layout()
    {
        var size=new Size(764,480);
        page.Measure(size);page.Arrange(new Rect(size));page.UpdateLayout();
    }
    static DependencyObject Find(DependencyObject node,string id)
    {
        if(AutomationProperties.GetAutomationId(node)==id)return node;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
        {
            var match=Find(VisualTreeHelper.GetChild(node,i),id);
            if(match!=null)return match;
        }
        return null;
    }
    static T Control<T>(string id) where T:FrameworkElement
    {
        var result=Find(page,id) as T;
        if(result==null||result.ActualWidth<=0||result.ActualHeight<=0)
            throw new Exception("Missing or unmeasured control: "+id);
        return result;
    }
    static string Location(Assembly build,string registeredPath)
    {
        return (string)build.GetType("SaitriSetup.Deployment",true)
            .GetMethod("Installation",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new[]{fallback,registeredPath});
    }
    static bool Rejects(object target,string path)
    {
        try{target.GetType().GetMethod("SelectFolder",Members).Invoke(target,new[]{path});}
        catch(TargetInvocationException e){return e.GetBaseException() is ArgumentException;}
        return false;
    }
    static bool HasActionSilhouette(BitmapSource bitmap,bool remove,int size)
    {
        if(bitmap.PixelWidth!=size||bitmap.PixelHeight!=size)return false;
        var icon=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        var pixels=new int[size*size];
        icon.CopyPixels(pixels,size*4,0);
        var marks=new int[4];
        int opaque=0;
        for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                int pixel=pixels[y*size+x],red=(pixel>>16)&255,green=(pixel>>8)&255,blue=pixel&255;
                if((pixel>>24)==-1)opaque++;
                if((pixel>>24)!=0&&(remove?red>165&&red-green>32:green>106&&green-red>24&&blue>82))
                    marks[(x>=size/2?1:0)+(y>=size/2?2:0)]++;
            }
        foreach(int corner in new[]{0,size-1,size*(size-1),size*size-1})if((pixels[corner]>>24)!=0)return false;
        foreach(int area in marks)if(area<size*size*.023)return false;
        return opaque>=size*size*.32&&opaque<=size*size*.68;
    }
    static void WindowsIcons(string name)
    {
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var file=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".ico")))
        {
            var frames=new IconBitmapDecoder(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
            Check(frames.Count==sizes.Length,name+" Windows icon size count");
            foreach(int size in sizes)
            {
                bool found=false;
                foreach(var frame in frames)if(HasActionSilhouette(frame,name=="remove",size)){found=true;break;}
                Check(found,name+" Windows icon, full silhouette with four transparent corners at "+size+" px");
            }
        }
    }
    static void ActionIcon(Window window)
    {
        bool remove=(bool)window.GetType().GetField("remove",Members).GetValue(window);
        Check(HasActionSilhouette((BitmapSource)window.Icon,remove,128),remove?"coral vessel":"jade open box");
        var scene=window.GetType().GetField("scene",Members).GetValue(window);
        var emblem=(Canvas)scene.GetType().GetField("emblem",Members).GetValue(scene);
        Check(emblem.Children.Count>=20&&emblem.Opacity==1&&
            (string)((FrameworkElement)emblem.Children[0]).Tag==(remove?"vessel":"carton"),
            "full-size layered artwork is visible without an entrance animation");
        var face=(Grid)((Viewbox)page).Child;
        var paper=((SolidColorBrush)face.Resources["Paper"]).Color;
        var accent=((SolidColorBrush)face.Resources["Accent"]).Color;
        Check(remove?accent.R>accent.G+36&&paper.R>paper.G:accent.G>accent.R+36&&paper.B>paper.R,
            "window and primary colors match the full-size artwork");
        if(remove){
            Check(Control<TextBlock>("Removed").Text=="将移除"&&Control<TextBlock>("Retained").Text=="将保留"&&
                Control<TextBlock>("Retained").TranslatePoint(new Point(0,30),page).Y+20<
                Control<Button>("Primary").TranslatePoint(new Point(),page).Y,
                "removal and retention are explicit and leave room for confirmation");
        }
    }
    static void ActionButton(Window window,bool fresh)
    {
        var type=window.GetType();
        bool remove=(bool)type.GetField("remove",Members).GetValue(window);
        var button=Control<Button>("Primary");
        string label=remove?"确认卸载":fresh?"立即安装":"立即更新";
        var root=(Grid)((Viewbox)page).Child;
        var slot=(ContentControl)root.FindName("CommandIcon");
        var text=(TextBlock)root.FindName("CommandText");
        var start=slot.TranslatePoint(new Point(),button);
        double gap=text.TranslatePoint(new Point(),button).X-start.X-slot.ActualWidth;
        Check(label==AutomationProperties.GetName(button)&&text.Text==label&&start.X>=12&&
            start.Y>=6&&gap>=8&&gap<=12&&slot.Foreground.ToString()==button.Foreground.ToString(),
            "primary command has a legible, labelled icon and stable spacing");
        if(!fresh&&!remove)return;
        var glyph=type.GetField("command",Members).GetValue(window);
        var face=(Canvas)((Viewbox)slot.Content).Child;
        var moving=(System.Windows.Shapes.Path)face.Children[face.Children.Count-1];
        var fixedPart=(System.Windows.Shapes.Path)face.Children[0];
        Check((string)moving.Tag==(remove?"lid":"bloom")&&(string)fixedPart.Tag==(remove?"bin":"box")&&
            !moving.Data.Bounds.IsEmpty&&!fixedPart.Data.Bounds.IsEmpty&&moving.Fill.ToString()==button.Foreground.ToString(),
            "moving and fixed parts use the Illustrator artwork");
        var cue=glyph.GetType().GetMethod("Cue",Members);
        cue.Invoke(glyph,new object[]{true,false});
        Check(!moving.RenderTransform.HasAnimatedProperties,"reduced motion keeps a static glyph");
        cue.Invoke(glyph,new object[]{true,true});
        Check(moving.RenderTransform.HasAnimatedProperties&&!fixedPart.RenderTransform.HasAnimatedProperties,
            "only the lid or flower moves on focus");
        cue.Invoke(glyph,new object[]{false,true});
        var progress=(ContentControl)root.FindName("OperationIcon");
        var progressParts=((Canvas)((Viewbox)progress.Content).Child).Children;
        var part=(FrameworkElement)progressParts[progressParts.Count-1];
        type.GetField("motion",Members).SetValue(window,true);
        var progressChanged=type.GetMethod("ProgressChanged",Members);
        progressChanged.Invoke(window,new object[]{.5});
        Check(remove?((RotateTransform)part.RenderTransform).Angle<-10:((TranslateTransform)part.RenderTransform).Y==-1,
            "deployment moves the matching part at half progress");
        progressChanged.Invoke(window,new object[]{0d});
        type.GetField("motion",Members).SetValue(window,false);
    }
    static object Open(Assembly build,string folder,bool editable=false)
    {
        Action<bool,string> register=(install,path)=>{
            if(install){installs++;registered=path;}
            else if(path==registered){removals++;registered=null;}
        };
        var target=Activator.CreateInstance(build.GetType("SaitriSetup.Deployment",true),Members,null,
            new object[]{folder,menu,desktop,register},null);
        Func<string,string> browse=path=>selection;
        var window=(Window)Activator.CreateInstance(build.GetType("SaitriSetup.SetupWindow",true),Members,null,
            new object[]{target,browse},null);
        window.GetType().GetField("motion",Members).SetValue(window,false);
        activeSetup=window;
        page=(FrameworkElement)window.Content;
        Layout();
        Check(new WindowInteropHelper(window).Handle==IntPtr.Zero,"setup remains offscreen");
        ActionIcon(window);
        ActionButton(window,editable);
        Check(((FrameworkElement)Find(page,"DefaultPath")).Visibility==Visibility.Collapsed,
            "default path action stays hidden on first view, updates and removal");
        bool preview=build.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion.Contains("+dev.");
        Check(Control<TextBlock>("Version").Text.Contains("预览")==preview,"edition badge matches embedded version");
        if(editable)
            Check(Control<TextBox>("PathInput").Text==folder&&Control<Button>("Browse").IsEnabled,
                "fresh setup offers editable default path and folder browser");
        else
            Check(Control<TextBlock>("Folder").Text==folder&&((FrameworkElement)Find(page,"Browse")).ActualWidth==0,
                "update and uninstall use the actual location without a directory picker");
        return target;
    }
    static void Click(string id)
    {
        var button=Control<Button>(id);
        if(!button.IsEnabled)throw new Exception("Disabled command: "+id);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
    }
    static void ThemeMotion()
    {
        var type=activeSetup.GetType();
        var veil=type.GetField("veil",Members);
        Check(veil.GetValue(activeSetup)==null,"reduced motion skips the theme overlay");
        type.GetField("motion",Members).SetValue(activeSetup,true);
        Click("Theme");Layout();
        var first=veil.GetValue(activeSetup) as Image;
        Check(first!=null&&!first.IsHitTestVisible&&first.Clip is GeometryGroup&&
            ((GeometryGroup)first.Clip).Children[1].HasAnimatedProperties,
            "animated theme change reveals both colors together without intercepting input");
        Click("Theme");Layout();
        var last=veil.GetValue(activeSetup) as Image;
        Check(last!=null&&first.Parent==null&&last!=first,"rapid theme changes replace the previous cover");
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(620)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();
        Dispatcher.PushFrame(frame);
        Check(veil.GetValue(activeSetup)==null&&last.Parent==null,"completed theme change frees the captured frame");
        type.GetField("motion",Members).SetValue(activeSetup,false);
    }
    static void Submit(string expected)
    {
        Click("Primary");
        Layout();
        if(Control<TextBlock>("Heading").Text.StartsWith("正在"))
        {
            string path=Control<TextBlock>("ProgressPath").Text;
            Check(!String.IsNullOrEmpty(path)&&Path.IsPathRooted(path)&&
                Control<TextBlock>("Percent").Text=="0%"&&Control<TextBlock>("Operation").Text!="",
                "progress opens on the resolved directory before the first worker callback");
            var root=(Grid)((Viewbox)page).Child;
            var track=(Grid)root.FindName("Track");
            var spark=(Grid)root.FindName("Spark");
            var frameAt=activeSetup.GetType().GetMethod("ProgressChanged",Members);
            frameAt.Invoke(activeSetup,new object[]{.625d});
            Check(track.ActualWidth>0&&Math.Abs(((TranslateTransform)spark.RenderTransform).X-track.ActualWidth*.625)<.01&&
                Control<TextBlock>("Percent").Text=="62%","spark follows deployment progress");
            frameAt.Invoke(activeSetup,new object[]{0d});
        }
        var frame=new DispatcherFrame();
        var timeout=DateTime.UtcNow.AddSeconds(15);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
        timer.Tick+=delegate{
            Layout();
            var heading=Find(page,"Heading") as TextBlock;
            if((heading!=null&&heading.Text==expected)||DateTime.UtcNow>=timeout)frame.Continue=false;
        };
        timer.Start();
        try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
        string actual=Control<TextBlock>("Heading").Text;
        Check(actual==expected,"expected "+expected+", got "+actual);
    }
    [STAThread] public static int Main(string[] args)
    {
        try
        {
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            WindowsIcons("setup");
            WindowsIcons("remove");
            var setup=Assembly.LoadFrom(args[0]);
            string root=Path.GetFullPath(args[1]);
            fallback=Path.Combine(root,"默认位置");
            string folder=Path.Combine(root,"我的 绘画工具","夜绽 测试");
            desktop=Directory.CreateDirectory(Path.Combine(root,"桌面")).FullName;
            menu=Path.Combine(root,"开始菜单","SAITRI");
            string link=Path.Combine(desktop,"SAITRI.lnk");
            string exe=Path.Combine(folder,"SAITRI.exe");
            string prefs=Path.Combine(folder,"窗口设置.ini");
            var target=Open(setup,Location(setup,null),true);
            ThemeMotion();
            Check(Rejects(target,"relative")&&Rejects(target,Path.GetPathRoot(root)),
                "relative paths and drive roots are rejected before deployment");
            Control<CheckBox>("Desktop").IsChecked=false;
            var input=Control<TextBox>("PathInput");
            input.Text=Path.Combine(root,"其他 目录",new string('长',60));
            Layout();
            var reset=Control<Button>("DefaultPath");
            Check(reset.IsEnabled&&input.ActualHeight<=56&&reset.TranslatePoint(new Point(0,reset.ActualHeight),page).Y<=
                input.TranslatePoint(new Point(),page).Y,"long editable path leaves room for restore action");
            Click("DefaultPath");Layout();
            Check(input.Text==fallback&&reset.Visibility==Visibility.Collapsed&&Control<CheckBox>("Desktop").IsChecked==false,
                "reset restores original path without changing desktop option");
            input.Text=Path.Combine(root,"无效?");
            Submit("暂时无法安装");
            Check(installs==0&&!Directory.Exists(fallback),"invalid path does not silently install into the default folder");
            Click("Browse");
            Check(input.Text==Path.Combine(root,"无效?"),"canceling browse preserves the entered path");
            selection=Directory.CreateDirectory(Path.Combine(root,"已有文档")).FullName;
            Click("Browse");
            Check(input.Text==selection,"browse selects the exact directory");
            string other=Path.Combine(input.Text,"使用说明.txt");
            File.WriteAllText(other,"original");
            Submit("暂时无法安装");
            Check(installs==0&&File.ReadAllText(other)=="original"&&Directory.GetFiles(input.Text).Length==1,
                "custom folder conflict leaves unrelated documents intact and allows editing");
            input.Text="\""+folder+Path.DirectorySeparatorChar+"\"";
            string ink=Control<TextBlock>("Heading").Foreground.ToString();
            Click("Theme");Layout();
            Check(AutomationProperties.GetName(Control<Button>("Theme"))=="切换至深色","theme action names the target palette");
            Check(ink!=Control<TextBlock>("Heading").Foreground.ToString()&&Control<CheckBox>("Desktop").IsChecked==false&&
                input.Text.Contains(folder),"theme switch retains typed path and desktop preference");
            Submit("安装完成");
            Check(installs==1&&registered==folder&&File.Exists(exe)&&!File.Exists(link)&&!Directory.Exists(fallback),
                "fresh install uses custom folder, registers normalized path and respects unchecked desktop option");
            File.WriteAllText(prefs,"fixture");
            Open(setup,Location(setup,registered));
            Check(Control<TextBlock>("Heading").Text=="更新 SAITRI"&&Control<CheckBox>("Desktop").IsChecked==false,
                "repeat setup recognizes registered custom folder and previous shortcut option");
            Control<CheckBox>("Desktop").IsChecked=true;
            using(File.Open(Path.Combine(folder,"使用说明.txt"),FileMode.Open,FileAccess.Read,FileShare.Read))
                Submit("暂时无法更新");
            Check(installs==1&&!File.Exists(link),"locked update does not register changes");
            Submit("更新完成");
            Check(installs==2&&File.Exists(link)&&File.ReadAllText(prefs)=="fixture","retry applies update and keeps settings");
            Open(Assembly.Load(File.ReadAllBytes(Path.Combine(folder,"Uninstall.exe"))),folder);
            Click("Theme");Layout();
            Check(Control<TextBlock>("Retained").Text=="将保留"&&
                ((SolidColorBrush)Control<Button>("Primary").Background).Color.R>
                ((SolidColorBrush)Control<Button>("Primary").Background).Color.G+42,
                "light removal theme keeps its distinct action and visible retention list");
            Submit("卸载完成");
            Layout();
            Check(Control<TextBlock>("Removed").Text=="已移除"&&Control<TextBlock>("Retained").Text=="已保留",
                "successful removal confirms what stayed on disk");
            Check(removals==1&&registered==null&&!File.Exists(exe)&&!File.Exists(link)&&!Directory.Exists(menu)&&File.ReadAllText(prefs)=="fixture",
                "uninstall removes shortcuts and keeps settings");
            Check(Location(setup,folder)==fallback,"stale registrations fall back to the default");
            Open(setup,fallback,true);
            selection=folder;
            Click("Browse");
            Submit("安装完成");
            Check(installs==3&&registered==folder&&File.ReadAllText(prefs)=="fixture","reinstall into previous location preserves user data");
            Open(Assembly.Load(File.ReadAllBytes(Path.Combine(folder,"Uninstall.exe"))),folder);
            Submit("卸载完成");
            Check(removals==2&&!File.Exists(exe)&&!File.Exists(link)&&!Directory.Exists(menu),
                "reinstalled copy and its shortcuts are removable");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
