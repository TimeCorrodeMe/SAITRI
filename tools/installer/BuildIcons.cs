using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

// Packaging only. Use the complete silhouette on each artboard. The application and tray have their own ICOs.
internal static class BuildIcons
{
    static readonly int[] Sizes={16,20,24,32,40,48,64,128,256};

    static byte[] Frame(XmlDocument sheet,string name,int size)
    {
        bool small=size<=24;
        var group=sheet.SelectSingleNode("//*[@id='"+name+(small?"-small":"")+"']");
        double scale=size/64d;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale,scale));
            foreach(XmlElement path in group.ChildNodes)
            {
                dc.DrawGeometry(SaitriSetup.ActionArt.Fill(sheet,path),null,Geometry.Parse(path.GetAttribute("d")));
            }
            dc.Pop();
        }
        var image=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        image.Render(drawing);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var output=new MemoryStream()){encoder.Save(output);return output.ToArray();}
    }

    // Each ICO entry stores a native-size PNG. A zero side length denotes 256.
    static void Write(XmlDocument sheet,string name,string folder)
    {
        var frames=new List<byte[]>();
        foreach(int size in Sizes)
        {
            var frame=Frame(sheet,name,size);
            frames.Add(frame);
            if(size==128)File.WriteAllBytes(Path.Combine(folder,name+".png"),frame);
        }
        using(var ico=new BinaryWriter(File.Create(Path.Combine(folder,name+".ico"))))
        {
            ico.Write((short)0);ico.Write((short)1);ico.Write((short)Sizes.Length);
            int offset=6+16*Sizes.Length;
            for(int i=0;i<Sizes.Length;i++)
            {
                byte side=unchecked((byte)Sizes[i]);
                ico.Write(side);ico.Write(side);ico.Write((short)0);
                ico.Write((short)1);ico.Write((short)32);
                ico.Write(frames[i].Length);ico.Write(offset);
                offset+=frames[i].Length;
            }
            foreach(var frame in frames)ico.Write(frame);
        }
    }

    [STAThread] static void Main(string[] args)
    {
        // Offscreen packaging must also rasterize when Windows has powered down the display.
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
        string root=Path.GetFullPath(args[0]);
        var sheet=new XmlDocument();
        sheet.Load(Path.Combine(root,"actions","Actions.svg"));
        foreach(string name in new[]{"setup","remove"})Write(sheet,name,args[1]);
    }
}
