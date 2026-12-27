using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AtriKeys
{
    // Requests are made on demand. No local paths, preferences, brush names
    // or installed version are sent to the release feed.
    internal sealed class ReleasePackage
    {
        private const string Project="TimeCorrodeMe/SAITRI";
        private const string Feed="https://api.github.com/repos/"+Project+"/releases/latest";
        private const int MaxMetadata=1024*1024;
        internal const int Limit=128*1024*1024;
        internal readonly Version Version;
        internal readonly bool Installed;
        internal readonly string Url,Notes;
        internal readonly int Bytes;
        internal string Name {get{return Installed?"SATRI-Setup.exe":"SATRI-Portable.zip";}}
        internal string Size {get{return (Bytes/1048576.0).ToString("0.0")+" MB";}}

        private sealed class Asset
        {
            public string name {get;set;}
            public string browser_download_url {get;set;}
            public int size {get;set;}
        }
        private sealed class Release
        {
            public string tag_name {get;set;}
            public string body {get;set;}
            public bool? draft {get;set;}
            public bool? prerelease {get;set;}
            public Asset[] assets {get;set;}
        }

        private ReleasePackage(Version version,bool installed,string notes,Asset asset)
        {
            Version=version;Installed=installed;Notes=notes;
            if(asset!=null){Url=asset.browser_download_url;Bytes=asset.size;}
        }

        internal static ReleasePackage Parse(string text,bool installed)
        {
            var info=new JavaScriptSerializer{MaxJsonLength=MaxMetadata}.Deserialize<Release>(text);
            Version version;
            if(info==null||info.draft!=false||info.prerelease!=false||String.IsNullOrEmpty(info.tag_name)||
                !Version.TryParse(info.tag_name.Substring(1),out version)||version.Build<0||version.Revision>=0||
                info.tag_name!="v"+version.ToString(3))
                throw new InvalidDataException("没有可识别的正式版本，请稍后再试。");
            string name=installed?"SATRI-Setup.exe":"SATRI-Portable.zip";
            string url="https://github.com/"+Project+"/releases/download/"+info.tag_name+"/"+name;
            var found=(info.assets??new Asset[0]).Where(a=>a!=null&&a.name==name).ToArray();
            Asset asset=found.Length==1&&found[0].browser_download_url==url&&found[0].size>0&&found[0].size<=Limit?
                found[0]:null;
            string body=(info.body??"").Replace("\r","").Trim();
            if(body.Length>8192)body=body.Substring(0,8192)+"…";
            body=Regex.Replace(body,@"!?\[([^\]\n]*)\]\([^)]+\)","$1");
            body=Regex.Replace(body,@"(?m)^#{1,6} +","").Replace("**","").Replace("\x60","");
            body=Regex.Replace(body,@"(?m)^[-*] +","• ");
            return new ReleasePackage(version,installed,body,asset);
        }

        internal static ReleasePackage Check(bool installed,CancellationToken token)
        {
            using(var buf=new MemoryStream())
            {
                Transfer(Feed,buf,0,token,null);
                return Parse(Encoding.UTF8.GetString(buf.ToArray()),installed);
            }
        }

        internal string Download(CancellationToken token,IProgress<double> progress)
        {
            if(Url==null)throw new InvalidDataException("这一版尚未提供对应的下载包。");
            string folder=Path.Combine(Path.GetTempPath(),"SAITRI","Updates",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,Name);
            try
            {
                using(var dest=new FileStream(file+".part",FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    Transfer(Url,dest,Bytes,token,progress);
                token.ThrowIfCancellationRequested();
                File.Move(file+".part",file);
                return file;
            }
            catch
            {
                Discard(file+".part");
                throw;
            }
        }

        internal static void Discard(string file)
        {
            if(String.IsNullOrEmpty(file))return;
            try
            {
                File.Delete(file);
                Directory.Delete(Path.GetDirectoryName(file),false);
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }

        private static void Transfer(string url,Stream output,int expected,CancellationToken token,IProgress<double> progress)
        {
            token.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.UserAgent="SAITRI-Update-Check";
            request.Accept=expected==0?"application/vnd.github+json":"application/octet-stream";
            request.Timeout=20000;request.ReadWriteTimeout=30000;
            request.MaximumAutomaticRedirections=5;
            using(token.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var stream=response.GetResponseStream())
            {
                var from=response.ResponseUri;
                if(response.StatusCode!=HttpStatusCode.OK||from.Scheme!="https"||
                    (expected==0?from.Host!="api.github.com":from.Host!="github.com"&&
                        !from.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("下载地址与发布仓库不一致。");
                if(expected!=0&&response.ContentLength>=0&&response.ContentLength!=expected)
                    throw new InvalidDataException("下载大小与发布记录不一致，请重新检查更新。");
                var buffer=new byte[81920];
                int count,total=0,last=-1;
                while((count=stream.Read(buffer,0,buffer.Length))!=0)
                {
                    token.ThrowIfCancellationRequested();
                    total+=count;
                    if(total>(expected==0?MaxMetadata:expected))throw new InvalidDataException("下载内容超过预期大小。");
                    output.Write(buffer,0,count);
                    if(progress==null||expected==0)continue;
                    int percent=(int)(100.0*total/expected);
                    if(percent>last){last=percent;progress.Report(total/(double)expected);}
                }
                token.ThrowIfCancellationRequested();
                if(expected!=0&&total!=expected)throw new InvalidDataException("下载中断，请重新下载。");
            }
        }
    }
}
