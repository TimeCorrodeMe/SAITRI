using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // Only the five unchanged brushes have a second, compatible chart sample.
    internal sealed class BrushStudy
    {
        internal readonly int Index, Color;
        internal readonly string Name, Size, Character, Recipe, Tip;
        internal readonly BitmapSource Chart;
        internal readonly Brush ChartPaper;
        private readonly Lazy<BitmapSource> sample;
        private readonly Lazy<Brush> samplePaper;
        internal BitmapSource Sample { get { return sample.Value; } }
        internal Brush SamplePaper { get { return samplePaper.Value; } }
        internal readonly SaiPathTrial Trial;
        internal readonly Lazy<BitmapSource> Paper;
        internal readonly Lazy<InkPlan> Playback;
        internal bool HasPathTrial { get { return Trial!=null; } }
        internal string TrialLabel { get { return Trial==null?"":Trial.Label; } }
        internal bool Special { get { return BrushPack.ForStudy(Index).IsSpecial(Index); } }
        internal bool HasChart { get { return Chart != null; } }
        internal string Keys {
            get {
                foreach (var item in GuideData.Search(""))
                    if (item.Title == Name) return item.Keys;
                return "";
            }
        }
        private static readonly BitmapSource sheet = ReadImage("trials.png");
        internal static readonly BitmapSource BlendStart = new CroppedBitmap(ReadImage("empty-chart.png"), new Int32Rect(0,640,560,320));
        internal static BitmapSource ReadImage(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AtriKeys.brushes."+name))
            {
                var bitmap=BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                bitmap.Freeze();
                return bitmap;
            }
        }
        private static Brush PaperOf(BitmapSource sample)
        {
            // Extend the unscaled paper colour into the margins.
            var corner=new CroppedBitmap(sample,new Int32Rect(3,3,1,1));
            var pixel=new byte[4];
            new FormatConvertedBitmap(corner,PixelFormats.Bgra32,null,0).CopyPixels(pixel,4,0);
            var brush=new SolidColorBrush(System.Windows.Media.Color.FromRgb(pixel[2],pixel[1],pixel[0]));
            brush.Freeze();
            return brush;
        }
        private BrushStudy(int index, string name, string size, int color, string character, string recipe, string tip)
        {
            Index=index; Name=name; Size=size+" px"; Character=character; Color=color;
            Recipe=recipe; Tip=tip;
            Trial=SaiPathTrial.Find(index);
            if(Trial!=null)
            {
                Playback=Trial.Playback;
                Paper=Trial.Paper;
                sample=new Lazy<BitmapSource>(()=>Trial.Sample);
            }
            else
            {
                // Derive both stills and the replay from one local pen run.
                // Loading the manual or a personal library costs no rendering.
                Playback=new Lazy<InkPlan>(()=>PracticeTrial.Render(this));
                Paper=new Lazy<BitmapSource>(()=>PracticeTrial.Image(Playback.Value.Paper));
                sample=new Lazy<BitmapSource>(()=>PracticeTrial.Image(Playback.Value.Ink));
            }
            samplePaper=new Lazy<Brush>(()=>PaperOf(Sample));
            if(index==1||index==3||index==5||index==6||index==8)
            {
                Chart=new CroppedBitmap(sheet, new Int32Rect((index%3)*560,(index/3)*320,560,320));
                Chart.Freeze();
                ChartPaper=PaperOf(Chart);
            }
        }
        internal static readonly BrushStudy[] All = {
            new BrushStudy(0,"素描铅笔","16",0x303549,"轻压找形，重压定稿","素描纸 36% · 最小直径 12%","参照右上五档笔压，用最浅两档找发束走向。只压实选中的那条弧线，给改形留余地。"),
            new BrushStudy(1,"柔锋主线","9",0x242437,"眼线与内轮廓，收笔渐淡","最小直径 5% · 最低浓度 62%","上眼线中段压实，眼角放轻。画下睫毛时把笔径从 9 px 降到 4–6 px，从眼线里向外挑。"),
            new BrushStudy(2,"薄涂叠色","35",0xDA573D,"每次提笔后再加一层色","固定浓度 32% · 最小直径 55%","腮红先薄铺一遍，提笔后只在中心叠第二遍。交叉处约有一半遮盖力，边缘仍透出肤色。"),
            new BrushStudy(3,"硬边铺色","72",0x238778,"铺大色块，缩笔补缝","固定浓度 100% · 最小直径 36%","72 px 铺大面时，轻压仍有约 26 px。补眼白和发梢前把笔径降到 8–24 px，沿轮廓内侧走。"),
            new BrushStudy(4,"扁锋塑形","48",0x8398A2,"用扁锋切出发束暗面","弧角扁锋 · 混色 12 · 水分 1","从发根压下，顺着发束转弯。48 px 适合切大面，末端留有平口。要尖角时缩小笔径，从亮面反切一笔。"),
            new BrushStudy(5,"柔光喷枪","145",0xED577E,"大范围叠加环境色","浓度 16% · 最小直径 68%","先在背光面扫一遍，缩小画布检查明暗。颜色偏浅时只在中心补一遍，避开刘海投影的硬边。"),
            new BrushStudy(6,"局部晕染","36",0xCE6951,"只柔化已有的交界线","模糊工具 · 晕染宽度 21","在同一层沿交界中段刷一小段，两端保留硬边。把样张放大到 2 倍，对照落笔前后。需要补色时换柔边水彩。"),
            new BrushStudy(7,"主次发丝","18.5",0x124E6E,"三股深浅不同的游丝","主次丝 · 笔毛尺寸 18","只挑一两处发梢顺势提笔，用单线打破重复的间距。"),
            new BrushStudy(8,"枯墨飞白","66",0x684232,"露出纸纹的干笔边缘","断锋 · 枯纤 66%","沿布纹方向快速扫一笔。只在衣褶外缘留下少量粗糙质感。"),
            new BrushStudy(9,"长弧勾线","9",0x242437,"长发外轮廓，轻压保色","固定浓度 100% · 最小直径 5%","上面一笔画完，下面分两笔。接头偏细时提前补压，鼓包时减轻落笔。第二笔从旧线内顺势起笔，在离开旧线前接到同样宽。"),
            new BrushStudy(10,"柔边水彩","50",0xF3C7BB,"带入新色，衔接肤色明暗","混色 48 · 水分 28 · 延伸 54","在同一层取亮暗之间的颜色，沿面颊交界短扫。保留鼻尖和投影转折。只想把边缘揉软时换局部晕染。"),
            new BrushStudy(11,"碎光扁笔","62",0xCEF4F2,"顺发束铺出断续亮带","碎光扁锋 · 最小直径 9%","吸取比发色亮一档的颜色，沿头顶弧度短扫几段。到发束转折处提笔，留出明暗间隔。"),
            new BrushStudy(12,"漫画网点","90",0x55467D,"局部网点，刻画暗部","网点纹理 100% · 浓度 92%","在衣褶或背景的暗部轻铺一遍。用选区限制范围，按原尺寸查看点阵。"),
            new BrushStudy(13,"起稿铅笔","18",0x49546D,"轻压打草稿，重压定轮廓","铅笔纸纹 29% · 最低浓度 9%","用右上两档浅线找头颈和大卷发的走向。只压实最后选中的那条轮廓，把零散碎发留到收尾。"),
            new BrushStudy(14,"轮廓勾线","12",0x26334D,"画长发外轮廓，接笔不断色","固定浓度 100% · 最小直径 7%","上面一笔画完，下面分两笔。第二笔从旧线里轻落，在接缝前恢复原线宽。接头鼓起就减压，变细就提前加压。"),
            new BrushStudy(15,"眼线睫毛","7.5",0x472D49,"睫毛根部加粗，末端收尖","最小直径 3% · 最低浓度 44%","外眼角顺着笑意轻挑。睫毛从眼线里起笔，提速收尖。画下睫毛或虎牙时把笔径缩到 4–5 px。"),
            new BrushStudy(16,"底色平涂","64",0x2B9896,"重压铺底色，轻压补缝","固定浓度 100% · 最小直径 19%","后发、皮肤、衣服、双角和刘海分别铺底。轻压能伸进窄缝，更细的地方先缩笔径。关掉线稿检查白缝。"),
            new BrushStudy(17,"阴影扁笔","54",0x687F9E,"画硬边阴影，提笔收尖","弧形扁锋 · 最小直径 16% · 混色 9","在剪贴暗面层顺着大卷发压下，转弯时慢慢提笔。相邻两笔留出亮面。衣领下方和角根的投影保留硬边。"),
            new BrushStudy(18,"半透明叠色","42",0xD75660,"逐层压暗，保留底色","固定浓度 26% · 硬度 46","第一遍薄铺肤色或衣褶阴影，提笔后只在中心叠第二层。交叉处能看清每次加深的幅度。"),
            new BrushStudy(19,"混色水彩","46",0xF2C4AE,"混合肤色，过渡明暗","混色 56 · 水分 24 · 延伸 46","在同一层取亮暗之间的颜色，沿面颊交界短扫。保留刘海投影的尖端。想只柔化边缘时换边缘模糊。"),
            new BrushStudy(20,"柔边喷枪","160",0xEE6280,"轻扫腮红或环境光","浓度 19% · 硬度 18","先在肤色上轻扫一层，再只给面颊中心加一点暖色。缩小看脸部体积，避开眼线和鼻尖。"),
            new BrushStudy(21,"边缘模糊","32",0xCE6951,"柔化边缘，不添加新色","模糊工具 · 晕染宽度 28","在同一层沿明暗交界短扫，保留两端作对照。放大到两倍看落笔前后。不要沿整条轮廓反复揉。"),
            new BrushStudy(22,"双线发丝","17",0x216C89,"一笔画出一粗一细两根发丝","双线发丝 · 最小直径 4%","在前发轮廓外挑一两笔，主线跟随大卷走向，辅线只补一缕细丝。不同发束错开起点。"),
            new BrushStudy(23,"头发高光","48",0xBFF6F0,"顺着发束画分段高光","分段高光 · 笔毛尺寸 28","先在剪贴高光层定出一条弧线，短扫几段。亮带在卷发转折处断开，外侧两段减压。"),
            new BrushStudy(24,"虹膜光点","34",0xE3FFFB,"沿虹膜下缘画小光点","光点纹理 100% · 最小直径 25%","左眼是底色，右眼沿虹膜下缘扫了三笔。用剪贴层把纹理限制在虹膜里，留出瞳孔和主高光。"),
            new BrushStudy(25,"排线起形","12",0x344768,"轻压找形，短线排出暗面","素描纸 42% · 最低浓度 12%","先轻画叶片的中轴和两侧轮廓。暗面顺着叶脉排短线，越靠近根部越密。想加深一处就压重一笔。"),
            new BrushStudy(26,"提锋描线","14",0x233854,"一支笔画粗主干和细枝","最小直径 4% · 最低浓度 86%","沿草稿线从细到粗压下，过转弯处逐渐提起。分枝从主干里起笔，轻挑到末端。画细节时把笔径缩到 5 px。"),
            new BrushStudy(27,"剪影铺色","58",0x18857B,"压实大面，提笔留尖角","固定浓度 100% · 最小直径 5%","在线稿下方新建底色层。顺着叶片中轴由轻到重再放轻，画出两端尖的剪影。补缝时减轻笔压，轮廓仍能保色。"),
            new BrushStudy(28,"暗面罩染","53",0xD34755,"提笔再叠，交叉处加深","固定浓度 34% · 最小直径 10%","在底色上方建剪贴层，每片花瓣一笔。用笔压控制宽窄，提笔后只重叠根部，让瓣尖保留浅色。"),
            new BrushStudy(29,"柔化接色","38",0xFFBB86,"带入中间色，保留硬边","混色 39 · 水分 17 · 延伸 33","在同一层的明暗交界处取中间色，沿边缘往返两三次。放轻笔压收尾，保留两端的硬边作对照。"),
            new BrushStudy(30,"布纹干刷","44",0x915742,"顺着布面扫出断续纤维","断锋 · 枯纤 40% · 最小直径 14%","沿衣褶的走向压下再提起，第二笔短些、轻些。把纹理集中在受光面转折处，留出干净的大色块。"),
            new BrushStudy(31,"折光描边","24.5",0xFFE5AF,"用短亮线点出边缘反光","碎光扁锋 · 笔毛尺寸 22 · 最小直径 4%","另建一层，选偏暖的亮色。沿缎带或金属的转折画几段长短不一的弧线，最亮处只压实一次，暗面留空。")
        };
    }

    // Shared local rasterizer for freehand input and simulated previews.
    internal sealed class BrushInk
    {
        // Derive the local pad and editor from the same recipe as native export.
        private enum Deposit { Round, Graphite, Flat, Glaze, Air, Blur, Hair, Dry, Wet, Texture }
        private sealed class Style
        {
            internal readonly InkRecipe Recipe;
            internal readonly Point[] Fibres;
            internal readonly byte[] Texture,BlurTip;
            internal readonly double MinDensity;
            internal readonly Deposit Mode;
            internal readonly int TextureScale;
            internal readonly int DryCutoff;
            internal readonly double BlurWidth;

            // A personal blur moves existing colour, even without a reference
            // recipe. In particular it must never put ink on blank paper.
            internal Style(SaiTool tool,InkRecipe local)
            {
                Mode=Deposit.Blur;
                Recipe=local??new InkRecipe{Size=tool.Size,Minimum=tool.MinSize,Density=tool.Density};
                BlurTip=StrokeStudio.Gray(Recipe.Tip,true);
                if(Recipe.Grain>0)Texture=StrokeStudio.Gray(Recipe.Texture,false);
                string raw;int width;
                BlurWidth=tool.Parameters!=null&&tool.Parameters.TryGetValue("blurwd",out raw)&&Int32.TryParse(raw,out width)?
                    Math.Max(0,Math.Min(100,width))*.01:.25;
                MinDensity=tool.Parameters!=null&&tool.Parameters.TryGetValue("dnprsf",out raw)&&raw=="0"?1:0;
            }

            internal Style(MeasuredBrush.Recipe native)
            {
                string tip=native.Tip,texture=native.Texture;
                if(native.Kind=="airbrush")Mode=Deposit.Air;
                else if(native.Kind=="blur")Mode=Deposit.Blur;
                else if(native.Kind=="water")Mode=Deposit.Wet;
                else if(native.Kind=="brush"&&tip!=null)Mode=Deposit.Flat;
                else if(tip=="hair.bmp"||tip=="qs-hair.bmp")Mode=Deposit.Hair;
                else if(tip=="dry.bmp")Mode=Deposit.Dry;
                else if(texture!=null)Mode=native.Value("texval")==100?Deposit.Texture:Deposit.Graphite;
                else if(native.Value("curdens")<50)Mode=Deposit.Glaze;
                Recipe=new InkRecipe{Size=native.Diameter/10.0,Minimum=native.Value("minsize"),
                    Density=native.Value("curdens"),Hardness=native.Value("hardness"),
                    Blend=Mode==Deposit.Blur?75:native.Kind=="brush"||native.Kind=="water"?native.Value("blend"):0,
                    Grain=texture==null?0:native.Value("texval"),Spacing=tip==null?9:12};
                MinDensity=native.Value("dnprsf")==0?1:native.Value("mindens")*.01;
                TextureScale=native.Value("texscl");
                if(Mode==Deposit.Dry)DryCutoff=(int)Math.Round(Recipe.Grain*90/66);
                if(Mode==Deposit.Blur)BlurWidth=native.Value("blurwd")*.01;
                if(tip!=null)
                {
                    Recipe.Tip=BrushStudy.ReadImage(tip);
                    var bits=Gray(Recipe.Tip);
                    var points=new List<Point>();
                    // SAI's bristle maps store the transverse axis first.
                    for(int y=0;y<63;y++)for(int x=0;x<63;x++)
                        if(bits[y*63+x]<128)points.Add(new Point((y-31)/63.0,(x-31)/63.0));
                    Fibres=points.ToArray();
                }
                if(texture!=null)
                {
                    Recipe.Texture=BrushStudy.ReadImage(texture);
                    Texture=Gray(Recipe.Texture);
                }
            }

            private static byte[] Gray(BitmapSource source)
            {
                var image=new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0);
                var result=new byte[image.PixelWidth*image.PixelHeight];
                image.CopyPixels(result,image.PixelWidth,0);
                return result;
            }
        }

        private static readonly Style[] styles=Array.ConvertAll(MeasuredBrush.Recipes,r=>new Style(r));
        internal static InkRecipe CreateRecipe(BrushStudy study)
        {
            var recipe=styles[study.Index].Recipe.Copy();
            recipe.Color=study.Color;
            return recipe;
        }
        private readonly Style style;
        internal readonly int W,H;
        private readonly Deposit mode;
        internal readonly WriteableBitmap Image;
        private int[] pixels;
        private readonly byte[] coverage;
        private readonly int[] paper;
        private int[] blurSource;
        private readonly int pigment;
        private readonly BenchTrace trace;
        private readonly double baseSize;
        private readonly double scale;
        private double x0,y0,p0,nextStamp;
        private int left,top,right,bottom;
        private double tangentX,tangentY;
        private int wet;
        internal int Background { get { return paper==null?0xFAFAFB:paper[0]; } }
        internal BrushInk(BrushStudy brush, int w,int h)
            :this(brush,w,h,null,0,0) {}
        internal BrushInk(BrushStudy brush,int w,int h,BenchTrace trial,double size,int color,SaiTool blur=null,
            int[] cardPixels=null,InkRecipe cardBlur=null)
        {
            style=brush==null?new Style(blur,cardBlur):styles[brush.Index];
            mode=style.Mode;
            trace=trial;
            pigment=trace==null&&cardPixels==null?brush.Color:color;
            baseSize=size>0?size:style.Recipe.Size;
            W=w;H=h;
            scale=trace!=null?1:cardPixels!=null?w/(double)BrushPath.Width:
                Math.Min(w/(double)brush.Sample.PixelWidth,h/(double)brush.Sample.PixelHeight);
            pixels=cardPixels??new int[w*h];
            if(trace!=null)paper=trace.Paper;
            else if(cardPixels==null&&brush.Paper!=null)paper=FitPaper(brush.Paper.Value);
            if (mode!=Deposit.Air && mode!=Deposit.Hair && mode!=Deposit.Dry) coverage=new byte[w*h];
            if(trace==null)Image=new WriteableBitmap(w,h,96,96,PixelFormats.Bgr32,null);
            if(cardPixels==null)Clear();else MarkAll();
        }
        internal int[] Snapshot() { return (int[])pixels.Clone(); }
        internal void Restore(int[] snapshot) { pixels=snapshot; MarkAll(); Commit(); }
        private void MarkAll() {left=top=0;right=W-1;bottom=H-1;}
        // Fit the native starting image into the same centred rectangle as
        // playback. Preserve the paper colour at the sides of a wider pad.
        private int[] FitPaper(BitmapSource bitmap)
        {
            int w=bitmap.PixelWidth,h=bitmap.PixelHeight;
            int[] source=InkPlan.Pixels(bitmap);
            double step=Math.Max(w/(double)W,h/(double)H);
            var result=new int[W*H];
            for(int y=0;y<H;y++)
            {
                int v=(int)Math.Floor((y+.5-H*.5)*step+h*.5);
                for(int x=0;x<W;x++)
                {
                    int u=(int)Math.Floor((x+.5-W*.5)*step+w*.5);
                    result[y*W+x]=source[u>=0&&u<w&&v>=0&&v<h?v*w+u:3*w+3]&0xffffff;
                }
            }
            return result;
        }
        internal void Clear()
        {
            if(paper!=null)Array.Copy(paper,pixels,pixels.Length);
            else for(int i=0;i<pixels.Length;i++)pixels[i]=Background;
            if (coverage!=null) Array.Clear(coverage,0,coverage.Length);
            MarkAll();
        }
        internal void Commit()
        {
            if (right<left || bottom<top) return;
            var region=new Int32Rect(left,top,right-left+1,bottom-top+1);
            Image.WritePixels(region,pixels,W*4,top*W+left);
            left=W;top=H;right=bottom=-1;
        }
        private static int Mix(int a, int b, double alpha)
        {
            if (alpha<=0) return a;
            if (alpha>=.999) return b;
            int t=(int)(alpha*256+.5), s=256-t;
            unchecked {
                return ((((a&0xff00ff)*s+(b&0xff00ff)*t+0x800080)>>8)&0xff00ff) |
                       ((((a&0x00ff00)*s+(b&0x00ff00)*t+0x008000)>>8)&0x00ff00);
            }
        }
        // Sample the current paint, including earlier passes. A short pigment
        // memory lets a stroke carry some colour across the warm/cool edge.
        private int PickUp(double cx,double cy,double radius)
        {
            int r=0,g=0,b=0,n=0;
            for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
            {
                int x=(int)Math.Round(cx+dx*radius*.52),y=(int)Math.Round(cy+dy*radius*.52);
                if(x<0||x>=W||y<0||y>=H)continue;
                int c=pixels[y*W+x];
                r+=(c>>16)&255;g+=(c>>8)&255;b+=c&255;n++;
            }
            if(n!=0)wet=Mix(wet,((r/n)<<16)|((g/n)<<8)|(b/n),.46);
            return Mix(pigment,wet,style.Recipe.Blend*.01);
        }

        // Sample a small neighbourhood on the current layer at pen-down.
        // A new stroke can soften a previous pass without adding pigment.
        private int LocalBlur(int x,int y,int distance)
        {
            int x1=Math.Max(0,x-distance),x2=Math.Min(W-1,x+distance);
            int y1=Math.Max(0,y-distance)*W,y2=Math.Min(H-1,y+distance)*W;
            int mid=y*W;
            int a=Mix(blurSource[y1+x1],blurSource[y1+x2],.5);
            int b=Mix(blurSource[y2+x1],blurSource[y2+x2],.5);
            int c=Mix(blurSource[mid+x1],blurSource[mid+x2],.5);
            int d=Mix(blurSource[y1+x],blurSource[y2+x],.5);
            return Mix(Mix(a,b,.5),Mix(c,d,.5),.62);
        }

        private void Dab(double cx,double cy,double rad,double alpha,int color)
        {
            int x1=Math.Max(0,(int)(cx-rad-1)), y1=Math.Max(0,(int)(cy-rad-1));
            int x2=Math.Min(W-1,(int)(cx+rad+1)), y2=Math.Min(H-1,(int)(cy+rad+1));
            if (x1>x2 || y1>y2) return;
            left=Math.Min(left,x1); top=Math.Min(top,y1);
            right=Math.Max(right,x2); bottom=Math.Max(bottom,y2);
            double r2=(rad+.5)*(rad+.5), inv=1/Math.Max(.01,rad);
            int reach=Math.Max(1,(int)Math.Round(rad*style.BlurWidth));
            for(int y=y1;y<=y2;y++)
            {
                double v=y-cy, vv=v*v;
                int i=y*W+x1;
                for(int x=x1;x<=x2;x++,i++)
                {
                    double u=x-cx, ds=u*u+vv;
                    if(ds>r2) continue;
                    double dist=Math.Sqrt(ds);
                    double a=alpha*Math.Min(1,rad+.5-dist);
                    int ink=color;
                    if(mode==Deposit.Graphite)
                    {
                        int zoom=style.TextureScale;
                        double tooth=style.Texture[(((y*100/zoom)&511)<<9)+((x*100/zoom)&511)]/255.0;
                        a*=(1-style.Recipe.Grain*.01*(1-tooth))*Math.Min(1,Math.Max(0,(rad+.5-dist)*inv*2.5));
                    }
                    else if(mode==Deposit.Air)
                    {
                        double z=Math.Max(0,1-ds*inv*inv);
                        a*=z*z*z;
                    }
                    else if(mode==Deposit.Blur)
                    {
                        a*=Math.Max(0,1-ds*inv*inv);
                        if(style.BlurTip!=null)
                        {
                            int sx=Math.Max(0,Math.Min(255,(int)((u*inv+1)*128)));
                            int sy=Math.Max(0,Math.Min(255,(int)((v*inv+1)*128)));
                            a*=style.BlurTip[sy*256+sx]/255.0;
                        }
                        if(style.Texture!=null)
                            a*=1-style.Recipe.Grain*.01*(1-style.Texture[(y&255)*256+(x&255)]/255.0);
                    }
                    else if(mode==Deposit.Dry)
                    {
                        int zoom=style.TextureScale;
                        int f=style.Texture[(((y*100/zoom)&511)<<9)+((x*100/zoom)&511)];
                        if(f<style.DryCutoff)continue;
                        a*=Math.Min(1,(f-style.DryCutoff)/78.0);
                    }
                    else if(mode==Deposit.Wet)
                    {
                        double fade=Math.Max(0,1-ds*inv*inv);
                        a*=fade*fade;
                    }
                    else if(mode==Deposit.Texture)
                    {
                        // Anchor screen tone to paper so overlapping passes
                        // reinforce the dots instead of filling the gaps.
                        a*=style.Texture[((y&511)<<9)+(x&511)]/255.0;
                    }
                    if(coverage!=null)
                    {
                        // Deposit at most the strongest coverage per stroke.
                        int prior=coverage[i],amount=Math.Min(255,(int)(a*255+.5));
                        if(amount<=prior)continue;
                        coverage[i]=(byte)amount;
                        a=(amount-prior)/(255.0-prior);
                    }
                    if(mode==Deposit.Blur)ink=LocalBlur(x,y,reach);
                    int next=Mix(pixels[i],ink,a);
                    if(trace!=null&&next!=pixels[i])trace.Mark(i);
                    pixels[i]=next;
                }
            }
        }
        private void Stamp(double x, double y, double p)
        {
            p=Math.Min(1,Math.Max(.01,p));
            double s=scale;
            var recipe=style.Recipe;
            double diameter=s*baseSize*(p+(1-p)*recipe.Minimum*.01);
            double opacity=recipe.Density*.01*(p+(1-p)*style.MinDensity);
            int color=mode==Deposit.Flat||mode==Deposit.Wet?PickUp(x,y,diameter*.5):pigment;
            if(style.Fibres==null)
            {
                if(mode==Deposit.Air)opacity*=.41;
                Dab(x,y,diameter*.5,opacity,color);
                return;
            }

            // Rotate individual bristles with the tangent. Using a single
            // circular mask here would flatten both the hair and glint tips.
            double radius=mode==Deposit.Hair ? .28+.28*p : mode==Deposit.Dry ? .67+.28*p : .78+.42*p;
            // Hair centres overlap as the tip narrows. Attenuate each fibre
            // there so the three strands taper into a single light point.
            double strength=mode==Deposit.Hair ? .015+.28*p : mode==Deposit.Dry ? .65 : 1;
            for(int j=0;j<style.Fibres.Length;j++)
            {
                var point=style.Fibres[j];
                double u=point.X*tangentX-point.Y*tangentY;
                double v=point.X*tangentY+point.Y*tangentX;
                Dab(x+u*diameter,y+v*diameter,Math.Max(.34,radius*s),opacity*strength,color);
            }
        }
        internal void Begin(double x,double y,double pressure)
        {
            if(coverage!=null) Array.Clear(coverage,0,coverage.Length);
            if(mode==Deposit.Blur)
            {
                if(blurSource==null)blurSource=new int[pixels.Length];
                Array.Copy(pixels,blurSource,pixels.Length);
            }
            x0=x; y0=y; p0=pressure;
            tangentX=1;tangentY=0;wet=pigment;
            Stamp(x,y,pressure);
            nextStamp=Spacing();
        }
        private double Spacing()
        {
            switch(mode) {
                case Deposit.Wet:case Deposit.Texture:return 2.5*scale;
                case Deposit.Air:return 4.2*scale;
                case Deposit.Blur:return 3.2*scale;
                case Deposit.Glaze:return 1.55*scale;
                case Deposit.Dry:return .86*scale;
                default:return style.Fibres==null&&baseSize>40?1.55*scale:Math.Max(.44,.64*scale);
            }
        }
        internal void Line(double x,double y,double pressure)
        {
            double dx=x-x0,dy=y-y0,dist=Math.Sqrt(dx*dx+dy*dy);
            if(dist<.0001)
            {
                // Contact may start at zero pressure, then build in place.
                if(pressure>p0)Stamp(x,y,pressure);
                p0=pressure;
                return;
            }
            if(style.Fibres!=null){tangentX=dx/dist;tangentY=dy/dist;}
            double step=Spacing();
            for(;nextStamp<=dist;nextStamp+=step)
            {
                double t=nextStamp/dist;
                Stamp(x0+dx*t,y0+dy*t,p0+(pressure-p0)*t);
            }
            nextStamp-=dist;
            x0=x; y0=y; p0=pressure;
        }
    }
}
