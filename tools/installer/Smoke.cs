using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

class Smoke
{
    const BindingFlags Members=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool condition,string label)
    {
        if(!condition)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static object Deployment(Assembly build,string folder,string menu,string desktop,Action<bool,string> register)
    {
        return Activator.CreateInstance(build.GetType("SaitriSetup.Deployment",true),Members,null,
            new object[]{folder,menu,desktop,register},null);
    }
    static void Run(object deployment,string method,params object[] args)
    {
        deployment.GetType().GetMethod(method,Members).Invoke(deployment,args);
    }
    sealed class ProgressTrace
    {
        double last=-1;
        string action;
        int count,extraction;
        internal ProgressTrace(object deployment)
        {
            deployment.GetType().GetField("Progress",Members).SetValue(deployment,new Action<double,string>(Record));
        }
        void Record(double value,string text)
        {
            if(value==0){count=extraction=0;last=-1;}
            if(!(value>=0&&value<=1&&value>last)||(count==0&&value!=0)||String.IsNullOrWhiteSpace(text))
                throw new Exception("Invalid progress: "+value+" "+text);
            if(text=="解压程序文件"&&value>.05)extraction++;
            last=value;action=text;count++;
        }
        internal bool Stopped { get {return last>=0&&last<1;} }
        internal bool Completed(string result)
        {
            return last==1&&action==result&&count>=5&&count<=26&&
                (result=="卸载完成"||extraction>1);
        }
    }
    [STAThread] public static int Main(string[] args)
    {
        try
        {
            string root=args[1];
            string dir=Path.Combine(root,"当前 用户","应用");
            string desktop=Directory.CreateDirectory(Path.Combine(root,"桌面")).FullName;
            string menu=Path.Combine(root,"开始菜单","SAITRI");
            string exe=Path.Combine(dir,"SAITRI.exe");
            string remove=Path.Combine(dir,"Uninstall.exe");
            string link=Path.Combine(desktop,"SAITRI.lnk");
            string prefs=Path.Combine(dir,"画笔草稿.ini");
            string backup=Path.Combine(dir,"画笔导入备份","练习笔.txt");
            bool registered=false;
            Action<bool,string> register=(install,location)=>registered=install;
            var setup=Deployment(Assembly.LoadFrom(args[0]),dir,menu,desktop,register);
            var installProgress=new ProgressTrace(setup);
            Run(setup,"Install",true);
            Check(installProgress.Completed("安装完成"),"install reports bounded byte progress and finishes after shortcuts");
            Check(registered&&File.Exists(remove)&&Directory.GetFiles(dir).Length==8&&
                FileVersionInfo.GetVersionInfo(exe).ProductVersion==args[2],"embedded program, notes, licenses, removal tool and version");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic entry=shell.CreateShortcut(link);
            Check((string)entry.TargetPath==exe&&(string)entry.Arguments==""&&(string)entry.WorkingDirectory==dir,
                "normal-mode desktop launch with no preview flag");
            var entries=Directory.GetFiles(menu,"*.lnk").Select(path=>(string)shell.CreateShortcut(path).TargetPath).ToArray();
            Check(entries.Length==3&&entries.Contains(exe)&&entries.Contains(remove)&&entries.Contains(Path.Combine(dir,"使用说明.txt")),
                "start menu, help and uninstall entries");
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.WriteAllText(prefs,"synthetic");File.WriteAllText(backup,"fixture");
            var guide=Path.Combine(dir,"使用说明.txt");
            var modified=File.GetLastWriteTimeUtc(exe);
            bool deferred=false;
            using(File.Open(guide,FileMode.Open,FileAccess.Read,FileShare.Read))
                try{Run(setup,"Install",false);}
                catch(TargetInvocationException e){deferred=e.GetBaseException() is IOException;}
            Check(deferred&&File.GetLastWriteTimeUtc(exe)==modified&&File.Exists(link),"locked files defer the update before replacing a working installation");
            Check(installProgress.Stopped,"a blocked update does not report success");
            Run(setup,"Install",false);
            Check(installProgress.Completed("更新完成"),"retrying the update starts fresh and reaches completion");
            Check(!File.Exists(link)&&File.ReadAllText(prefs)=="synthetic"&&File.ReadAllText(backup)=="fixture",
                "repair retains saved settings and honors the shortcut option");
            Check((bool)setup.GetType().GetMethod("DesktopChoice",Members).Invoke(setup,null)==false,
                "a subsequent update remembers the desktop shortcut was removed");
            Run(setup,"Install",true);
            // The uninstaller runs from its own copy, just as on a real installation.
            string tmp=Path.Combine(root,"Uninstall.exe");
            File.Copy(remove,tmp);
            var uninstall=Assembly.LoadFrom(tmp);
            string original=(string)uninstall.GetType("SaitriSetup.Deployment",true)
                .GetMethod("RemovalFolder",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new[]{remove});
            Check(original==dir,"temporary uninstaller recovers the original directory with spaces and Chinese text");
            var remover=Deployment(uninstall,original,menu,desktop,register);
            var removeProgress=new ProgressTrace(remover);
            deferred=false;
            using(File.Open(guide,FileMode.Open,FileAccess.Read,FileShare.Read))
                try{Run(remover,"Remove");}
                catch(TargetInvocationException e){deferred=e.GetBaseException() is IOException;}
            Check(deferred&&removeProgress.Stopped&&registered&&File.Exists(link)&&File.Exists(exe)&&File.Exists(remove)&&
                Directory.GetFiles(menu,"*.lnk").Length==3,"a blocked removal leaves application, menu and desktop intact");
            Run(remover,"Remove");
            Check(removeProgress.Completed("卸载完成"),"uninstall reports increasing progress through final cleanup");
            Check(!registered&&!File.Exists(exe)&&!File.Exists(remove)&&!File.Exists(link)&&!Directory.Exists(menu)&&
                Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Length==2&&
                File.ReadAllText(prefs)=="synthetic"&&File.ReadAllText(backup)=="fixture",
                "remove deletes installed files including its launcher while preserving personal data");
            string clean=Path.Combine(root,"全新安装");
            var fresh=Deployment(setup.GetType().Assembly,clean,menu,desktop,register);
            Run(fresh,"Install",false);
            Check(!File.Exists(link)&&registered,"clean installation without a desktop link");
            Run(Deployment(remover.GetType().Assembly,clean,menu,desktop,register),"Remove");
            Check(!registered&&!Directory.Exists(clean)&&!Directory.Exists(menu),"remove leaves no empty installation directory");
            Directory.CreateDirectory(menu);
            string other=Path.Combine(root,"旧版","SAITRI.exe");
            var collisions=new[]{link,Path.Combine(menu,"SAITRI.lnk")};
            foreach(string name in collisions)
            {
                dynamic legacy=shell.CreateShortcut(name);
                legacy.TargetPath=other;legacy.Arguments="--legacy";legacy.Save();
            }
            Check(fresh.GetType().GetMethod("DesktopChoice",Members).Invoke(fresh,null)==null,
                "a foreign desktop shortcut is excluded from setup options");
            Run(fresh,"Install",true);
            Run(Deployment(remover.GetType().Assembly,clean,menu,desktop,register),"Remove");
            Check(collisions.All(path=>File.Exists(path)&&(string)shell.CreateShortcut(path).TargetPath==other&&
                (string)shell.CreateShortcut(path).Arguments=="--legacy"),"unrelated desktop and menu shortcuts are untouched");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
