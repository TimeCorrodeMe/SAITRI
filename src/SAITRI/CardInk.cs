using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // One disposable drawing surface per contact. Neither the sample bitmap
    // nor the replay buffer is ever used as the destination or as the paper.
    internal sealed class CardInk
    {
        private readonly BrushInk brush;
        private readonly StrokeStudio pen;
        private readonly WriteableBitmap image;

        private static int Setting(SaiTool tool,string name,int fallback)
        {
            string text;int value;
            return tool!=null&&tool.Parameters!=null&&tool.Parameters.TryGetValue(name,out text)&&
                Int32.TryParse(text,out value)?value:fallback;
        }

        // May run before contact on a worker. As on the bench, a changed
        // diameter can reuse the brush model but never a recorded swatch.
        internal static InkRecipe PrepareSai(SaiProfile profile,SaiTool tool,out BrushStudy study)
        {
            study=null;
            if(profile!=null&&tool.Parameters!=null)
            {
                for(int i=0;i<MeasuredBrush.Recipes.Length;i++)
                    if(MeasuredBrush.Recipes[i].Matches(profile,tool,true))
                    {
                        study=BrushStudy.All[i];
                        return null;
                    }
            }
            var recipe=profile!=null&&tool.Parameters!=null?LabStorage.FromSai(profile,tool,null):
                new InkRecipe{Size=tool.Size,Density=tool.Density,Minimum=tool.MinSize};
            recipe.Hardness=Setting(tool,"hardness",(int)recipe.Hardness);
            if(Setting(tool,"szprsf",1)==0)recipe.Minimum=100;
            if(tool.Kind=="brush"||tool.Kind=="water")recipe.Blend=Setting(tool,"blend",0);
            if(tool.Kind=="eraser")recipe.Color=0xffffff;
            // SAI can store a non-zero intensity even with no selected texture.
            recipe.Grain=recipe.Texture==null?0:Setting(tool,"texval",(int)recipe.Grain);
            if(recipe.Grain>0)recipe.Texture=TextureTile(recipe.Texture,tool);
            return recipe;
        }

        // Normalize the same paper scale and polarity as the parameter preview
        // before the card is touched. Keep the original material immutable.
        private static BitmapSource TextureTile(BitmapSource source,SaiTool tool)
        {
            var gray=new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0);
            int w=gray.PixelWidth,h=gray.PixelHeight;
            var pixels=new byte[w*h];
            gray.CopyPixels(pixels,w,0);
            double scale=100.0/Math.Max(1,Setting(tool,"texscl",100));
            bool invert=Setting(tool,"texinvf",0)!=0;
            var tile=new byte[256*256];
            for(int y=0;y<256;y++)
            {
                int row=((int)(y*scale)%h)*w;
                for(int x=0;x<256;x++)
                {
                    byte value=pixels[row+(int)(x*scale)%w];
                    tile[y*256+x]=invert?(byte)(255-value):value;
                }
            }
            var image=BitmapSource.Create(256,256,96,96,PixelFormats.Gray8,null,tile,256);
            image.Freeze();
            return image;
        }

        private static InkRecipe Photoshop(PsPreset ps,BitmapSource tip)
        {
            var recipe=new InkRecipe{Size=ps.Size>0?ps.Size:32,Color=0x27374e,
                Hardness=ps.Hardness>=0?ps.Hardness:90};
            // Resolve the narrow axis even when it falls between pixel centres.
            double least=Math.Min(1,1.5/Math.Max(1,recipe.Size));
            if(tip!=null)
            {
                // A sampled Photoshop tip contains its own alpha falloff. Pad
                // the short axis so normalization does not stretch the stamp.
                const int n=256;
                int side=Math.Max(tip.PixelWidth,tip.PixelHeight);
                int width=(int)Math.Ceiling(n*Math.Max(least,tip.PixelWidth/(double)side));
                int height=(int)Math.Ceiling(n*Math.Max(least,tip.PixelHeight/(double)side));
                if(width!=tip.PixelWidth||height!=tip.PixelHeight)
                    tip=new TransformedBitmap(tip,new ScaleTransform(
                        width/(double)tip.PixelWidth,height/(double)tip.PixelHeight));
                int w=tip.PixelWidth,h=tip.PixelHeight;
                var pixels=new int[n*n];
                var mask=new FormatConvertedBitmap(tip,PixelFormats.Bgra32,null,0);
                mask.CopyPixels(pixels,n*4,((n-h)/2)*n+(n-w)/2);
                recipe.Tip=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);
                recipe.Hardness=100;
                recipe.Spacing=Math.Min(12,35.0*Math.Min(w,h)/n);
            }
            else if(ps.Roundness<100)
            {
                // Match the orientation and hardness of the computed-tip diagram.
                double angle=ps.Angle*Math.PI/180,cos=Math.Cos(angle),sin=Math.Sin(angle);
                double aspect=Math.Max(least,ps.Roundness*.01);
                double fade=Math.Max(.006,1-recipe.Hardness*.01);
                var pixels=new int[256*256];
                for(int y=0;y<256;y++)for(int x=0;x<256;x++)
                {
                    double u=(x-127.5)/128,v=(y-127.5)/128;
                    double a=u*cos-v*sin,b=(u*sin+v*cos)/aspect;
                    double t=Math.Max(0,Math.Min(1,(1-Math.Sqrt(a*a+b*b))/fade));
                    pixels[y*256+x]=(int)Math.Round(255*t*t*(3-2*t))<<24;
                }
                recipe.Tip=BitmapSource.Create(256,256,96,96,PixelFormats.Bgra32,null,pixels,1024);
                recipe.Hardness=100;
                recipe.Spacing=Math.Min(9,aspect*24);
            }
            if(ps.Tool=="eraserTool")recipe.Color=0xffffff;
            if(ps.Tool=="wetBrushTool")recipe.Blend=55;
            return recipe;
        }

        private static int[] Paper(int width,int height,int color,bool edge)
        {
            var pixels=new int[width*height];
            if(edge)
            {
                // Give blur, smudge and wet paint an edge to work across.
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                    pixels[y*width+x]=x*3+y<(width*3+height)/2?0x7585ac:0xffdac6;
            }
            else
            {
                int light=(((color>>16)&255)*3+((color>>8)&255)*6+(color&255));
                int ground=light>1900?0x29334e:0xfafafb;
                for(int i=0;i<pixels.Length;i++)pixels[i]=ground;
            }
            return pixels;
        }

        internal CardInk(BrushStudy study,SaiProfile profile,SaiTool tool,PsPreset ps,InkRecipe local,
            double width,double height)
        {
            if(tool!=null&&study==null&&local==null)local=PrepareSai(profile,tool,out study);
            string kind=study!=null?MeasuredBrush.Recipes[study.Index].Kind:
                tool!=null?tool.Kind:ps!=null?ps.Tool:"";
            const int w=BrushPath.Width;
            int h=(int)Math.Max(1,Math.Min(w,Math.Round(w*height/Math.Max(1,width))));
            if(study!=null||kind=="blur")
            {
                int color=study==null?0:study.Color;
                brush=new BrushInk(study,w,h,null,tool==null?0:Math.Min(300,tool.Size),color,tool,
                    Paper(w,h,color,kind=="blur"||kind=="water"),local);
                image=brush.Image;
                return;
            }
            var recipe=ps!=null?Photoshop(ps,local==null?null:local.Tip):local;
            bool smudge=kind=="smudge"||kind=="smudgeTool";
            double floor=tool==null?.33:Setting(tool,"dnprsf",1)==0?1:Setting(tool,"mindens",33)*.01;
            double scale=tool==null&&ps==null?w/(double)StrokeStudio.Width:1;
            var paper=Paper(w,h,recipe.Color,smudge||kind=="water"||kind=="wetBrushTool");
            pen=new StrokeStudio(recipe,null,w,h,paper,scale,floor,smudge);
            image=new WriteableBitmap(w,h,96,96,PixelFormats.Bgr32,null);
        }

        internal void Add(double u,double v,double pressure,bool begin)
        {
            if(brush==null)pen.Add(new PenPacket(u,v,pressure,0,PenPacket.Pen,begin));
            else if(begin)brush.Begin(u*brush.W,v*brush.H,pressure);
            else brush.Line(u*brush.W,v*brush.H,pressure);
        }

        internal BitmapSource Flush()
        {
            if(brush!=null)brush.Commit();else pen.Flush(image);
            return image;
        }
    }
}
