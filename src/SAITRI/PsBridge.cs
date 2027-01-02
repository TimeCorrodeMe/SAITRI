using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class PsLibrary
    {
        internal List<PsPreset> Items;
        internal string File,Message;
        internal bool Online,Running;
    }
    internal sealed class PsProgress
    {
        internal PsPreset Brush;
        internal string Error;
    }

    // Work against a single, already running Photoshop. Never launch it from a
    // gallery scan. Only the script embedded at build time is executable.
    internal static class PsBridge
    {
        private static readonly SemaphoreSlim Gate=new SemaphoreSlim(1,1);
        private static readonly string Cache=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"绘画软件","photoshop","实测图");
        private static readonly Lazy<string> Script=new Lazy<string>(delegate {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("AtriKeys.Photoshop.jsx"))
            using(var reader=new StreamReader(stream,Encoding.UTF8))return reader.ReadToEnd();
        });
        private static readonly ConditionalWeakTable<PsPreset,Binding> Bound=new ConditionalWeakTable<PsPreset,Binding>();
        private sealed class Binding
        {
            internal string Signature;
            internal int Process,Panel;
            internal bool Known;
        }
        private sealed class Tree
        {
            public string name {get;set;}
            public Tree[] children {get;set;}
            public Tree[] brushes {get;set;}
        }
        private sealed class Entry
        {
            internal string Name,Group;
            internal int Panel;
        }

        private static int PhotoshopId()
        {
            var all=Process.GetProcessesByName("Photoshop");
            try {return all.Length==0?0:all.Length==1?all[0].Id:-1;}
            finally {foreach(var p in all)p.Dispose();}
        }
        internal static bool Running {get{try{return PhotoshopId()!=0;}catch(Exception){return false;}}}
        private static string Run(int pid,string script,Func<bool> focused=null)
        {
            if(pid<=0||pid!=PhotoshopId())throw new InvalidOperationException("请只打开一份 Photoshop 并刷新画笔。");
            object app=null;
            try
            {
                app=Marshal.GetActiveObject("Photoshop.Application");
                if(pid!=PhotoshopId())throw new InvalidOperationException("Photoshop 已重启，请刷新。");
                if(focused!=null&&!focused())throw new OperationCanceledException();
                const BindingFlags flags=BindingFlags.Public|BindingFlags.Instance|BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding;
                return Convert.ToString(app.GetType().InvokeMember("DoJavaScript",flags,null,app,new object[]{script}),CultureInfo.InvariantCulture);
            }
            catch(COMException){throw new InvalidOperationException("暂时无法连接 Photoshop，请关闭弹窗并在就绪后刷新。");}
            catch(TargetInvocationException){throw new InvalidOperationException("Photoshop 正忙或脚本执行失败，请关闭弹窗后重试。");}
            finally {if(app!=null&&Marshal.IsComObject(app))Marshal.ReleaseComObject(app);}
        }
        private static string Call(int pid,object args,Func<bool> focused=null)
        {
            var job=new JavaScriptSerializer().Serialize(args).Replace("\u2028","\\u2028").Replace("\u2029","\\u2029");
            return Run(pid,Script.Value+"("+job+");",focused);
        }

        // Invoked only after filtering the exact Win32 canvas and matching a
        // manual entry. The application returns a Boolean, never document text.
        internal static Task<bool> DrawingAsync(int processId)
        {
            return Task.Run(delegate{
                if(!Gate.Wait(0))return false;
                try
                {
                    const string probe="(function(){try{if(!app.documents.length)return '0';return /^(paintbrushTool|pencilTool|colorReplacementBrushTool|wetBrushTool|eraserTool|backgroundEraserTool|magicEraserTool|smudgeTool|blurTool|sharpenTool|cloneStampTool|patternStampTool|eyedropperTool|gradientTool|bucketTool|marqueeRectTool|marqueeEllipTool|marqueeSingleRowTool|marqueeSingleColumnTool|lassoTool|polySelTool|magneticLassoTool|magicWandTool|quickSelectTool|objectSelectionTool|handTool|rotateViewTool|zoomTool|moveTool|dodgeTool|burnInTool|saturationTool)$/.test(app.currentTool)?'1':'0';}catch(e){return '0';}}());";
                    return Run(processId,probe)=="1";
                }
                catch(Exception){return false;}
                finally {Gate.Release();}
            });
        }
        private static string Hash(string data)
        {
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data))).Replace("-","").Substring(0,32);
        }
        private static string OriginalPath(PsPreset brush)
        {return Path.Combine(Cache,Hash("ps3-v1|"+brush.Key)+".png");}

        internal static string PreviewPath(PsPreset brush)
        {return brush.PreviewFile??OriginalPath(brush);}

        internal static HashSet<PsPreset> Measured(IList<PsPreset> brushes,CancellationToken token)
        {
            var result=new HashSet<PsPreset>();
            if(brushes.Count==0||!Directory.Exists(Cache))return result;
            var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string file in Directory.EnumerateFiles(Cache,"*.png"))
            {
                token.ThrowIfCancellationRequested();
                // Prefer the new, explicitly routed sample without discarding
                // an older free-standing PNG or relabeling its original stroke.
                var route=SampleRoute.FromFile(file);
                string key=route==null?file:file.Substring(0,file.Length-route.Suffix.Length)+".png";
                string previous;
                if(files.TryGetValue(key,out previous))
                {
                    // Only pay for file metadata when the brush has several trials.
                    int order=File.GetLastWriteTimeUtc(file).CompareTo(File.GetLastWriteTimeUtc(previous));
                    if(order<0||order==0&&(route==null||
                        previous!=key&&String.CompareOrdinal(file,previous)<0))continue;
                }
                files[key]=file;
            }
            if(files.Count!=0)foreach(var p in brushes)
            {
                token.ThrowIfCancellationRequested();
                if(files.TryGetValue(OriginalPath(p),out p.PreviewFile))result.Add(p);
            }
            return result;
        }

        private static void Flatten(Tree[] nodes,string group,List<Entry> items,ref int position)
        {
            if(nodes==null)return;
            foreach(var node in nodes)
            {
                // Panel indices count the group headings too. presetManager
                // numbers only leaves. Never substitute one index for the other.
                position++;
                if(node.children!=null)
                    Flatten(node.children,group.Length==0?node.name:group+" / "+node.name,items,ref position);
                else items.Add(new Entry{Name=node.name,Group=group,Panel=position});
            }
        }
        private static void Merge(PsLibrary library,string response,int process)
        {
            var fields=response.Split(new[]{'\n'},3);
            if(fields.Length!=3||!fields[0].StartsWith("OK|",StringComparison.Ordinal))throw new InvalidDataException();
            var signature=fields[0].Substring(3);
            var names=fields[1].Length==0?new string[0]:fields[1].Split('|').Select(Uri.UnescapeDataString).ToArray();
            var panels=new List<Entry>();
            if(fields[2].Length>0)try
            {
                var tree=new JavaScriptSerializer{MaxJsonLength=16777216,RecursionLimit=80}.Deserialize<Tree>(fields[2]);
                int slot=0;Flatten(tree.brushes,"",panels,ref slot);
            }
            catch(Exception){panels.Clear();}
            bool mapped=panels.Select(p=>p.Name).SequenceEqual(names);
            var saved=library.Items.ToLookup(p=>p.Name);
            var repeated=new HashSet<string>(names.GroupBy(n=>n).Where(g=>g.Count()>1).Select(g=>g.Key));
            bool exact=mapped&&library.Items.Select(p=>p.Name).SequenceEqual(names)&&
                library.Items.Select(p=>p.Group).SequenceEqual(panels.Select(p=>p.Group));
            // After a reorder the panel slot identifies the live brush only.
            // Reuse saved settings for duplicates only on a one-to-one path match.
            var savedGroups=mapped&&!exact?library.Items.ToLookup(p=>new{p.Name,p.Group}):null;
            var liveGroups=mapped&&!exact?panels.ToLookup(p=>new{p.Name,p.Group}):null;
            var live=new List<PsPreset>();
            for(int i=0;i<names.Length;i++)
            {
                string name=names[i],group=mapped?panels[i].Group:"";
                bool duplicate=repeated.Contains(name);
                PsPreset match=null;
                if(exact)match=library.Items[i];
                else if(!duplicate&&saved[name].Count()==1)match=saved[name].First();
                else if(mapped)
                {
                    var path=new{Name=name,Group=group};
                    if(savedGroups[path].Count()==1&&liveGroups[path].Count()==1)match=savedGroups[path].First();
                }
                var p=match??new PsPreset{Name=name,Key=Hash("live|"+process+"|"+signature+"|"+i+"|"+name)};
                p.LiveOnly=match==null;
                if(mapped)p.Group=group;
                p.Index=i+1;
                Bound.Add(p,new Binding{Signature=signature,Process=process,Known=match!=null,
                    Panel=duplicate?(mapped?panels[i].Panel:-1):0});
                live.Add(p);
            }
            library.Items=live;
            library.Online=true;
            library.Message="点笔名选笔。实测在 Photoshop 临时文档中进行，使用模拟压力。";
        }
        // The foreground canvas already identifies its owner. Enumerating all
        // processes here stalls the first input sample. Run still checks for
        // a single, matching Photoshop instance before issuing any command.
        internal static bool IsCurrent(PsLibrary library,uint canvasOwner)
        {
            Binding binding;
            return library.Online&&library.Items!=null&&library.Items.Count>0&&
                canvasOwner!=0&&Bound.TryGetValue(library.Items[0],out binding)&&binding.Process==canvasOwner;
        }

        internal static Task<PsLibrary> ReadAsync(CancellationToken token)
        {
            return Task.Run(delegate {
                string file;
                var list=PsCatalog.Load(out file);
                var library=new PsLibrary{Items=list,File=file,Message="已读取本地预设。打开 Photoshop 后可选笔和实测。"};
                token.ThrowIfCancellationRequested();
                int pid=PhotoshopId();
                if(pid==0)return library;
                library.Running=true;
                Gate.Wait(token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    Merge(library,Call(pid,new {op="read"}),pid);
                }
                catch(OperationCanceledException){throw;}
                catch(Exception e){library.Message=e is InvalidOperationException?e.Message:"暂时无法读取实时目录，已显示本地预设。请稍后刷新。";}
                finally{Gate.Release();}
                return library;
            },token);
        }

        private static string Perform(PsPreset p,string output,SampleRoute route=null,Func<bool> focused=null)
        {
            Binding binding;
            if(!Bound.TryGetValue(p,out binding))throw new InvalidOperationException("请刷新 Photoshop 画笔后再试。");
            if(binding.Panel<0)return "无法区分同名预设，已取消操作。";
            int width=SampleRoute.TrialSize(p,route);
            string[] colors={"4963CC","257E84","A94777","7954BA","315B93","B65B43"};
            string response=Call(binding.Process,new {op=output==null?"select":"render",output=output,
                name=p.Name,index=p.Index,panel=binding.Panel,tool=p.Tool,sample=p.SampleId,
                strokes=route==null?null:route.PhotoshopPoints(),
                known=binding.Known,signature=binding.Signature,width=width,ink=colors[(p.Index-1)%colors.Length]},focused);
            if(response.StartsWith("OK|",StringComparison.Ordinal))return null;
            if(response.StartsWith("ERROR|",StringComparison.Ordinal))return response.Substring(6);
            throw new InvalidOperationException(response.StartsWith("STOP|",StringComparison.Ordinal)?response.Substring(5):"Photoshop 未确认本次操作。");
        }
        internal static string ToolName(string tool)
        {
            switch(tool)
            {
                case "eraserTool":return "橡皮擦";
                case "smudgeTool":return "涂抹";
                case "wetBrushTool":return "混合器画笔";
                case "pencilTool":return "铅笔";
                default:return "画笔";
            }
        }

        internal static OrbitBorrow Borrow(PsLibrary library,OrbitBrush target,Func<bool> ready)
        {
            var p=target.Eraser?library.Items.FirstOrDefault():target.Ps;
            Binding binding;
            if(p==null||!Bound.TryGetValue(p,out binding)||!target.Eraser&&binding.Panel<0)
                throw new InvalidOperationException("无法确定画笔，请刷新 Photoshop 画笔库。");
            if(!Gate.Wait(0))throw new InvalidOperationException("Photoshop 正忙，请稍后再试。");
            try
            {
                var response=Call(binding.Process,new {op="borrow",nativeEraser=target.Eraser,
                    name=p.Name,index=p.Index,panel=binding.Panel,tool=p.Tool,sample=p.SampleId,
                    signature=binding.Signature},ready);
                if(!response.StartsWith("LOAN|",StringComparison.Ordinal))
                    throw new InvalidOperationException(response.StartsWith("ERROR|",StringComparison.Ordinal)?
                        response.Substring(6):"未能确认 Photoshop 画笔，请刷新后重试。");
                string state=response.Substring(5);
                var fields=state.Split('|');
                if(fields.Length!=5)throw new InvalidOperationException("未能保存原画笔参数。");
                return new OrbitBorrow{Original=ToolName(fields[1]),Return=active=>{
                    if(!Gate.Wait(0))return false;
                    try{return Call(binding.Process,new {op="return",state=state},active)=="RESTORED";}
                    finally{Gate.Release();}
                }};
            }
            finally{Gate.Release();}
        }

        // Palette selections must never wait behind a batch render and fire
        // much later over a different document, dialog or focused control.
        internal static Task SelectOnCanvasAsync(PsPreset brush,Func<bool> focused)
        {
            return Task.Run(delegate{
                if(!Gate.Wait(0))throw new InvalidOperationException("Photoshop 正忙，请稍后再试。");
                try
                {
                    if(!focused())throw new OperationCanceledException();
                    var error=Perform(brush,null,null,focused);
                    if(error!=null)throw new InvalidOperationException(error);
                }
                finally{Gate.Release();}
            });
        }

        internal static Task SelectAsync(PsPreset brush,CancellationToken token)
        {
            return Task.Run(delegate{
                Gate.Wait(token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    var error=Perform(brush,null);
                    if(error!=null)throw new InvalidOperationException(error);
                }
                finally{Gate.Release();}
            },token);
        }
        internal static Task RenderAsync(IList<PsPreset> brushes,IProgress<PsProgress> progress,CancellationToken token)
        {
            return RenderRouteAsync(brushes,progress,token,null);
        }

        internal static Task RenderRouteAsync(IList<PsPreset> brushes,IProgress<PsProgress> progress,CancellationToken token,SampleRoute selected)
        {
            return Task.Run(delegate{
                Gate.Wait(token);
                try
                {
                    Directory.CreateDirectory(Cache);
                    foreach(var p in brushes)
                    {
                        token.ThrowIfCancellationRequested();
                        var route=selected??SampleRoute.ForPhotoshop(p);
                        string target=OriginalPath(p),temporary=Path.Combine(Cache,"trial-"+Guid.NewGuid().ToString("N")+".png");
                        if(route!=null)target=Path.ChangeExtension(target,route.Suffix);
                        string error;
                        try
                        {
                            error=Perform(p,temporary,route);
                            if(error==null)
                            {
                                using(var stream=File.OpenRead(temporary))
                                {
                                    var png=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
                                    if(png.Frames.Count!=1||png.Frames[0].PixelWidth!=880||png.Frames[0].PixelHeight!=352)
                                        throw new InvalidDataException("Photoshop 输出尺寸异常。");
                                }
                                if(File.Exists(target))File.Replace(temporary,target,null);else File.Move(temporary,target);
                                p.PreviewFile=target;
                            }
                        }
                        finally{if(File.Exists(temporary))File.Delete(temporary);}
                        if(progress!=null)progress.Report(new PsProgress{Brush=p,Error=error});
                    }
                }
                finally{Gate.Release();}
            },token);
        }
    }
}
