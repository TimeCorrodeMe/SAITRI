using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private static readonly Brush switchHover=ThemeBrush("#14266668","#1263DAD5");
        private static readonly Brush switchFace=ThemeBrush("#FFFFFF","#2B4257");
        private static readonly Brush switchEdge=ThemeBrush("#BCD8D7","#456075");
        private static readonly Brush pollen=ThemeBrush("#926021","#F1CE92");

        // Only the indicator travels. Buttons, keyboard focus and hit targets
        // stay in place, even when a choice is reversed during the transition.
        private sealed class GalleryChoices : Grid
        {
            private readonly StackPanel row=new StackPanel{Orientation=Orientation.Horizontal};
            private readonly TranslateTransform shift=new TranslateTransform();
            private readonly List<TextBlock> labels=new List<TextBlock>();
            private readonly double step;
            private readonly bool tabs;
            private int current=-1;

            internal GalleryChoices(double width,double height,bool underline=false)
            {
                step=width;
                Height=height;
                tabs=underline;
                VerticalAlignment=VerticalAlignment.Center;
                HorizontalAlignment=HorizontalAlignment.Left;
                Children.Add(new Border{
                    HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,
                    Width=tabs?width-16:width,Height=tabs?2:height,
                    Margin=new Thickness(tabs?8:0,0,0,0),
                    VerticalAlignment=tabs?VerticalAlignment.Bottom:VerticalAlignment.Center,
                    CornerRadius=new CornerRadius(tabs?1:height>40?8:6),
                    Background=tabs?Accent:switchFace,BorderBrush=switchEdge,
                    BorderThickness=new Thickness(tabs?0:1),RenderTransform=shift
                });
                Children.Add(row);
            }

            internal Button Add(string name,string icon=null,string detail=null)
            {
                var line=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                if(icon!=null)
                {
                    var glyph=(FrameworkElement)GuideIcons.Get(icon,Accent,detail==null?16:28);
                    glyph.Margin=new Thickness(0,0,detail!=null?10:step<60?2:6,0);
                    line.Children.Add(glyph);
                }
                var label=Label(name,detail==null?13:14,Muted,FontWeights.Medium);
                label.VerticalAlignment=VerticalAlignment.Center;
                labels.Add(label);
                if(detail==null)line.Children.Add(label);
                else
                {
                    var sub=Label(detail,11.5,Muted,FontWeights.Normal);
                    sub.Margin=new Thickness(0,2,0,0);
                    line.Children.Add(new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={label,sub}});
                }
                var button=MakeButton(name,line,Transparent,switchHover,Transparent,step,Height);
                button.BorderThickness=new Thickness(0);
                row.Children.Add(button);
                return button;
            }

            internal void Select(int index)
            {
                if(index==current)return;
                double from=shift.X;
                shift.X=index*step;
                if(current>=0&&MotionEnabled&&IsVisible)
                    Ease(shift,TranslateTransform.XProperty,from,shift.X,tabs?200:245);
                else shift.BeginAnimation(TranslateTransform.XProperty,null);
                current=index;
                for(int i=0;i<labels.Count;i++)
                {
                    bool active=i==index;
                    var button=(Button)row.Children[i];
                    var label=labels[i];
                    var line=(StackPanel)button.Content;
                    if(line.Children.Count>1)
                        FadeTo(line.Children[0],active?1:.68,160);
                    Tint(label,TextBlock.ForegroundProperty,active?Accent:Muted);
                    label.FontWeight=active?FontWeights.SemiBold:FontWeights.Medium;
                    AutomationProperties.SetItemStatus(button,active?"已选择":"");
                }
            }

            internal Border FrameControl()
            {
                return new Border{CornerRadius=new CornerRadius(8),Background=Subtle,Child=this,
                    Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center};
            }

            internal void ContinueFrom(GalleryChoices previous)
            {
                if(MotionEnabled&&IsVisible)
                    Ease(shift,TranslateTransform.XProperty,previous.shift.X,current*step,220);
            }
        }
    }
}
