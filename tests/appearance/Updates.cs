using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO.Compression;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.CSharp;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:AssemblyProduct("SAITRI")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyInformationalVersion("1.0.0")]

internal static class Updates
{
    const BindingFlags I=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    const BindingFlags S=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static Assembly app;
    static Type T(string name){return app.GetType("AtriKeys."+name,true);}
    static object New(string type,params object[] args){return Activator.CreateInstance(T(type),I,null,args,null);}
    static object F(object obj,string key){return obj is Type?((Type)obj).GetField(key,S).GetValue(null):obj.GetType().GetField(key,I).GetValue(obj);}
    static object P(object obj,string key){return obj.GetType().GetProperty(key,I).GetValue(obj,null);}
    static object Call(object obj,string key,params object[] args)
    {
        var fields=obj is Type?((Type)obj).GetMethods(S):obj.GetType().GetMethods(I);
        return fields.Single(x=>x.Name==key&&x.GetParameters().Length==args.Length).Invoke(obj is Type?null:obj,args);
    }
    static int checks;
    static string[] files;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);checks++;}
    static void Reject<T>(Action test,string reason) where T:Exception
    {
        try{test();}catch(Exception ex){if(ex.GetBaseException() is T){checks++;return;}throw;}
        throw new Exception(reason);
    }
    static string Json(string id,string name,long length)
    {
        const string link="https://github.com/TimeCorrodeMe/SAITRI/releases/download/";
        return "{\"draft\":false,\"prerelease\":false,\"tag_name\":\""+id+"\",\"body\":\"## 画布快速选笔\\n\\n- **环形选笔**  按住快捷键，移到笔迹上松开。\\n- **工作方案**  将常用画笔和 SAI2 键位一起切换。\\n- [更新说明](https://example.invalid/)\",\"assets\":[{\"name\":\""+name+"\",\"size\":"+length+",\"browser_download_url\":\""+link+id+"/"+name+"\"}]}";
    }
    static object Parse(string json,bool setup=false){return Call(T("ReleasePackage"),"Parse",json,setup);}
    static string Ver(string file){return FileVersionInfo.GetVersionInfo(file).ProductVersion;}
    static string Fixture(string root,string product,string version)
    {
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,product);
        var args=new CompilerParameters(new[]{"System.dll"},file){GenerateExecutable=true,GenerateInMemory=false};
        using(var cs=new CSharpCodeProvider())
        {
            var result=cs.CompileAssemblyFromSource(args,"using System.Reflection;[assembly:AssemblyProduct(\"SAITRI\")][assembly:AssemblyVersion(\""+version+".0\")][assembly:AssemblyInformationalVersion(\""+version+"\")] class Sample{static void Main(){}}");
            if(result.Errors.HasErrors)throw new Exception(result.Errors[0].ErrorText);
        }
        return file;
    }
    static string Archive(string dir,string binary,string extra)
    {
        string path=Path.Combine(Directory.CreateDirectory(dir).FullName,"SATRI-Portable.zip");
        using(var stream=File.Create(path))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create))
        {
            foreach(string file in files)
            using(var part=zip.CreateEntry("SAITRI/"+file).Open())
            {
                if(file=="SAITRI.exe"){using(var source=File.OpenRead(binary))source.CopyTo(part);}
                else using(var writer=new StreamWriter(part))writer.Write("updated "+file);
            }
            if(extra!=null)zip.CreateEntry(extra);
        }
        return path;
    }
    static object Install(string root,string path,string version,bool setup)
    {
        string name=setup?"SATRI-Setup.exe":"SATRI-Portable.zip";
        var release=Parse(Json("v"+version,name,new FileInfo(path).Length),setup);
        return New("ReleaseInstall",release,root,path);
    }

    static void Metadata()
    {
        var json=Json("v5.2.0","SATRI-Portable.zip",4001);
        var release=Parse(json);
        Check(((Version)F(release,"Version")).ToString()=="5.2.0"&&(int)F(release,"Bytes")==4001,"stable version");
        string body=(string)F(release,"Notes");
        Check(body.Contains("环形选笔")&&!body.Contains("**")&&!body.Contains("https:"),"plain release notes");
        Check(F(Parse(json,true),"Url")==null,"do not mix packages");
        Check(F(Parse(json.Replace("github.com","example.invalid")),"Url")==null,"foreign url");
        Check(F(Parse(json.Replace("4001","0")),"Url")==null,"incomplete asset");
        Check(F(Parse(json.Replace("4001","999999999")),"Url")==null,"oversized asset");
        foreach(string bad in new[]{"v5.2","v5.2.0-rc.1","v5.2.0.1","v05.2.0","x5.2.0"})
            Reject<InvalidDataException>(()=>Parse(json.Replace("v5.2.0",bad)),bad);
        Reject<InvalidDataException>(()=>Parse(json.Replace("false","true")),"draft");
        var stop=new CancellationToken(true);
        Reject<OperationCanceledException>(()=>Call(release,"Download",stop,null),"cancelled request");
        Reject<OperationCanceledException>(()=>Call(T("ReleasePackage"),"Check",false,stop),"cancel check");
    }

    static void Deploy()
    {
        var root=Path.GetFullPath("样例 便携版");
        string old=Fixture(root,"SAITRI.exe","1.0.0"),next=Fixture("New","SAITRI.exe","2.0.0");
        foreach(var name in files.Where(n=>n!="SAITRI.exe"))File.WriteAllText(Path.Combine(root,name),"old");
        string personal=Path.Combine(Directory.CreateDirectory(Path.Combine(root,"绘画软件","sai2")).FullName,"工作方案.json");
        File.WriteAllText(personal,"sample");
        Check(!(bool)Call(T("ReleaseInstall"),"Installed",root),"portable detection");
        var extra=Install(root,Archive("Extra",next,"SAITRI/工作方案.json"),"2.0.0",false);
        Reject<InvalidDataException>(()=>Call(extra,"Prepare",CancellationToken.None),"foreign archive entry");
        var wrong=Install(root,Archive("Mismatch",old,null),"2.0.0",false);
        Reject<InvalidDataException>(()=>Call(wrong,"Prepare",CancellationToken.None),"wrong version");
        var cancel=Install(root,Archive("Cancel",next,null),"2.0.0",false);
        Call(cancel,"Prepare",CancellationToken.None);
        var stage=(string)F(cancel,"prepared");
        Call(cancel,"Discard");
        Check(!Directory.Exists(stage)&&Ver(old)=="1.0.0"&&File.ReadAllText(personal)=="sample","discard");
        var portable=Install(root,Archive("Portable",next,null),"2.0.0",false);
        Call(portable,"Prepare",CancellationToken.None);
        using(var locked=File.Open(Path.Combine(root,files[3]),FileMode.Open,FileAccess.Read,FileShare.None))
            Reject<IOException>(()=>Call(portable,"Apply"),"locked file");
        Check(Ver(old)=="1.0.0"&&files.Take(6).All(n=>File.ReadAllText(Path.Combine(root,n))=="old"),"preflight before changes");
        using(var held=File.Open(old,FileMode.Open,FileAccess.Read,FileShare.Read))
            Reject<IOException>(()=>Call(portable,"Apply"),"locked executable");
        Check(Ver(old)=="1.0.0"&&files.Take(6).All(n=>File.ReadAllText(Path.Combine(root,n))=="old"),"rollback after partial move");
        string launch=(string)Call(portable,"Apply");
        var backup=(string)P(portable,"Backup");
        Check(launch==old&&Ver(old)=="2.0.0"&&Ver(Path.Combine(backup,"SAITRI.exe"))=="1.0.0","replace executable, keep backup");
        Check(files.All(n=>File.Exists(Path.Combine(backup,n)))&&Directory.GetFiles(backup).Length==7&&
            File.ReadAllText(personal)=="sample","only seven product files moved");
        var same=Install(root,Archive("Same",next,null),"2.0.0",false);
        Call(same,"Prepare",CancellationToken.None);
        Reject<InvalidOperationException>(()=>Call(same,"Apply"),"reject equal version");
        Call(same,"Discard");
        string setup=Fixture("Setup","SAITRI-3.0.0-Windows-Setup.exe","3.0.0");
        File.Copy(old,Path.Combine(root,"Uninstall.exe"));
        Check((bool)Call(T("ReleaseInstall"),"MatchInstallation",root,root+"\\"),"custom installed directory");
        Reject<InvalidOperationException>(()=>Call(T("ReleaseInstall"),"MatchInstallation",root,"elsewhere"),"wrong registration");
        var installed=Install(root,setup,"3.0.0",true);
        Call(installed,"Prepare",CancellationToken.None);
        Check((string)Call(installed,"Apply")==setup&&Ver(old)=="2.0.0","installer handoff, never launch in tests");
        Check(Directory.GetFiles((string)P(installed,"Backup")).Length==8&&File.ReadAllText(personal)=="sample","installer backup");
    }

    // Exercise the path of the *running* executable. An unrelated test process
    // inspecting the same path never sees the old Win32 version resource.
    static void RunningFixture(bool child)
    {
        string folder=Path.GetFullPath("Running portable");
        string exe=Path.Combine(folder,"SAITRI.exe");
        if(child)
        {
            Check(Assembly.GetExecutingAssembly().Location==exe,"use an isolated copy");
            var job=Install(folder,Path.GetFullPath(@"Running package\SATRI-Portable.zip"),"2.0.0",false);
            Call(job,"Prepare",CancellationToken.None);
            Check((string)Call(job,"Apply")==exe,"self replacement");
            Check(Ver(Path.Combine((string)P(job,"Backup"),"SAITRI.exe"))=="1.0.0","running version backed up");
            return;
        }
        Directory.CreateDirectory(folder);
        File.Copy(Assembly.GetExecutingAssembly().Location,exe);
        Archive("Running package",Fixture("New application","SAITRI.exe","2.0.0"),null);
        using(var process=Process.Start(new ProcessStartInfo(exe,"--running-fixture"){
            WorkingDirectory=Environment.CurrentDirectory,UseShellExecute=false,CreateNoWindow=true}))
        {
            Check(process.WaitForExit(30000)&&process.ExitCode==0,"running update succeeds");
        }
        Check(Ver(exe)=="2.0.0"&&files.All(n=>File.Exists(Path.Combine(folder,n))),"new process sees the expected version");
    }

    static void View()
    {
        File.WriteAllText("窗口设置.ini","theme=dark\nmotion=reduced\n");
        var studio=(Window)New("StudioWindow",New("ShortcutUsage"),new Func<bool>(()=>true));
        Call(studio,"Navigate","settings");
        var root=(FrameworkElement)studio.Content;
        var panel=(FrameworkElement)F(studio,"updates");
        var btn=(Button)F(panel,"main");
        Check(AutomationProperties.GetName(btn)=="检查更新"&&F(panel,"operation")==null,"manual only");
        Action<string,int,int> capture=(name,w,h)=>{
            Call(studio,"FitWorkArea",(double)w,(double)h);
            root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
            DependencyObject holder=panel;
            while(!(holder is ScrollViewer))holder=VisualTreeHelper.GetParent(holder);
            var settings=(ScrollViewer)holder;
            settings.ScrollToEnd();root.UpdateLayout();
            var frame=new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);root.UpdateLayout();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(root);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(name+".png"))encoder.Save(f);
        };
        string version=(string)F(panel,"current").ToString();
        Call(panel,"Review",Parse(Json("v"+version,"SATRI-Portable.zip",6812604)));
        Check(AutomationProperties.GetName(btn)=="重新检查","no downgrade");
        Call(panel,"Review",Parse(Json("v9.4.0","SATRI-Portable.zip",6812604)));
        Check(AutomationProperties.GetName(btn)=="下载更新","download requires click");
        capture("check-update",1120,754);
        Call(studio,"ChooseTheme","light");Call(panel,"ShowReady");
        Check(AutomationProperties.GetName(btn)=="更新并重启","explicit portable consent");
        capture("update-small",760,520);
        Call(panel,"Cancel");
        Check(F(panel,"latest")==null&&F(panel,"ready")==null&&F(T("Program"),"Update")==null,"no silent apply");
        Call(panel,"Review",Parse(Json("v9.4.0","SATRI-Setup.exe",7177216),true));
        Call(panel,"ShowReady");
        Check(AutomationProperties.GetName(btn)=="退出并安装","explicit install consent");
        Call(studio,"EndUpdate");
    }

    [STAThread] static int Main(string[] args)
    {
        try
        {
            if(args.Length==1&&args[0]=="--running-fixture")
            {
                app=Assembly.Load(File.ReadAllBytes("SAITRI.exe"));
                files=(string[])F(T("ReleaseInstall"),"Files");
                RunningFixture(true);
                return 0;
            }
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app=Assembly.LoadFrom("SAITRI.exe");
            files=(string[])F(T("ReleaseInstall"),"Files");
            Metadata();Deploy();RunningFixture(false);View();
            Console.WriteLine("PASS update "+checks+" checks");
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
