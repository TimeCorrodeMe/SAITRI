using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class PsGalleryTests
{
    static int[] Pixels(BitmapSource b)
    {
        return (int[])Call(App("InkPlan"),"Pixels",b);
    }

    static void TestRouteReplay(BitmapSource b,string label)
    {
        var motion=Call(App("SampleRoute"),"Replay",b);
        Check(motion!=null,label+" has a multi-stroke replay");
        var pixels=Pixels(b);
        var start=Pixels((BitmapSource)Call(motion,"Frame",0d));
        var mid=Pixels((BitmapSource)Call(motion,"Frame",.45));
        var end=Pixels((BitmapSource)Call(motion,"Frame",1d));
        Check(start.All(p=>p==-1)&&!mid.SequenceEqual(start)&&!mid.SequenceEqual(end)&&end.SequenceEqual(pixels),
            label+" white start, moving frame and identical endpoint");
    }

    static void SampleRoutes()
    {
        // A small, deterministic paper tile exercises the actual texture sampler.
        var profile=New("SaiProfile");
        profile.GetType().GetProperty("SettingsPath",Flags).SetValue(profile,Directory.GetCurrentDirectory(),null);
        Directory.CreateDirectory("brushtex");
        var grit=new byte[128*128];
        new Random(18).NextBytes(grit);
        var bmp=new BmpBitmapEncoder();
        bmp.Frames.Add(BitmapFrame.Create(BitmapSource.Create(128,128,96,96,PixelFormats.Gray8,null,grit,128)));
        using(var file=File.Create(Path.Combine("brushtex","synthetic.bmp")))bmp.Save(file);
        var routes=App("SampleRoute");
        var pen=New("PsPreset");
        Set(pen,"Name","Pink soft round");
        Check(Call(routes,"ForPhotoshop",pen)==null,"unclassified Photoshop brushes keep the single sweep");
        Set(pen,"Tool","eraserTool");Set(pen,"Name","Pencil eraser");
        Check(Call(routes,"ForPhotoshop",pen)==null,"erasers keep their prepared backdrop");
        Set(pen,"Tool","paintbrushTool");
        foreach(var label in new[]{"快乐 HB","硬心铅笔","炭筆"})
        {
            Set(pen,"Name",label);
            Check((int)Call(routes,"TrialSize",pen,Call(routes,"ForPhotoshop",pen))==32,
                label+" uses a narrower diameter to separate hatch marks");
        }
        Set(pen,"Name","上墨（粗和细）");
        Check((int)Call(routes,"TrialSize",pen,Call(routes,"ForPhotoshop",pen))==36&&
              (int)Call(App("StudioWindow"),"PsTrialSize",pen)==68,
            "new ink setting does not relabel an existing standard sweep");
        var names=new[]{"勾线","铅笔","水彩","分束发丝","眼线笔","流星喷溅"};
        var labels=new[]{"arc","hatch","wash","hair","lash","streak"};
        var tools=new[]{"pencil","pencil","water","pencil","pencil","scatter"};
        var presets=(Array)App("BrushPath").GetField("Presets",Flags).GetValue(null);
        Check(presets.Length==7,"seven paths available to both the editor and comparison page");
        for(int index=0;index<presets.Length;index++)
        {
            var packets=(System.Collections.IList)Call(App("PenPacket"),"Preset",index);
            var data=(string)Call(App("PenPacket"),"Save",packets);
            Action<double,double,double> range=(x,y,p)=>{
                if(!(p>=0&&p<=1))throw new InvalidOperationException("Pressure outside 0..1");
            };
            Call(presets.GetValue(index),"Trace",1.0,range,range);
            var restored=Call(App("PenPacket"),"Read",data);
            var times=packets.Cast<object>().Select(p=>(int)Field(p,"Time")).ToArray();
            int count=packets.Cast<object>().Count(p=>(bool)Field(p,"Begin"));
            Check(count==new[]{1,1,9,5,3,4,3}[index]&&times.First()==0&&times.Last()==1540&&
                times.SequenceEqual(times.OrderBy(t=>t))&&(string)Call(App("PenPacket"),"Save",restored)==data,
                "recording preserves lifts, pressure and time for path "+index);
            if(index==4)
            {
                var pressure=new List<ushort>();
                foreach(var p in packets)
                {
                    if((bool)Field(p,"Begin"))pressure.Add(0);
                    pressure[pressure.Count-1]=Math.Max(pressure.Last(),(ushort)Field(p,"Force"));
                }
                Check(pressure[0]>pressure[1]&&pressure[1]>pressure[2],"hair detail stroke uses the lightest pressure");
            }
        }
        var bridge=App("PsBridge");
        for(int i=0;i<names.Length;i++)
        {
            Set(pen,"Name",names[i]);Set(pen,"Key","path"+i);Set(pen,"PreviewFile",null);
            var route=Call(routes,"ForPhotoshop",pen);
            var points=(int[][][])Call(route,"PhotoshopPoints");
            Check(points.Length==new[]{1,9,5,3,4,3}[i]&&points.All(row=>row.All(p=>p.Length==6&&
                p[0]>0&&p[0]<880&&p[1]>0&&p[1]<352)),labels[i]+" valid anchors in the temporary document");
            var tool=New("SaiTool");
            Set(tool,"Kind",tools[i]);Set(tool,"Name",names[i]);
            Set(tool,"Parameters",new Dictionary<string,string>{{"texval",i==1?"78":"14"}});
            if(i>0)Set(tool,"Texture","synthetic");
            Set(tool,"Density",new[]{90,94,47,98,95,90}[i]);Set(tool,"MinSize",3);
            Set(tool,"Size",new[]{14d,14d,54d,12d,17d,19d}[i]);
            Check(Call(routes,"ForSai",tool)==route,labels[i]+" common path in Photoshop and SAI parameter simulation");
            var b=(BitmapSource)Call(App("ParametricStroke"),"Render",profile,tool);
            Check(b.IsFrozen&&Pixels(b).Any(p=>p!=-1),labels[i]+" simulated ink");
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            var stream=new MemoryStream();png.Save(stream);
            var bytes=stream.ToArray();
            File.WriteAllBytes("simulated-"+labels[i]+".png",bytes);
            Set(tool,"Size",260d);Set(tool,"MinSize",100);
            var broad=(BitmapSource)Call(App("ParametricStroke"),"Render",profile,tool);
            int w=broad.PixelWidth,h=broad.PixelHeight;
            Check(Pixels(broad).Where((p,j)=>j/w==0||j/w==h-1||j%w==0||j%w==w-1).All(p=>p==-1),
                labels[i]+" preserves the edges of a constant-width broad tip");
            if(i==0)continue;
            TestRouteReplay(b,labels[i]+" simulation");
            var replay=Call(routes,"Replay",b);
            var visits=(int[])Field(Field(replay,"plan"),"Visits");
            Func<int,int,int> at=(x,y)=>visits[y*b.PixelWidth+x]&4095;
            Func<int,int,int> knot=(row,pos)=>at((int)Math.Round(points[row][pos][0]*540.0/880),
                (int)Math.Round(points[row][pos][1]*234.0/352));
            if(i==1)Check(knot(0,2)>0&&knot(0,2)<knot(1,2)&&knot(1,2)<knot(2,2),"hatching proceeds line by line");
            else if(i==2)Check(knot(0,1)>0&&knot(0,1)<knot(0,3)&&knot(1,1)<knot(1,3)&&points[1][1][0]>points[1][3][0],
                "second wash returns in the opposite direction");

            else if(i==3)Check(points[0][4].Take(2).SequenceEqual(points[1][4].Take(2))&&
                knot(0,2)<knot(1,2)&&knot(1,2)<knot(2,2),"long hair shares a tip and draws its accent last");
            else if(i==4)Check(knot(0,2)>950&&knot(1,2)>knot(0,2)&&knot(3,2)>knot(2,2),
                "lid has more drawing time than each short lash");
            else
            {
                // A scatter brush can leave the exact midpoint blank. Compare
                // the ink nearest each middle anchor, not the paper between dabs.
                Func<int,int> trail=row=>{
                    double x=points[row][2][0]*540.0/880,y=points[row][2][1]*234.0/352;
                    int best=0;double near=18*18;
                    for(int k=0;k<visits.Length;k++)if(visits[k]!=0)
                    {
                        double dx=k%b.PixelWidth-x,dy=k/b.PixelWidth-y,d=dx*dx+dy*dy;
                        if(d<near){near=d;best=visits[k]&4095;}
                    }
                    return best;
                };
                Check(trail(0)>0&&trail(0)<trail(1)&&trail(1)<trail(2),"three staggered trails");
            }

            if(i==4)
            {
                // Inspect the junctions after the lid ends but before the first
                // lash. Comparing only the last frame misses gaps at the roots.
                var pixels=Pixels(b);
                var frame=Pixels((BitmapSource)Call(replay,"Frame",.555));
                var lines=(System.Collections.IList)Field(Field(route,"Path"),"strokes");
                var lid=(System.Windows.Point[])lines[0];
                foreach(int start in new[]{49,68,84})
                {
                    int x=(int)lid[start].X,y=(int)lid[start].Y;
                    Check(Enumerable.Range(-2,5).All(d=>pixels[(y+d)*w+x]!=-1&&frame[(y+d)*w+x]==pixels[(y+d)*w+x]),
                        "intact mid-frame ink at lash root "+start);
                }
            }
            string old=(string)Call(bridge,"PreviewPath",pen);
            Directory.CreateDirectory(Path.GetDirectoryName(old));
            File.WriteAllBytes(old,bytes);
            var list=Array.CreateInstance(pen.GetType(),1);list.SetValue(pen,0);
            Call(bridge,"Measured",list,CancellationToken.None);
            var legacy=(BitmapSource)Call(App("StudioWindow"),"PsThumbnail",old,480);
            Check(Call(routes,"Replay",legacy)==null&&(string)Call(bridge,"PreviewPath",pen)==old,
                "legacy PNG does not adopt a new stroke order");
            string current=Path.ChangeExtension(old,(string)Field(route,"Suffix"));
            File.WriteAllBytes(current,bytes);
            Call(bridge,"Measured",list,CancellationToken.None);
            Check((string)Call(bridge,"PreviewPath",pen)==current&&File.ReadAllBytes(old).SequenceEqual(bytes),
                "new cache entry takes precedence without overwriting an existing PNG");
            var thumb=(BitmapSource)Call(App("StudioWindow"),"PsThumbnail",current,480);
            TestRouteReplay(thumb,labels[i]+" cropped thumbnail");
            if(i==3)
            {
                string alt=Path.ChangeExtension(old,"lash1.png");
                File.WriteAllBytes(alt,bytes);
                var now=DateTime.UtcNow;
                File.SetLastWriteTimeUtc(alt,now.AddMinutes(-4));
                Call(bridge,"Measured",list,CancellationToken.None);
                Check((string)Call(bridge,"PreviewPath",pen)==current,"older alternate path not selected by name");
                File.SetLastWriteTimeUtc(alt,now.AddMinutes(2));
                Call(bridge,"Measured",list,CancellationToken.None);
                Check((string)Call(bridge,"PreviewPath",pen)==alt&&(string)Call(routes,"TrialName",pen)=="眼线",
                    "newest measured path wins regardless of preset name");
            }
        }
    }
}
