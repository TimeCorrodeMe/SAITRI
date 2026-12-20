using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // The comparison pad, parameter previews and Photoshop share one path model.
    // A filename tag identifies new Photoshop samples. Never infer the route of
    // an old image, panel capture or freehand trial from the brush name.
    internal sealed class SampleRoute
    {
        private static readonly SampleRoute Arc=new SampleRoute(1,".arc1.png",1180,36);
        private static readonly SampleRoute Hatch=new SampleRoute(3,".hatch1.png",1640,32);
        private static readonly SampleRoute Wash=new SampleRoute(4,".wash1.png",1480,68);
        private static readonly SampleRoute Hair=new SampleRoute(5,".hair1.png",1540,20);
        private static readonly SampleRoute Lash=new SampleRoute(6,".lash1.png",1320,22);
        private static readonly SampleRoute Streak=new SampleRoute(7,".streak1.png",1360,42);
        internal static readonly SampleRoute[] Routes={Arc,Hatch,Wash,Hair,Lash,Streak};
        internal readonly BrushPath Path;
        internal readonly string Suffix;
        internal readonly int Diameter;
        private readonly int duration;

        private SampleRoute(int pattern,string suffix,int milliseconds,int diameter)
        {
            Path=BrushPath.Presets[pattern-1];
            Suffix=suffix;
            duration=milliseconds;
            Diameter=diameter;
        }

        private static SampleRoute Accent(string name)
        {
            const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
            if(Regex.IsMatch(name,@"睫毛|眼线|眼線|まつ[げ毛]|マツゲ|eyeliner|\b(?:eye)?lash(?:es)?\b|アイライン",flags))return Lash;
            if(Regex.IsMatch(name,@"发丝|髮絲|发束|髮束|头发|頭髮|髪|ヘアー?|\bhairs?\b|hairline|hairbrush|hairstroke",flags))return Hair;
            if(Regex.IsMatch(name,@"喷溅|噴濺|飞溅|飛濺|星屑|星芒|流星|粒子|キラキラ|しぶき|sparkle|splatter|spatter|stardust|meteor",flags))return Streak;
            return null;
        }

        private static SampleRoute Choose(string name,string tool)
        {
            const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
            var accent=Accent(name);
            if(accent!=null)return accent;
            if(Regex.IsMatch(name,@"水彩|水粉|water ?colou?r|gouache",flags))return Wash;
            if(Regex.IsMatch(name,@"铅笔|鉛筆|铅芯|炭笔|炭筆|素描|排线|排線|pencil|graphite|charcoal|hatch|鉛芯|\bHB\b",flags))return Hatch;
            if(Regex.IsMatch(name,@"勾线|勾線|描线|描線|线稿|線稿|蘸水|上墨|墨水盒|ペン入れ|\bink(?:ing|er)?\b|fine ?liner|line ?art",flags))return Arc;
            if(tool=="pencilTool"||tool=="pencil")return Hatch;
            if(tool=="water"||tool=="marker")return Wash;
            return null;
        }

        internal static bool CanChoose(PsPreset brush)
        {
            return String.IsNullOrEmpty(brush.Tool)||brush.Tool=="paintbrushTool"||brush.Tool=="pencilTool";
        }

        internal static SampleRoute ForPhotoshop(PsPreset brush)
        {
            if(!CanChoose(brush))return null;
            return Choose(brush.Name,brush.Tool);
        }

        internal static SampleRoute ForSai(SaiTool tool)
        {
            if(tool.Kind=="scatter")return Accent(tool.Name)==Streak?Streak:null;
            if(tool.Kind=="smudge"||tool.Kind=="blur"||tool.Kind=="eraser")return null;
            return Choose(tool.Name,tool.Kind);
        }

        internal static SampleRoute FromFile(string file)
        {
            if(String.IsNullOrEmpty(file))return null;
            foreach(var route in Routes)
                if(file.EndsWith(route.Suffix,StringComparison.OrdinalIgnoreCase))return route;
            return null;
        }

        internal static int TrialSize(PsPreset pen,SampleRoute route)
        {
            if(route!=null)return route.Diameter;
            return pen.Tool=="eraserTool"?84:pen.Tool=="wetBrushTool"?78:68;
        }

        internal static string TrialName(PsPreset pen)
        {
            var route=FromFile(pen.PreviewFile);
            return route==null?"标准描边":route.Path.Name;
        }

        // Cubic Hermite interpolation through each quarter of the comparison
        // path. Position and direction are in Photoshop's 880 x 352 document.
        internal int[][][] PhotoshopPoints()
        {
            var rows=Path.Strokes;
            var paths=new int[rows.Count][][];
            for(int i=0;i<rows.Count;i++)
            {
                var line=rows[i];
                var points=paths[i]=new int[5][];
                for(int j=0;j<5;j++)
                {
                    int k=j*25,a=Math.Max(0,k-1),b=Math.Min(100,k+1);
                    var tangent=(line[b]-line[a])*(25.0/(3*(b-a)));
                    var p=line[k];
                    var left=k==0?p:p-tangent;
                    var right=k==100?p:p+tangent;
                    points[j]=new[]{X(p),Y(p),X(left),Y(left),X(right),Y(right)};
                }
            }
            return paths;
        }
        private static int X(Point p){return (int)Math.Round(880*p.X/BrushPath.Width);}
        private static int Y(Point p){return (int)Math.Round(352*p.Y/BrushPath.Height);}

        private sealed class Binding
        {
            internal SampleRoute Route;
            internal int[] Times;
            internal int Width,Height,X,Y;
        }
        private static readonly ConditionalWeakTable<BitmapSource,Binding> Bound=new ConditionalWeakTable<BitmapSource,Binding>();

        internal static BitmapSource Attach(BitmapSource image,SampleRoute route,BitmapSource frame=null)
        {
            // Single arcs already follow the original monotone replay.
            if(route==null)return image;
            var crop=frame as CroppedBitmap;
            var whole=crop==null?image:crop.Source;
            Bound.Add(image,new Binding{Route=route,Times=route==Arc?null:route.Path.Timing,
                Width=whole.PixelWidth,Height=whole.PixelHeight,
                X=crop==null?0:crop.SourceRect.X,Y=crop==null?0:crop.SourceRect.Y});
            return image;
        }

        internal static int Duration(BitmapSource image)
        {
            Binding sample;
            return Bound.TryGetValue(image,out sample)?sample.Route.duration:1160;
        }

        internal static InkMotion Replay(BitmapSource image)
        {
            Binding sample;
            if(!Bound.TryGetValue(image,out sample)||sample.Times==null)return null;
            int width=image.PixelWidth,height=image.PixelHeight;
            var ink=InkPlan.Pixels(image);
            var paper=new int[ink.Length];
            var visits=new int[ink.Length];
            for(int y=0,k=0;y<height;y++)
            {
                int row=(y+sample.Y)*BrushPath.Height/sample.Height*BrushPath.Width;
                for(int x=0;x<width;x++,k++)
                {
                    paper[k]=-1;
                    if(ink[k]!=-1)visits[k]=sample.Times[row+(x+sample.X)*BrushPath.Width/sample.Width];
                }
            }
            sample.Route.Path.KeepLidContinuous(visits,width,sample.Width,sample.Height,sample.X,sample.Y);
            return new InkMotion(new InkPlan(width,paper,ink,visits,.017));
        }
    }
}
