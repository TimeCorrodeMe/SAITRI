using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Win32;

namespace SaitriSetup
{
    // Only the files distributed with SAITRI belong to this installer.
    internal sealed class Deployment
    {
        internal const string Title="SAITRI";
        internal static readonly string[] Payload={
            "SAITRI.exe","使用说明.txt","LICENSE-Keyline.txt","LICENSE-PixiJS.txt",
            "LICENSE-WebView2.txt","NOTICE-WebView2.txt","OFL-MaoKen-TangYuan.txt"
        };
        const string Uninstaller="Uninstall.exe";
        const string UninstallKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SAITRI";
        const string AutostartKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal string Folder {get;private set;}
        internal readonly string Menu,Desktop;
        readonly Action<bool,string> registration;
        internal Action<double,string> Progress;
        internal string Application { get {return Path.Combine(Folder,Payload[0]);} }
        internal string Remover { get {return Path.Combine(Folder,Uninstaller);} }
        internal string Guide { get {return Path.Combine(Folder,Payload[1]);} }
        internal bool Installed { get {return InstalledAt(Folder);} }

        internal Deployment(string folder,string menu,string desktop,Action<bool,string> registration)
        {
            Folder=folder;
            Menu=menu;
            Desktop=desktop;
            this.registration=registration;
        }

        static bool InstalledAt(string folder)
        {
            string remover=Path.Combine(folder,Uninstaller);
            return File.Exists(remover)&&FileVersionInfo.GetVersionInfo(remover).ProductName==Title;
        }

        internal static string Installation(string fallback,string registered)
        {
            // Earlier installers also wrote InstallLocation. Ignore stale registrations.
            return !String.IsNullOrEmpty(registered)&&InstalledAt(registered)?registered:fallback;
        }

        internal static Deployment Current(string folder)
        {
            if(folder==null)
            {
                var fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Title);
                using(var key=Registry.CurrentUser.OpenSubKey(UninstallKey))
                    folder=Installation(fallback,key==null?null:key.GetValue("InstallLocation") as string);
            }
            return new Deployment(folder,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Title),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),null);
        }

#if REMOVE
        internal static string RemovalFolder(string original)
        {
            string folder=Path.GetDirectoryName(original);
            if(String.IsNullOrEmpty(folder)||!Same(Path.GetFileName(original),Uninstaller)||!InstalledAt(folder))
                throw new IOException("找不到 SAITRI 安装目录，请从原安装位置运行卸载程序。");
            return folder;
        }
#else
        internal void SelectFolder(string value)
        {
            string path=value.Trim().Trim('"').Replace('/',Path.DirectorySeparatorChar);
            if(path.StartsWith("%",StringComparison.Ordinal))path=Environment.ExpandEnvironmentVariables(path);
            string root=Path.GetPathRoot(path);
            if(String.IsNullOrEmpty(root)||root.Length<3||path.IndexOfAny(new[]{'*','?'})>=0)
                throw new ArgumentException(@"请填写完整的安装目录，例如 D:\绘画工具\SAITRI。");
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            if(full.Length<=Path.GetPathRoot(full).Length)
                throw new ArgumentException("请在磁盘内选择或新建一个专用文件夹。");
            Folder=full;
        }
