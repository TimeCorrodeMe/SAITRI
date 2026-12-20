using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class PsPreset
    {
        internal string Name="",Group="",Key="",Tool="",Uid="",SampleId="",Search,PreviewFile;
        internal int Index;
        internal bool LiveOnly;
        internal double Size,Hardness=-1,Roundness=100,Angle;
    }

    // Photoshop keeps the ordered presets in desc and the folders in phry.
    // samp contains reusable masks, not a list of brushes. Read it separately.
    internal static class PsCatalog
    {
        private const int MaxRecords=100000;
        private static InvalidDataException Invalid()
        {return new InvalidDataException("Photoshop 画笔目录不完整或版本不受支持。");}

        private static bool FileError(Exception e)
        {
            return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ||
                   e is System.Security.SecurityException || e is NotSupportedException;
        }

        internal static List<PsPreset> Load(out string file)
        {
            file=null;
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Adobe");
            try
            {
                if(!Directory.Exists(root))return new List<PsPreset>();
                var candidates=Directory.EnumerateDirectories(root,"Adobe Photoshop *")
                    .Select(dir=>Path.Combine(dir,Path.GetFileName(dir)+" Settings","Brushes.psp"))
                    .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc)
                    .ThenByDescending(x=>x,StringComparer.OrdinalIgnoreCase);
                file=candidates.FirstOrDefault();
                if(file!=null)return Read(file);
            }
            catch(Exception e){if(!FileError(e))throw;}
            return new List<PsPreset>();
        }

        private static FileStream Open(string file)
        {
            return new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        }
        private static byte[] Bytes(Stream stream,int count)
        {
            if(count<0||count>stream.Length-stream.Position)throw Invalid();
            var bytes=new byte[count];
            int n=0;
            while(n<count)
            {
                int read=stream.Read(bytes,n,count-n);
                if(read==0)throw Invalid();
                n+=read;
            }
            return bytes;
        }
        private static int Int32BE(byte[] b,int p)
        {
            return (b[p]<<24)|(b[p+1]<<16)|(b[p+2]<<8)|b[p+3];
        }

        // Seek across the potentially very large texture and sample sections.
        private static void Sections(Stream stream,Action<string,int,int> visit)
        {
            var header=Bytes(stream,4);
            if(header[0]!=0 || header[1]<6 || header[1]>10 || header[2]!=0 ||
                (header[3]!=1&&header[3]!=2))throw Invalid();
            for(int section=0;stream.Position<stream.Length;section++)
            {
                if(section>=128)throw Invalid();
                var block=Bytes(stream,12);
                if(Encoding.ASCII.GetString(block,0,4)!="8BIM")throw Invalid();
                int size=Int32BE(block,8);
                if(size<0||size>stream.Length-stream.Position)throw Invalid();
                long end=stream.Position+size;
                visit(Encoding.ASCII.GetString(block,4,4),size,header[3]);
                stream.Position=end;
                while(stream.Position<stream.Length&&(stream.Position&3)!=0)
                {
                    if(stream.ReadByte()==0)continue;
                    stream.Position--;break;
                }
            }
        }

        internal static List<PsPreset> Read(string file)
        {
            byte[] descriptors=null,folders=null;
            using(var stream=Open(file))
            {
                Sections(stream,delegate(string tag,int size,int sub){
                    if(tag=="desc")
                    {
                        if(descriptors!=null||size>64*1024*1024)throw Invalid();
                        descriptors=Bytes(stream,size);
                    }
                    else if(tag=="phry"&&size<=16*1024*1024)folders=Bytes(stream,size);
                });
            }
            if(descriptors==null)throw Invalid();
            var pens=new Reader(descriptors).ReadList(false);
            if(folders!=null)
            {
                // A damaged hierarchy must not shift names onto another preset.
                try
                {
                    var groups=new Reader(folders).ReadList(true);
                    if(groups.Count==pens.Count)
                        for(int i=0;i<pens.Count;i++)pens[i].Group=groups[i].Group;
                }
                catch(InvalidDataException){}
            }
            return pens;
        }

        // A large library can contain thousands of high-resolution masks. Keep
        // just the framed data locations until a visible card needs its tip.
        internal sealed class Tip
        {
            internal string File,Id;
            internal long Offset;
            internal int Length,Header;
            internal BitmapSource Read()
            {
                using(var stream=Open(File))
                {
                    stream.Position=Offset;
                    var data=Bytes(stream,Length);
                    if(data[0]!=36||Encoding.ASCII.GetString(data,1,36)!=Id)throw Invalid();
                    return BrushExchange.PsMask(data,Header,Id);
                }
            }
        }

        internal static Dictionary<string,Tip> LoadTips(string file)
        {
            var result=new Dictionary<string,Tip>(StringComparer.OrdinalIgnoreCase);
            if(String.IsNullOrEmpty(file))return result;
            try
            {
                using(var stream=Open(file))
                {
                    Sections(stream,delegate(string tag,int size,int sub){
                        if(tag!="samp")return;
                        long end=stream.Position+size;
                        int header=sub==1?47:301;
                        for(int item=0;item<MaxRecords&&stream.Position<=end-4;item++)
                        {
                            int count=Int32BE(Bytes(stream,4),0);
                            long start=stream.Position;
                            if(count<0||count>end-start)throw Invalid();
                            if(count>=header+19&&count<=BrushExchange.PsMaskLimit&&stream.ReadByte()==36)
                            {
                                string id=Encoding.ASCII.GetString(Bytes(stream,36));
                                result[id]=new Tip{File=file,Id=id,Offset=start,Length=count,Header=header};
                            }
                            stream.Position=Math.Min(end,start+count+(4-count%4)%4);
                        }
                    });
                }
            }
            catch(Exception e){if(!FileError(e))throw;}
            return result;
        }

        // ActionDescriptor version 16. The same key may reappear under dualBrush
        // or toolOptions, so only the immediate Brsh object supplies the main tip.
        private sealed class Reader
        {
            private readonly byte[] b;
            private int at;
            internal Reader(byte[] data){b=data;}
            private int Take(int n)
            {
                if(n<0||n>b.Length-at)throw Invalid();
                int p=at;at+=n;return p;
            }
            private int Number(){return Int32BE(b,Take(4));}
            private int Count(int limit)
            {
                int n=Number();
                if(n<0||n>limit)throw Invalid();
                return n;
            }
            private string Four(){return Encoding.ASCII.GetString(b,Take(4),4);}
            private string Key()
            {
                int length=Count(4096);
                return length==0?Four():Encoding.ASCII.GetString(b,Take(length),length);
            }
            private string Text(bool keep)
            {
                int length=Count(1024*1024)*2;
                int offset=Take(length);
                if(!keep)return "";
                if(length>16384)throw Invalid();
                return Encoding.BigEndianUnicode.GetString(b,offset,length).TrimEnd('\0');
            }
            private string Class(){Text(false);return Key();}
            private double Real()
            {
                long bits=((long)Number()<<32)|(uint)Number();
                return BitConverter.Int64BitsToDouble(bits);
            }
            private static string Tool(string id)
            {
                switch(id)
                {
                    case "PbTl":return "paintbrushTool";
                    case "SmTl":return "smudgeTool";
                    case "MixB":return "wetBrushTool";
                    case "ErTl":return "eraserTool";
                    default:return id;
                }
            }
            private void Properties(int depth,PsPreset pen,bool tip,bool computed=false)
            {
                int count=Count(MaxRecords);
                for(int i=0;i<count;i++)Value(depth,pen,tip,Key(),Four(),computed);
            }
            private void Value(int depth,PsPreset pen,bool tip,string key,string kind,bool computed=false)
            {
                if(depth>32)throw Invalid();
                switch(kind)
                {
                    case "Objc":case "GlbO":
                        string type=Class();
                        if(pen!=null&&!tip&&key=="toolOptions")pen.Tool=Tool(type);
                        var main=pen!=null&&!tip&&key=="Brsh";
                        Properties(depth+1,main?pen:null,main,main&&type=="computedBrush");
                        break;
                    case "VlLs":
                        int n=Count(MaxRecords);
                        for(int i=0;i<n;i++)Value(depth+1,null,false,"",Four());
                        break;
                    case "TEXT":
                        if(pen!=null&&!tip&&key=="Nm  ")pen.Name=Text(true);
                        else if(pen!=null&&!tip&&key=="zuid")pen.Uid=Text(true);
                        else if(pen!=null&&tip&&key=="sampledData")pen.SampleId=Text(true);
                        else Text(false);
                        break;
                    case "UntF":case "doub":
                        string unit=kind=="UntF"?Four():"#Pxl";
                        double v=Real();
                        if(pen!=null&&tip&&key=="Dmtr"&&unit=="#Pxl"&&v>0&&v<=100000)pen.Size=v;
                        if(computed)
                        {
                            if(key=="Hrdn"&&unit=="#Prc"&&v>=0&&v<=100)pen.Hardness=v;
                            if(key=="Rndn"&&unit=="#Prc"&&v>0&&v<=100)pen.Roundness=v;
                            if(key=="Angl"&&unit=="#Ang"&&v>=-360&&v<=360)pen.Angle=v;
                        }
                        break;
                    case "bool":Take(1);break;
                    case "long":Take(4);break;
                    case "comp":Take(8);break;
                    case "enum":Key();Key();break;
                    case "type":case "GlbC":Class();break;
                    case "tdta":case "alis":case "Pth ":Take(Number());break;
                    default:throw Invalid();
                }
            }

            internal List<PsPreset> ReadList(bool hierarchy)
            {
                if(Number()!=16)throw Invalid();
                Class();
                int total=Count(4096);
                bool seen=false;
                var result=new List<PsPreset>();
                var groups=new List<string>();
                var repeats=new Dictionary<string,int>(StringComparer.Ordinal);
                using(var sha=SHA256.Create())
                for(int field=0;field<total;field++)
                {
                    string name=Key(),type=Four();
                    if(name!=(hierarchy?"hierarchy":"Brsh"))
                    {
                        Value(0,null,false,name,type);
                        continue;
                    }
                    if(seen||type!="VlLs")throw Invalid();
                    seen=true;
                    int length=Count(MaxRecords);
                    string path="";
                    for(int row=0;row<length;row++)
                    {
                        int start=at;
                        if(Four()!="Objc")throw Invalid();
                        string kind=Class();
                        var pen=new PsPreset();
                        Properties(0,pen,false);
                        if(hierarchy)
                        {
                            if(kind=="Grup"&&groups.Count<64)groups.Add(pen.Name);
                            else if(kind=="groupEnd"&&groups.Count>0)groups.RemoveAt(groups.Count-1);
                            else if(kind=="preset"){pen.Group=path;result.Add(pen);continue;}
                            else throw Invalid();
                            path=String.Join(" / ",groups);
                            if(path.Length>16384)throw Invalid();
                            continue;
                        }
                        if(kind!="brushPreset"||String.IsNullOrWhiteSpace(pen.Name))throw Invalid();
                        pen.Index=result.Count+1;
                        var hash=sha.ComputeHash(b,start,at-start);
                        string id=BitConverter.ToString(hash,0,16).Replace("-","");
                        int rank;
                        repeats.TryGetValue(id,out rank);
                        repeats[id]=rank+1;
                        pen.Key=rank==0?id:id+"-"+rank.ToString(CultureInfo.InvariantCulture);
                        result.Add(pen);
                    }
                }
                if(!seen||groups.Count!=0)throw Invalid();
                return result;
            }
        }
    }

    internal static partial class BrushExchange
    {
        internal const int PsMaskLimit=EntryLimit;
        internal static BitmapSource PsMask(byte[] data,int header,string id)
        {
            var batch=new Batch();
            PhotoshopSample(batch,data,header,data.Length,id);
            var tip=batch.Items[0].Image;
            double scale=256.0/Math.Max(tip.PixelWidth,tip.PixelHeight);
            if(scale>=1)return tip;
            // A TransformedBitmap retains the full-resolution source. Detach the
            // reduced pixels so the gallery cache only keeps the thumbnail.
            var scaled=new TransformedBitmap(tip,new ScaleTransform(scale,scale));
            int w=scaled.PixelWidth,h=scaled.PixelHeight;
            var pixels=new byte[w*h*4];
            scaled.CopyPixels(pixels,w*4,0);
            var result=BitmapSource.Create(w,h,96,96,scaled.Format,null,pixels,w*4);
            result.Freeze();
            return result;
        }
    }
}
