using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private CardTrial activeTrial;
        private void EndCardTrial()
        {
            if(activeTrial!=null)activeTrial.Finish();
        }

        // Only the paper intercepts contact. The surrounding button keeps its
        // keyboard, caption, context menu, selection and drag/reorder behaviour.
        private sealed class CardTrial : FrameworkElement
        {
            private sealed class Model
            {
                internal BrushStudy Study;
                internal InkRecipe Recipe;
            }

            private readonly StudioWindow owner;
            private readonly BrushCardLayout layout;
            private readonly SaiProfile profile;
            private readonly SaiTool sai;
            private readonly PsPreset ps;
            private readonly BrushStudy builtin;
            private Task<Model> prepared;
            private ScrollViewer scroll;
            private CardInk ink;
            private List<PenPacket> pending;
            private StylusDevice device;
            private bool hasPressure;
            private bool Drawing { get { return owner.activeTrial==this; } }

            internal CardTrial(StudioWindow studio,BrushCardLayout card,object brush)
            {
                owner=studio;
                layout=card;
                sai=brush as SaiTool;
                if(sai!=null)profile=studio.galleryProfile;
                ps=brush as PsPreset;
                builtin=brush as BrushStudy;
                Cursor=Cursors.Cross;
                ToolTip="按住试画，抬笔恢复  ·  本地模拟";
                Stylus.SetIsFlicksEnabled(this,false);
                Stylus.SetIsPressAndHoldEnabled(this,false);
                Stylus.SetIsTapFeedbackEnabled(this,false);
                Stylus.SetIsTouchFeedbackEnabled(this,false);
                IsVisibleChanged+=delegate{if(!IsVisible)Finish();};
                Unloaded+=delegate{Finish();prepared=null;};
                SizeChanged+=delegate{
                    Finish();
                    Clip=new RectangleGeometry(new Rect(RenderSize),7,7);
                };
            }

            // Decode materials only for the pointed card. The Photoshop cache
            // already limits concurrent reads and may hold this sampled tip.
            private async Task<Model> Prepare()
            {
                var model=new Model{Study=builtin};
                try
                {
                    if(sai!=null)
                        await Task.Run(delegate{model.Recipe=CardInk.PrepareSai(profile,sai,out model.Study);});
                    PsCatalog.Tip mask;
                    if(ps!=null&&!String.IsNullOrEmpty(ps.SampleId)&&owner.psTips.TryGetValue(ps.SampleId,out mask))
                        model.Recipe=new InkRecipe{Tip=await owner.psThumbs.Get(mask,mask.Read)};
                }
                catch(Exception e)
                {
                    if(!LabStorage.Recoverable(e))throw;
                    if(sai!=null)return null;
                }
                return model;
            }

            protected override void OnMouseEnter(MouseEventArgs e)
            {
                base.OnMouseEnter(e);
                if(!owner.IsScrolling&&owner.activeTrial==null&&prepared==null)prepared=Prepare();
            }

            protected override void OnMouseLeave(MouseEventArgs e)
            {
                if(!Drawing)prepared=null;
                base.OnMouseLeave(e);
            }

            protected override void OnRender(DrawingContext dc)
            {
                var area=new Rect(RenderSize);
                if(!Drawing)
                {
                    dc.DrawRectangle(Brushes.Transparent,null,area);
                    return;
                }
                if(ink==null)dc.DrawRectangle(Brushes.White,null,area);
                else dc.DrawImage(ink.Flush(),area);
            }

            private async void Begin(Point point,double pressure)
            {
                if(Drawing||ActualWidth<1||ActualHeight<1)return;
                owner.EndCardTrial();
                owner.StopScroll();
                owner.activeTrial=this;
                InkClock.PauseIn(layout);
                layout.ShowTrial(true,device!=null||hasPressure,hasPressure);
                ToolTipService.SetIsEnabled(this,false);
                scroll=InkClock.Viewport(this);
                if(scroll!=null)scroll.ScrollChanged+=Scrolled;
                // The queue belongs to this contact, never to the card's next
                // use. A late disk read must not draw after release or reuse.
                var queue=pending=new List<PenPacket>();
                Record(point,pressure,true);
                if(!Drawing)return;
                var model=await (prepared??(prepared=Prepare()));
                if(pending!=queue)return;
                if(model==null)
                {
                    Finish();
                    owner.BrushMessage("画笔素材读取失败，请刷新画笔库后重试。");
                    return;
                }
                ink=new CardInk(model.Study,profile,sai,ps,model.Recipe,ActualWidth,ActualHeight);
                foreach(var p in queue)ink.Add(p.X,p.Y,p.Pressure,p.Begin);
                pending=null;
                InvalidateVisual();
            }

            private void Record(Point point,double pressure,bool first)
            {
                if(!Drawing)return;
                if(!new Rect(RenderSize).Contains(point)){Finish();return;}
                double u=point.X/ActualWidth,v=point.Y/ActualHeight;
                if(ink==null)pending.Add(new PenPacket(u,v,pressure,0,PenPacket.Pen,first));
                else ink.Add(u,v,pressure,first);
                if(hasPressure)layout.ReadPressure(pressure);
                // WPF coalesces invalidations. Flush the dirty region once per
                // frame, even if the pen delivered many packets in one event.
                InvalidateVisual();
            }

            private void Scrolled(object sender,ScrollChangedEventArgs e)
            {
                if(e.VerticalChange!=0||e.HorizontalChange!=0)Finish();
            }

            internal void Finish()
            {
                if(!Drawing)return;
                owner.activeTrial=null;
                pending=null;
                ink=null;
                device=null;
                hasPressure=false;
                if(scroll!=null)scroll.ScrollChanged-=Scrolled;
                scroll=null;
                if(IsStylusCaptured)ReleaseStylusCapture();
                if(IsMouseCaptured)ReleaseMouseCapture();
                if(!IsMouseOver)prepared=null;
                ToolTipService.SetIsEnabled(this,true);
                layout.ShowTrial(false);
                InkClock.ResumeIn(layout);
                InvalidateVisual();
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                e.Handled=true;
                if(!Drawing&&e.StylusDevice==null&&CaptureMouse())Begin(e.GetPosition(this),1);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if(!Drawing||device!=null||e.StylusDevice!=null)return;
                if(e.LeftButton!=MouseButtonState.Pressed)Finish();
                else Record(e.GetPosition(this),1,false);
                e.Handled=true;
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(Drawing&&device==null)Finish();
                e.Handled=true;
            }

            protected override void OnLostMouseCapture(MouseEventArgs e)
            {
                if(device==null)Finish();
                base.OnLostMouseCapture(e);
            }

            private void RecordPen(StylusPointCollection points,int start)
            {
                for(int i=start;i<points.Count&&Drawing;i++)
                {
                    var p=points[i];
                    Record(new Point(p.X,p.Y),hasPressure?p.PressureFactor:1,false);
                }
            }

            protected override void OnStylusDown(StylusDownEventArgs e)
            {
                var tablet=e.StylusDevice.TabletDevice;
                if(tablet.Type==TabletDeviceType.Touch)return;
                e.Handled=true;
                var points=e.GetStylusPoints(this);
                if(Drawing||points.Count==0||!CaptureStylus())return;
                device=e.StylusDevice;
                hasPressure=(tablet.TabletHardwareCapabilities&TabletHardwareCapabilities.SupportsPressure)!=0;
                var p=points[0];
                Begin(new Point(p.X,p.Y),hasPressure?p.PressureFactor:1);
                RecordPen(points,1);
            }

            protected override void OnStylusMove(StylusEventArgs e)
            {
                if(!Drawing||device!=e.StylusDevice)return;
                RecordPen(e.GetStylusPoints(this),0);
                e.Handled=true;
            }

            protected override void OnStylusUp(StylusEventArgs e)
            {
                if(device!=e.StylusDevice)return;
                Finish();
                e.Handled=true;
            }

            protected override void OnLostStylusCapture(StylusEventArgs e)
            {
                if(device==e.StylusDevice)Finish();
                base.OnLostStylusCapture(e);
            }

            protected override void OnStylusOutOfRange(StylusEventArgs e)
            {
                if(device==e.StylusDevice)Finish();
                base.OnStylusOutOfRange(e);
            }
        }
    }
}