#endif
        void Register(bool install)
        {
            if(registration!=null){registration(install,Folder);return;}
            var command="\""+Remover+"\"";
            if(install)
            {
                using(var key=Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    key.SetValue("DisplayName",Title);
                    key.SetValue("DisplayVersion",Build.Version);
                    key.SetValue("Publisher","SAITRI");
                    key.SetValue("InstallLocation",Folder);
                    key.SetValue("DisplayIcon","\""+Application+"\",0");
                    key.SetValue("UninstallString",command);
                    key.SetValue("NoModify",1,RegistryValueKind.DWord);
                    key.SetValue("NoRepair",1,RegistryValueKind.DWord);
                }
                return;
            }
            using(var run=Registry.CurrentUser.OpenSubKey(AutostartKey,true))
                if(run!=null && Same(run.GetValue("SAITRI") as string,"\""+Application+"\" --background"))
                    run.DeleteValue("SAITRI",false);
            bool mine;
            using(var key=Registry.CurrentUser.OpenSubKey(UninstallKey))
                mine=key!=null&&Same(key.GetValue("UninstallString") as string,command);
            if(mine)Registry.CurrentUser.DeleteSubKey(UninstallKey,false);
        }

        static bool Same(string a,string b) {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}

        void CheckClosed()
        {
            if(!File.Exists(Application))return;
            foreach(var p in Process.GetProcessesByName("SAITRI"))
            using(p)
            {
                if(p.SessionId==Process.GetCurrentProcess().SessionId&&!p.HasExited&&Same(p.MainModule.FileName,Application))
                    throw new IOException("请先从系统托盘退出正在运行的版本，然后重试。");
            }
        }

        internal bool? DesktopChoice()
        {
            if(String.IsNullOrEmpty(Desktop))return null;
            string file=Path.Combine(Desktop,Title+".lnk");
            if(!File.Exists(file))return !Installed;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            if(!Same((string)shell.CreateShortcut(file).TargetPath,Application))return null;
            return true;
        }

        private void Link(dynamic shell,bool add,string parent,string caption,string target)
        {
            var file=Path.Combine(parent,caption+".lnk");
            if(!add&&!File.Exists(file))return;
            dynamic shortcut=shell.CreateShortcut(file);
            if(File.Exists(file)&&!Same((string)shortcut.TargetPath,target))return;
            if(!add){File.Delete(file);return;}
            shortcut.TargetPath=target;
            shortcut.WorkingDirectory=Folder;
            shortcut.Arguments="";
            shortcut.Description=caption;
            shortcut.IconLocation=(target==Remover?Remover:Application)+",0";
            shortcut.Save();
        }

        void Shortcuts(bool add,bool desktop)
        {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            if(add)Directory.CreateDirectory(Menu);
            Link(shell,add,Menu,Title,Application);
            Link(shell,add,Menu,"使用说明",Guide);
            Link(shell,add,Menu,"卸载 "+Title,Remover);
            if(Desktop.Length>0)Link(shell,add&&desktop,Desktop,Title,Application);
            if(!add)RemoveEmptyFolder(Menu);
        }

        static void RemoveEmptyFolder(string dir)
        {
            if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }

        void Report(double fraction,string action)
        {
            var notify=Progress;
            if(notify!=null)notify(fraction,action);
        }

        // Check every distributed file before changing any shortcuts or files.
        void CheckFiles(bool fresh=false)
        {
            Report(0,"检查文件占用");
            CheckClosed();
            foreach(string name in Payload.Concat(new[]{Uninstaller}))
            {
                string file=Path.Combine(Folder,name);
                if(fresh&&(File.Exists(file)||Directory.Exists(file)))
                    throw new IOException("目录中已有同名文件，请换一个专用文件夹。");
                if(File.Exists(file))
                    using(File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
            }
        }

#if !REMOVE
        internal void Install(bool desktop)
        {
            bool update=Installed;
            CheckFiles(!update);
            Directory.CreateDirectory(Folder);
            var assembly=typeof(Deployment).Assembly;
            Report(.05,"解压程序文件");
            using(var input=assembly.GetManifestResourceStream("Portable.zip"))
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read))
            {
                var entries=Payload.Select(file=>zip.GetEntry("SAITRI/"+file)).ToArray();
                long total=entries.Sum(entry=>entry.Length),written=0;
                var buffer=new byte[81920];
                // Extraction uses 80% of the bar. Notify at most once per 4% change.
                double last=.05;
                foreach(var entry in entries)
                {
                    using(var original=entry.Open())
                    using(var output=File.Create(Path.Combine(Folder,entry.Name)))
                    {
                        int read;
                        while((read=original.Read(buffer,0,buffer.Length))>0)
                        {
                            output.Write(buffer,0,read);
                            written+=read;
                            double fraction=.05+.8*written/total;
                            if(fraction-last>=.04&&written<total)
                            {
                                last=fraction;
                                Report(fraction,"解压程序文件");
                            }
                        }
                    }
                }
            }
            Report(.85,"写入卸载程序");
            using(var input=assembly.GetManifestResourceStream(Uninstaller))
            using(var output=File.Create(Remover))input.CopyTo(output);
            Report(.90,"登记应用信息");
            Register(true);
            Report(.95,"设置快捷方式");
            Shortcuts(true,desktop);
            Report(1,update?"更新完成":"安装完成");
        }
#endif
        internal void Remove()
        {
            CheckFiles();
            Report(.10,"移除快捷方式");
            Shortcuts(false,false);
            for(int i=0;i<Payload.Length;i++)
            {
                Report(.20+.60*i/Payload.Length,"移除程序文件");
                File.Delete(Path.Combine(Folder,Payload[i]));
            }
            Report(.80,"移除应用信息");
            Register(false);
            Report(.90,"清理安装目录");
            File.Delete(Remover);
            RemoveEmptyFolder(Folder);
            Report(1,"卸载完成");
        }
    }
}
