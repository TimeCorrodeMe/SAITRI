using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class LabItem
    {
        internal string Name,Data,FileName;
        internal InkRecipe Recipe;
        internal bool PreviewOnly;
        public override string ToString(){return Name;}
    }

    // Brush copies and editor drafts are local to one application. The stamp
    // library and tablet gestures are the two interchange formats shared by all.
    internal static class LabStorage
    {
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static string Common {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"工作台");}}
        private static string Tracks {get{return Path.Combine(Common,"运笔");}}
        internal static string Materials {get{return Path.Combine(Common,"素材");}}
        internal static string Pens {get{return Path.Combine(DrawingApps.DirectoryPath,"本地画笔");}}
        internal static string Draft {get{return Path.Combine(DrawingApps.DirectoryPath,"画笔草稿.ini");}}

        internal static InkRecipe FromSai(SaiProfile profile,SaiTool tool,BrushStudy study)
        {
            if(tool==null && study!=null)return BrushInk.CreateRecipe(study);
            var result=new InkRecipe();
            if(tool!=null&&profile!=null)
            {
                int match=MeasuredBrush.Match(profile,tool);
                if(match>=0)study=BrushStudy.All[match];
                result.Size=Math.Max(1,Math.Min(300,tool.Size));
                result.Density=tool.Density;result.Minimum=tool.MinSize;
                result.Hardness=tool.Kind=="airbrush"?15:tool.Kind=="water"?48:92;
                result.Blend=(tool.Kind=="blur"||tool.Kind=="smudge")?65:0;
                if(tool.Parameters!=null)
                {
                    string raw;int value;
                    if(tool.Parameters.TryGetValue("scatspc",out raw)&&Int32.TryParse(raw,out value)&&tool.Kind=="scatter")
                        result.Spacing=Math.Max(1,Math.Min(200,value));
                    if(tool.Parameters.TryGetValue("texval",out raw)&&Int32.TryParse(raw,out value))
                        result.Grain=Math.Max(0,Math.Min(100,value));
                }
                result.Tip=ReadMaterial(profile.ResolveTip(tool));
                result.Texture=ReadMaterial(profile.ResolveTexture(tool));
                if(result.Texture!=null&&result.Grain==0)result.Grain=48;
            }
            if(study!=null)result.Color=study.Color;
            return result;
        }

        private static BitmapSource ReadMaterial(string path)
        {
            if(String.IsNullOrEmpty(path))return null;
            try{return UserSwatch.Decode(path,768,true);}
            catch(Exception e){if(!UserSwatch.ImageError(e))throw;return null;}
        }

        internal static BitmapSource Small(BitmapSource source,int limit)
        {
            if(source==null)return null;
            double ratio=Math.Min(1,limit/(double)Math.Max(source.PixelWidth,source.PixelHeight));
            if(ratio>=1)return source;
            var bitmap=new TransformedBitmap(source,new ScaleTransform(ratio,ratio));
            // A TransformedBitmap references the original full-size file and its decoder.
            // Detach the scaled pixels before keeping hundreds of them in the gallery.
            var copy=new WriteableBitmap(bitmap);copy.Freeze();return copy;
        }

        private static string Encode(BitmapSource image)
        {
            if(image==null)return "";
            using(var stream=new MemoryStream())
            {
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(Small(image,1024)));encoder.Save(stream);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        private static BitmapSource Decode(string value)
        {
            if(String.IsNullOrEmpty(value))return null;
            byte[] data=Convert.FromBase64String(value);
            if(data.Length<33||data[0]!=137||data[1]!=80||data[2]!=78||data[3]!=71||
               data[16]!=0||data[17]!=0||data[20]!=0||data[21]!=0||
               data[18]*256+data[19]>1024||data[22]*256+data[23]>1024)throw new InvalidDataException();
            using(var file=new MemoryStream(data))
            {
                var bitmap=BitmapFrame.Create(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                bitmap.Freeze();return bitmap;
            }
        }

        internal static void Store(string file,string name,InkRecipe pen,string path,bool previewOnly=false)
        {
            name=(name??"").Replace("\r"," ").Replace("\n"," ").Trim();
            if(name.Length==0)name="未命名";
            string[] lines={"SAITRI lab 1",name,previewOnly?"preview":"brush","","","",path??""};
            if(pen!=null)
            {
                lines[3]=String.Join(" ",new[]{pen.Size,pen.Density,pen.Minimum,pen.Hardness,pen.Blend,pen.Grain,
                    pen.Spacing,pen.Pressure,(double)pen.Color}.Select(n=>n.ToString("R",Inv)));
                lines[4]=Encode(pen.Tip);lines[5]=Encode(pen.Texture);
            }
            GuideData.WriteTextAtomically(file,String.Join("\n",lines)+"\n");
        }

        internal static LabItem Read(string file)
        {
            if(new FileInfo(file).Length>18*1024*1024)throw new InvalidDataException();
            string[] lines=File.ReadAllLines(file);
            if(lines.Length!=7||lines[0]!="SAITRI lab 1"||lines[1].Length>512)throw new InvalidDataException("工作台文件无法识别。");
            var item=new LabItem{FileName=file,Name=lines[1],PreviewOnly=lines[2]=="preview",Data=lines[6]};
            if(lines[3].Length>0)
            {
                var values=lines[3].Split(' ').Select(n=>Double.Parse(n,Inv)).ToArray();
                if(values.Length!=9||values.Any(n=>Double.IsInfinity(n)||Double.IsNaN(n)))throw new InvalidDataException();
                item.Recipe=new InkRecipe{Size=values[0],Density=values[1],Minimum=values[2],Hardness=values[3],
                    Blend=values[4],Grain=values[5],Spacing=values[6],Pressure=values[7],Color=(int)values[8],
                    Tip=Decode(lines[4]),Texture=Decode(lines[5])};
            }
            if(item.Data.Length>0)PenPacket.Read(item.Data);
            return item;
        }

        internal static List<string> Files(string folder)
        {
            if(!Directory.Exists(folder))return new List<string>();
            return Directory.EnumerateFiles(folder,"*.saitri").OrderByDescending(File.GetLastWriteTimeUtc).ToList();
        }

        internal static string NewFile(string directory)
        {return Path.Combine(directory,Guid.NewGuid().ToString("N")+".saitri");}
        internal static List<LabItem> Paths()
        {
            var items=new List<LabItem>();
            try
            {
                foreach(string file in Files(Tracks))
                    try {var item=Read(file);if(item.Data.Length>0)items.Add(item);}
                    catch(Exception ex){if(!Recoverable(ex))throw;}
            }
            catch(Exception ex){if(!Recoverable(ex))throw;}
            return items;
        }
        internal static void SavePath(string name,string path){Store(NewFile(Tracks),name,null,path);}
        internal static bool Recoverable(Exception e)
        {
            return UserSwatch.ImageError(e)||e is FormatException||e is InvalidDataException||e is OverflowException||
                e is System.Security.SecurityException||e is UnauthorizedAccessException||e is IOException;
        }
    }
}
