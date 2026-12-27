using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace AtriKeys
{
    // The portable edition has no service or elevation step. A new program
    // file is prepared on the same volume, then placed last, after the WPF
    // session has saved its state and released file handles.
    internal sealed class ReleaseInstall
    {
        internal static readonly string[] Files={"使用说明.txt","LICENSE-Keyline.txt","LICENSE-PixiJS.txt",
            "LICENSE-WebView2.txt","NOTICE-WebView2.txt","OFL-MaoKen-TangYuan.txt","SAITRI.exe"};
        private const string Uninstaller="Uninstall.exe";
        private const string Registration=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SAITRI";
        internal readonly ReleasePackage Package;
        internal readonly string Folder,Download;
        internal string Backup {get;private set;}
        private string prepared;

        internal ReleaseInstall(ReleasePackage package,string folder,string download)
        {
            Package=package;
            Folder=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
            Download=download;
        }

        private static bool IsRemover(string folder)
        {
            string path=Path.Combine(folder,Uninstaller);
            return File.Exists(path)&&FileVersionInfo.GetVersionInfo(path).ProductName=="SAITRI";
        }

        internal static bool Installed(string folder)
        {
            if(!IsRemover(folder))return false;
            using(var key=Registry.CurrentUser.OpenSubKey(Registration))
            {
                string path=key==null?null:key.GetValue("InstallLocation") as string;
                return MatchInstallation(folder,path);
            }
        }

        internal static bool MatchInstallation(string folder,string registered)
        {
            if(!IsRemover(folder))return false;
            if(!String.IsNullOrEmpty(registered)&&String.Equals(Path.GetFullPath(folder).TrimEnd('\\'),
                Path.GetFullPath(registered).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return true;
            throw new InvalidOperationException("安装位置与系统记录不一致，请用安装程序重新选择原目录。");
        }

        private static void CheckProduct(string file,Version version,bool installer)
        {
            var info=FileVersionInfo.GetVersionInfo(file);
            string original=installer?"SAITRI-"+version+"-Windows-Setup.exe":"SAITRI.exe";
            if(info.ProductName!="SAITRI"||info.OriginalFilename!=original||info.ProductVersion!=version.ToString()||
                info.FileMajorPart!=version.Major||info.FileMinorPart!=version.Minor||info.FileBuildPart!=version.Build)
                throw new InvalidDataException("程序名称或版本与发布信息不一致，请重新下载。");
            if(!installer)CheckAssembly(file,version);
        }

        private static void CheckAssembly(string file,Version version)
        {
            var name=AssemblyName.GetAssemblyName(file);
            if(name.Name!="SAITRI"||name.Version!=new Version(version.Major,version.Minor,version.Build,0))
                throw new InvalidDataException("便携程序名称或版本与发布信息不一致。");
        }

        internal void Prepare(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(new FileInfo(Download).Length!=Package.Bytes)throw new InvalidDataException("下载包大小有变化，请重新下载。");
            if(Package.Installed){CheckProduct(Download,Package.Version,true);return;}
            prepared=Path.Combine(Folder,"Backups",".准备更新-"+Guid.NewGuid().ToString("N"));
            try
            {
                using(var file=File.OpenRead(Download))
                using(var archive=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    var entries=Files.Select(name=>archive.GetEntry("SAITRI/"+name)).ToList();
                    if(archive.Entries.Count!=Files.Length||entries.Any(e=>e==null||e.Length<=0||e.Length>ReleasePackage.Limit)||
                        entries.Sum(e=>e.Length)>ReleasePackage.Limit)
                        throw new InvalidDataException("便携包文件清单有变化，请改用新版完整包。");
                    Directory.CreateDirectory(prepared);
                    for(int i=0;i<Files.Length;i++)
                    {
                        token.ThrowIfCancellationRequested();
                        using(var from=entries[i].Open())
                        using(var to=new FileStream(Path.Combine(prepared,Files[i]),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        {
                            from.CopyTo(to);
                            if(to.Length!=entries[i].Length)throw new InvalidDataException("便携包不完整，请重新下载。");
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                CheckProduct(Path.Combine(prepared,"SAITRI.exe"),Package.Version,false);
            }
            catch { ClearStage();throw; }
        }

        private void ClearStage()
        {
            if(prepared==null||!Directory.Exists(prepared))return;
            try
            {
                foreach(string name in Files)File.Delete(Path.Combine(prepared,name));
                Directory.Delete(prepared,false);
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            prepared=null;
        }

        internal void Discard()
        {
            ClearStage();
            ReleasePackage.Discard(Download);
        }

        internal void CheckReady()
        {
            string app=Path.Combine(Folder,"SAITRI.exe");
            if(!File.Exists(app)||FileVersionInfo.GetVersionInfo(app).ProductName!="SAITRI")
                throw new InvalidOperationException("找不到原程序，请检查更新目录。");
            var old=AssemblyName.GetAssemblyName(app).Version;
            if(old==null||new Version(old.Major,old.Minor,old.Build)>=Package.Version)
                throw new InvalidOperationException("当前版本已经更新，请重新启动。");
            if(Package.Installed)
            {
                if(!IsRemover(Folder)||new FileInfo(Download).Length!=Package.Bytes)
                    throw new InvalidDataException("安装程序或原安装位置已变化，请重新检查。");
                CheckProduct(Download,Package.Version,true);
            }
            else
            {
                if(IsRemover(Folder))throw new InvalidOperationException("请使用安装版更新此目录。");
                if(prepared==null||Files.Any(n=>!File.Exists(Path.Combine(prepared,n))))
                    throw new InvalidDataException("更新准备文件不完整，请重新下载。");
                CheckProduct(Path.Combine(prepared,"SAITRI.exe"),Package.Version,false);
            }
            foreach(string name in Files)
            {
                string file=Path.Combine(Folder,name);
                if(Directory.Exists(file))throw new IOException("更新目录中有同名文件夹。");
                if(name!="SAITRI.exe"&&File.Exists(file))
                    using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){}
            }
        }

        internal string Apply()
        {
            CheckReady();
            string prefix=Path.Combine(Folder,"Backups","更新至"+Package.Version+"前-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Backup=prefix;
            for(int n=2;Directory.Exists(Backup)||File.Exists(Backup);n++)Backup=prefix+"-"+n;
            Directory.CreateDirectory(Backup);
            if(Package.Installed)
            {
                // The normal installer owns uninstall registration, Start menu
                // and desktop shortcuts. Keep a local copy before handing off.
                foreach(string name in Files.Concat(new[]{Uninstaller}))
                {
                    string source=Path.Combine(Folder,name);
                    if(File.Exists(source))File.Copy(source,Path.Combine(Backup,name));
                }
                return Download;
            }
            var moves=new Stack<KeyValuePair<string,string>>();
            Action<string,string> move=delegate(string from,string to){
                File.Move(from,to);
                moves.Push(new KeyValuePair<string,string>(from,to));
            };
            try
            {
                foreach(var name in Files)
                {
                    string path=Path.Combine(Folder,name);
                    if(File.Exists(path))move(path,Path.Combine(Backup,name));
                    move(Path.Combine(prepared,name),path);
                }
                // Windows can still return this process's original version
                // resource at its launch path. The staged file was checked
                // above. Reopen the managed manifest from disk after moving.
                CheckAssembly(Path.Combine(Folder,"SAITRI.exe"),Package.Version);
            }
            catch
            {
                bool complete=true;
                foreach(var pair in moves)
                {
                    try{File.Move(pair.Value,pair.Key);}
                    catch(IOException){complete=false;}
                    catch(UnauthorizedAccessException){complete=false;}
                }
                if(!complete)throw new IOException("无法完整恢复，原程序备份在 "+Backup);
                throw;
            }
            Discard();
            return Path.Combine(Folder,"SAITRI.exe");
        }
    }
}
