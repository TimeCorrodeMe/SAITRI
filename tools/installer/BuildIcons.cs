using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

// Packaging only. Keep the existing optical masters for the application and tray.
internal static class BuildIcons
{
    static readonly int[] Sizes={16,20,24,32,40,48,64,128,256};

    static Color Rgb(string text){return (Color)ColorConverter.ConvertFromString(text);}

    static Brush Fill(XmlDocument sheet,XmlElement path)
    {
        string fill=path.GetAttribute("fill");
        if(!fill.StartsWith("url(#",StringComparison.Ordinal))return new SolidColorBrush(Rgb(fill));
        var gradient=(XmlElement)sheet.SelectSingleNode("//*[@id='"+fill.Substring(5,fill.Length-6)+"']");
        var stops=gradient.GetElementsByTagName("stop");
        Func<string,double> value=name=>Double.Parse(gradient.GetAttribute(name),System.Globalization.CultureInfo.InvariantCulture);
        return new LinearGradientBrush(Rgb(((XmlElement)stops[0]).GetAttribute("stop-color")),
            Rgb(((XmlElement)stops[1]).GetAttribute("stop-color")),
            new Point(value("x1"),value("y1")),new Point(value("x2"),value("y2")));
    }

    static byte[] Frame(XmlDocument app,XmlDocument sheet,string name,int size)
    {
        bool small=size<=24;
        var group=sheet.SelectSingleNode("//*[@id='"+name+(small?"-small":"")+"']");
        int badge=(int)Math.Round(size*(small?.545:size<=40?.46875:.423));
        double scale=badge/64d;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())
        {
            // Move the flower as a whole to leave space for the action glyph.
            // Keep a wider rim and a plain ground for small Windows list views.
            double unit=size/100d;
            var tile=(XmlElement)app.SelectSingleNode("//*[@id='tile']");
            var mark=(XmlElement)app.SelectSingleNode("//*[@id='nocturne']");
            Brush ground=new SolidColorBrush(Rgb("#141C30"));
            if(!small)
            {
                var gradient=new RadialGradientBrush{Center=new Point(.5,.29),GradientOrigin=new Point(.5,.29),RadiusX=.72,RadiusY=.72};
                foreach(XmlElement stop in app.GetElementsByTagName("stop"))
                    gradient.GradientStops.Add(new GradientStop(Rgb(stop.GetAttribute("stop-color")),
                        Double.Parse(stop.GetAttribute("offset"),System.Globalization.CultureInfo.InvariantCulture)));
                ground=gradient;
            }
            dc.PushTransform(new ScaleTransform(unit,unit));
            var rim=new SolidColorBrush(Rgb(tile.GetAttribute("stroke"))){Opacity=small?.37:.2};
            dc.DrawGeometry(ground,new Pen(rim,small?1.9:.86),Geometry.Parse(tile.GetAttribute("d")));
            double offset=small?5:8.7,flower=small?.592:size<=40?.585:.62;
            dc.PushTransform(new MatrixTransform(flower,0,0,flower,offset,offset));
            dc.DrawGeometry(new SolidColorBrush(Rgb(mark.GetAttribute("fill"))),null,Geometry.Parse(mark.GetAttribute("d")));
            dc.Pop();
            if(size>=48)
            {
                // The fine orbit is dropped below 48 px. It keeps the same
                // upward sweep as the engraving on the launch window.
                dc.DrawGeometry(new SolidColorBrush(Rgb("#9176B9BE")),null,
                    Geometry.Parse("M9 80 C47 79 75 58 81 26 C76 60 47 80 9 80Z"));
                dc.DrawGeometry(new SolidColorBrush(Rgb("#7066A4B4")),null,
                    Geometry.Parse("M15 88 Q46 85 60 64 Q47 85 15 88Z"));
                dc.DrawGeometry(new SolidColorBrush(Rgb("#DDCCF4F1")),null,
                    Geometry.Parse("M26 75 Q26.3 77.53 28.6 78 Q26.3 78.47 26 81 Q25.7 78.47 23.4 78 Q25.7 77.53 26 75Z"));
                dc.DrawGeometry(new SolidColorBrush(Rgb("#FFDEA6")),null,
                    Geometry.Parse("M81 20 Q81.8 25.5 86 26 Q81.8 26.5 81 32 Q80.2 26.5 76 26 Q80.2 25.5 81 20Z"));
            }
            dc.Pop();
            double position=size-badge-(size>=48?unit:0);
            dc.PushTransform(new MatrixTransform(scale,0,0,scale,position,position));
            foreach(XmlElement path in group.ChildNodes)
            {
                dc.DrawGeometry(Fill(sheet,path),null,Geometry.Parse(path.GetAttribute("d")));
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
    static void Write(XmlDocument app,XmlDocument sheet,string name,string folder)
    {
        var frames=new List<byte[]>();
        foreach(int size in Sizes)
        {
            var frame=Frame(app,sheet,name,size);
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
        var app=new XmlDocument();app.Load(Path.Combine(root,"..","brand","app.svg"));
        var sheet=new XmlDocument();
        sheet.Load(Path.Combine(root,"actions","Actions.svg"));
        foreach(string name in new[]{"setup","remove"})Write(app,sheet,name,args[1]);
    }
}
