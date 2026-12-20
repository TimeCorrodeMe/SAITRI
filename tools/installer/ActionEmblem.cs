using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;
using ShapePath=System.Windows.Shapes.Path;

namespace SaitriSetup
{
    // The large illustration uses the actual parts of the Windows icon. Each
    // transform is shared by all the highlights and contours on the same piece.
    sealed class ActionEmblem : Canvas
    {
        readonly bool remove;
        readonly RotateTransform lid=new RotateTransform(0,6,25);
        readonly ScaleTransform plant=new ScaleTransform(1,1,32,30);
        readonly TranslateTransform drift=new TranslateTransform();
        readonly ScaleTransform zoom=new ScaleTransform(1,1,32,32);
        readonly ScaleTransform glint=new ScaleTransform(1,1,32,24);

        internal ActionEmblem(bool remove)
        {
            this.remove=remove;
            Width=Height=64;
            RenderTransform=zoom;
            var sheet=new XmlDocument();
            using(var stream=Artwork.Resource("Actions.svg"))sheet.Load(stream);
            var board=sheet.SelectSingleNode(remove?"//*[@id='remove']":"//*[@id='setup']");
            foreach(XmlElement part in board.ChildNodes)
            {
                string name=part.GetAttribute("data-part");
                var path=new ShapePath{Data=Geometry.Parse(part.GetAttribute("d")),Tag=name,Fill=ActionArt.Fill(sheet,part)};
                switch(name){
                    case "handle":case "grip":case "handle-shadow":case "cover":case "cover-band":
                    case "cover-light":case "gleam":case "enamel":case "edge-light":
                        path.RenderTransform=lid;break;
                    case "drift":case "drift-light":
                        path.RenderTransform=drift;break;
                    case "bud-border":case "bud":case "bud-glint":case "leaf-border":case "leaf":case "vein":
                        path.RenderTransform=plant;break;
                    case "spark":path.RenderTransform=glint;break;
                }
                path.Data.Freeze();path.Fill.Freeze();
                Children.Add(path);
            }
        }

        static void Scale(ScaleTransform t,double from,double to,double ms,double delay=0)
        {
            t.ScaleX=t.ScaleY=from;
            var change=Artwork.Ease(from,to,ms,delay);
            t.BeginAnimation(ScaleTransform.ScaleXProperty,change);
            t.BeginAnimation(ScaleTransform.ScaleYProperty,change);
        }

        internal void Enter()
        {
            BeginAnimation(OpacityProperty,Artwork.Ease(0,1,205));
            Scale(zoom,.83,1,440);
            Scale(glint,.1,1,390,233);
            if(remove){
                lid.Angle=12;
                lid.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(12,0,410,85));
                drift.X=-5;drift.Y=6;
                drift.BeginAnimation(TranslateTransform.XProperty,Artwork.Ease(-5,0,490,158));
                drift.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(6,0,490,158));
            }else Scale(plant,.12,1,490,130);
        }

        internal void Leave()
        {
            Scale(zoom,zoom.ScaleX,remove?.67:.84,270);
            if(remove){
                lid.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(lid.Angle,-9,265));
                drift.BeginAnimation(TranslateTransform.XProperty,Artwork.Ease(drift.X,7,285));
                drift.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(drift.Y,-9,285));
            }else Scale(plant,plant.ScaleX,1.18,255);
            BeginAnimation(OpacityProperty,Artwork.Ease(Opacity,0,205,48));
        }
    }
}
