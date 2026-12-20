using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // The reference follows the very same zoom and pan as the result.
        // The wipe and its thumb stay in viewport coordinates. Only the strip
        // under the thumb captures input, leaving the paper free to pan.
        private sealed class WorkflowDivider : Slider
        {
            private readonly Border left=PreviewFrame(null,5);
            private static readonly Brush edge=ColorBrush(0x476172);
            private readonly RectangleGeometry gate=new RectangleGeometry();
            private readonly TranslateTransform offset=new TranslateTransform();
            private readonly SampleLens lens;
            private readonly Border grip;
            private double aspect;
            internal readonly Grid View;
            internal Action Exit;
            internal Action<bool> Drag;

            internal WorkflowDivider(SampleLens viewer,Border paper)
            {
                lens=viewer;
                left.RenderTransformOrigin=paper.RenderTransformOrigin;
                left.RenderTransform=paper.RenderTransform;
                var pane=new Grid{Clip=gate,IsHitTestVisible=false,Children={left}};
                var mark=new MotionIcon("ink-split",Brushes.White,21);
                grip=new Border{Width=34,Height=34,CornerRadius=new CornerRadius(17),Background=ColorBrush(0x1D5358),
                    BorderBrush=Brushes.White,BorderThickness=new Thickness(1.5),Child=mark,IsHitTestVisible=false,
                    HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,RenderTransform=offset};
                View=new Grid{ClipToBounds=true,Visibility=Visibility.Collapsed,Children={pane,this,grip}};
                Minimum=0;Maximum=100;Value=50;SmallChange=1;LargeChange=10;
                var blank=new FrameworkElementFactory(typeof(Border));
                blank.SetValue(IsHitTestVisibleProperty,false);
                Template=new ControlTemplate(typeof(Slider)){VisualTree=blank};
                Cursor=Cursors.SizeWE;
                FocusVisualStyle=null;
                Stylus.SetIsFlicksEnabled(this,false);
                Stylus.SetIsPressAndHoldEnabled(this,false);
                AutomationProperties.SetName(this,"前后对照分界");
                AutomationProperties.SetHelpText(this,"左侧为落笔前，右侧为落笔后。拖动或按左右键调整，Esc 返回落笔后。");
                MouseEnter+=delegate{mark.SetActive(true);};
                MouseLeave+=delegate{mark.SetActive(false);};
                IsKeyboardFocusedChanged+=delegate{grip.BorderBrush=IsKeyboardFocused?ColorBrush(0xFFD28C):Brushes.White;};
                IsMouseCapturedChanged+=delegate{if(Drag!=null)Drag(IsMouseCaptured);};
                IsVisibleChanged+=delegate{if(!IsVisible&&IsMouseCaptured)ReleaseMouseCapture();};
                ValueChanged+=delegate{Position();};
                SizeChanged+=delegate{Position();};
                lens.ZoomChanged+=delegate{Position();};
            }

            internal void Show(UIElement reference,Brush ground,double ratio)
            {
                aspect=ratio;
                left.Background=ground;
                left.Child=reference;
                if(Value<5||Value>95)Value=50;
                View.Visibility=Visibility.Visible;
                Position();
            }

            internal void Hide()
            {
                if(IsMouseCaptured)ReleaseMouseCapture();
                View.Visibility=Visibility.Collapsed;
                left.Child=null;
            }

            private double Span
            {
                get{return lens.Enlarged?ActualWidth:Math.Min(ActualWidth,ActualHeight*aspect);}
            }

            private void Position()
            {
                if(View.Visibility!=Visibility.Visible)return;
                double x=ActualWidth*.5+(Value*.01-.5)*Span;
                gate.Rect=new Rect(0,0,x,ActualHeight);
                offset.X=Math.Max(0,Math.Min(ActualWidth-grip.Width,x-grip.Width*.5));
                // Keep the detail at the centre of a magnified view unobscured.
                offset.Y=Math.Max(0,ActualHeight-grip.Height-Math.Max(8,ActualHeight*.09));
                InvalidateVisual();
            }

            private void Slide(MouseEventArgs e)
            {
                Value=50+(e.GetPosition(this).X-ActualWidth*.5)*100/Math.Max(1,Span);
                e.Handled=true;
            }

            protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                if(!CaptureMouse())return;
                Focus();
                Slide(e);
            }
            protected override void OnPreviewMouseMove(MouseEventArgs e)
            {
                if(!IsMouseCaptured)return;
                if(e.LeftButton==MouseButtonState.Pressed)Slide(e);
                else ReleaseMouseCapture();
            }
            protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(!IsMouseCaptured)return;
                Slide(e);
                ReleaseMouseCapture();
            }

            protected override void OnRender(DrawingContext dc)
            {
                double x=gate.Rect.Width;
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(offset.X-3,0,grip.Width+6,ActualHeight));
                dc.DrawRectangle(edge,null,new Rect(x-1.5,0,3,ActualHeight));
                dc.DrawRectangle(Brushes.White,null,new Rect(x-.75,0,1.5,ActualHeight));
            }
        }
    }
}
