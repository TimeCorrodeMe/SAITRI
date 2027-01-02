using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    internal sealed class OrbitWheel : Canvas
    {
        private const double O=OrbitLayout.Origin;
        private readonly OrbitSample.Cache cache=new OrbitSample.Cache();
        private readonly Canvas petals=new Canvas{Width=OrbitLayout.Side,Height=OrbitLayout.Side};
        private readonly RotateTransform drift=new RotateTransform(0,O,O);
        private readonly System.Windows.Shapes.Path track=new System.Windows.Shapes.Path{
            Stroke=SaitriWindow.Accent,StrokeThickness=2.6,StrokeStartLineCap=PenLineCap.Round,
            StrokeEndLineCap=PenLineCap.Round,IsHitTestVisible=false};
        private readonly Canvas hub=new Canvas{Width=154,Height=154};
        private readonly System.Windows.Shapes.Path progress=new System.Windows.Shapes.Path{
            Stroke=SaitriWindow.Accent,StrokeThickness=3.2,StrokeStartLineCap=PenLineCap.Round,
            StrokeEndLineCap=PenLineCap.Round,IsHitTestVisible=false};
        internal bool Training {get;private set;}
        private readonly ScaleTransform zoneScale=new ScaleTransform(1,1,77,77);
        private readonly ScaleTransform coreScale=new ScaleTransform(1,1,77,77);
        private readonly TextBlock title,detail,pageText,caption;
        internal readonly Button Previous,Next;
        private OrbitLayout layout=new OrbitLayout(8,0);
        private readonly List<OrbitPetal> tiles=new List<OrbitPetal>();
        private List<OrbitBrush> items;
        private OrbitCatalog catalog;
        private OrbitPlan plan;
        private CancellationTokenSource pending;
        private bool editing,locked,compact;
        internal bool Compact
        {
            get{return compact;}
            set
            {
                if(compact==value)return;
                compact=value;
                detail.FontSize=caption.FontSize=compact?14:11.5;
                pageText.FontSize=compact?13:11.5;
                foreach(var item in tiles)item.ResizeCaption(compact);
                if(items!=null)ShowItem();
            }
        }
        private string prompt;
        internal int Page {get;private set;}
        private bool homeOnly;
        internal bool HomeOnly
        {
            set
            {
                if(value==homeOnly)return;
                if(value&&Page!=0)Turn(-Page);
                homeOnly=value;
                Previous.Visibility=Next.Visibility=Pages>1?Visibility.Visible:Visibility.Hidden;
                pageText.Text=Pages>1?(Page+1)+" / "+Pages:"";
                if(items!=null)ShowItem();
            }
        }
        internal int Pages {get{return items==null||homeOnly?1:Math.Max(1,(items.Count+layout.Count-1)/layout.Count);}}
        internal int Selected {get;private set;}
        internal int Loading {get;private set;}
        internal bool HasBrushes {get{return items!=null&&items.Any(b=>b!=null);}}
        internal int Count {get{return layout.Count;}}
        internal bool Navigating {get{return Previous.IsMouseOver||Next.IsMouseOver||Previous.IsPressed||Next.IsPressed;}}
        internal Action<int> Pressed;
        internal Action<OrbitBrush> Rehearsed;
        internal Action<int,int> Swapped;
        private int held=-1;
        private Point start;
        private bool moving;
        private Border carry,carryMark;
        private TextBlock carryName;
        private readonly TranslateTransform carryPosition=new TranslateTransform();

        // A visual only. Hit testing and pen capture stay on the same wheel.
        private void CarryBrush()
        {
            if(carry==null)
            {
                var row=new DockPanel();
                carryMark=new Border{Width=33,Height=17,Background=SaitriWindow.Surface,Margin=new Thickness(0,0,6,0)};
                RenderOptions.SetBitmapScalingMode(carryMark,BitmapScalingMode.HighQuality);
                carryName=Line(67,12,SaitriWindow.Surface,FontWeights.SemiBold);
                carryName.VerticalAlignment=VerticalAlignment.Center;
                row.Children.Add(carryMark);row.Children.Add(carryName);
                carry=new Border{Width=126,Height=32,Padding=new Thickness(9,0,9,0),
                    BorderBrush=SaitriWindow.Surface,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),
                    Background=SaitriWindow.Ink,Child=row,IsHitTestVisible=false,RenderTransform=carryPosition};
                Children.Add(carry);
            }
            carry.Visibility=Visibility.Visible;
            carryName.Text=OrbitArt.DisplayName(Item(held).Name,67,12,false);
            CarrySample(tiles[held].Sample);
            OrbitArt.Fade(carry,.15,.97,80);
        }

        private void CarrySample(OrbitSample sample)
        {
            if(sample==null||sample.Mask==null)
            {
                carryMark.Background=null;carryMark.OpacityMask=null;
                carryMark.Child=GuideIcons.Get(held>=0&&Item(held)!=null&&Item(held).Eraser?"one-eraser":"brush",SaitriWindow.Surface,16);
                return;
            }
            carryMark.Child=null;carryMark.Background=SaitriWindow.Surface;
            carryMark.OpacityMask=new ImageBrush(sample.Mask){Stretch=Stretch.Uniform};
        }

        internal bool BeginMove(int slot,Point point)
        {
            if(!editing||locked||practicing||held>=0||slot<0||slot>=tiles.Count)return false;
            held=slot;start=point;moving=false;
            return true;
        }

        internal void MoveTo(Point point)
        {
            int at=Hit(point,new Point(O,O));
            if(!moving&&held>=0&&Page==0&&Item(held)!=null&&(point-start).Length>=8)
            {
                moving=true;
                CarryBrush();
                OrbitArt.Fade(tiles[held],tiles[held].Opacity,.51,80);
                if(IsMouseCaptured)Cursor=Cursors.SizeAll;
                ShowItem();
            }
            if(moving)
            {
                carryPosition.X=Math.Max(3,Math.Min(OrbitLayout.Side-carry.Width-3,point.X-carry.Width/2));
                carryPosition.Y=Math.Max(2,Math.Min(OrbitLayout.Side-carry.Height-2,point.Y-57));
                carry.Visibility=point.X>=0&&point.X<=OrbitLayout.Side&&point.Y>=0&&point.Y<=OrbitLayout.Side?
                    Visibility.Visible:Visibility.Hidden;
            }
            Indicate(at);
        }

        internal bool EndMove(int target,bool cancel)
        {
            if(held<0)return false;
            int from=held;
            bool swap=moving&&from!=target;
            bool click=!moving&&from==target;
            if(moving){carry.Visibility=Visibility.Hidden;carryMark.OpacityMask=null;}
            held=-1;moving=false;Cursor=null;
            if(IsMouseCaptured)ReleaseMouseCapture();
            OrbitArt.Fade(tiles[from],tiles[from].Opacity,1,100);
            ShowItem();
            if(!cancel&&target>=0&&target<tiles.Count)
            {
                if(swap&&Swapped!=null)Swapped(from,target);
                else if(click&&Pressed!=null)Pressed(target);
            }
            return true;
        }

        internal bool CancelEdit()
        {
            return EndMove(-1,true)||EndPractice(-1,true);
        }
        private int marked=-1;
        private bool practicing;

        internal void Mark(int slot)
        {
            marked=slot;
            if(!practicing)Indicate(slot);
        }

        internal bool StartPractice(Point p)
        {
            if(!editing||locked||practicing||!HasBrushes||Navigating||(p-new Point(O,O)).Length>layout.Zone-7)return false;
            practicing=true;
            Indicate(-1);
            ShowItem();
            return true;
        }

        internal bool EndPractice(int slot,bool cancel)
        {
            if(!practicing)return false;
            practicing=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            var brush=cancel?null:Item(slot);
            Indicate(brush==null?marked:slot);ShowItem();
            if(Rehearsed!=null)Rehearsed(brush);
            return true;
        }
        internal OrbitBrush Item(int slot)
        {
            return slot<0||slot>=tiles.Count?null:tiles[slot].Brush;
        }

        internal OrbitWheel()
        {
            Width=Height=OrbitLayout.Side;
            Background=Brushes.Transparent;
            Selected=-1;
            Children.Add(petals);
            track.RenderTransform=drift;track.Opacity=0;
            Children.Add(track);
            Place(this,hub,O-77,O-77);
            Children.Add(progress);
            hub.RenderTransform=new TransformGroup{Children={zoneScale,coreScale}};
            var plate=new Border{Width=150,Height=150,BorderThickness=new Thickness(1),
                BorderBrush=SaitriWindow.Halo,Background=SaitriWindow.Surface,CornerRadius=new CornerRadius(75)};
            Place(hub,plate,2,2);
            Place(hub,GuideIcons.Get("orbit",SaitriWindow.Accent,23),65.5,13);
            title=Line(128,16,SaitriWindow.Ink,FontWeights.SemiBold);
            detail=Line(124,11.5,SaitriWindow.Muted,FontWeights.Normal);
            Place(hub,title,13,40);Place(hub,detail,15,65);
            caption=Line(126,11.5,SaitriWindow.Accent,FontWeights.Medium);
            Place(hub,caption,14,85);
            Previous=Arrow(-1);
            Next=Arrow(1);
            pageText=Line(double.NaN,11.5,SaitriWindow.Muted,FontWeights.Medium);
            Place(hub,Previous,23,107);Place(hub,Next,106,107);
            var counter=new Viewbox{Width=56,Height=22,Child=pageText,StretchDirection=StretchDirection.DownOnly,
                IsHitTestVisible=false};
            Place(hub,counter,49,108);
            PreviewMouseWheel+=delegate(object s,MouseWheelEventArgs e){
                if(Training){e.Handled=true;return;}
                if(locked||Pages<=1)return;
                Turn(e.Delta>0?-1:1);e.Handled=true;
            };
            MouseMove+=delegate(object s,MouseEventArgs e){
                if(!editing||locked||Training)return;
                MoveTo(e.GetPosition(this));
            };
            MouseLeave+=delegate{if(editing&&!Training)Indicate(practicing?-1:marked);};
            LostMouseCapture+=delegate{CancelEdit();};
            MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
                if(held>=0)
                {
                    Point here=e.GetPosition(this);
                    MoveTo(here);
                    e.Handled=EndMove(Hit(here,new Point(O,O)),false);
                }
                else if(practicing)e.Handled=EndPractice(Hit(e.GetPosition(this),new Point(O,O)),false);
            };
            MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(!editing||Training||Pressed==null||locked||Navigating)return;
                Point p=e.GetPosition(this);
                if(StartPractice(p))
                {
                    e.Handled=true;
                    if(!CaptureMouse())EndPractice(-1,true);
                    return;
                }
                int at=Hit(p,new Point(O,O));
                if(at<0)return;
                e.Handled=true;
                if(BeginMove(at,p)&&!CaptureMouse())EndMove(-1,true);
            };
        }

        private Button Arrow(int direction)
        {
            var b=SaitriWindow.MakeButton(direction<0?"上一页":"下一页",
                GuideIcons.Get(direction<0?"chevron-left":"chevron-right",SaitriWindow.Accent,16),
                Brushes.Transparent,SaitriWindow.Hover,Brushes.Transparent,25,24);
            b.IsTabStop=b.Focusable=false;
            b.ClickMode=ClickMode.Press;
            b.Click+=delegate{Turn(direction);};
            return b;
        }

        private static TextBlock Line(double width,double size,Brush ink,FontWeight weight)
        {
            return new TextBlock{Width=width,TextAlignment=TextAlignment.Center,FontFamily=GuideTypography.Display,
                FontSize=size,FontWeight=weight,Foreground=ink,TextTrimming=TextTrimming.CharacterEllipsis,
                IsHitTestVisible=false};
        }

        private static void Place(Canvas canvas,UIElement item,double x,double y)
        {
            canvas.Children.Add(item);SetLeft(item,x);SetTop(item,y);
        }

        internal void Bind(OrbitCatalog source,OrbitPlan settings,bool editor,bool animate)
        {
            Stop();
            CancelEdit();marked=-1;
            catalog=source;plan=settings.Copy();
            editing=editor;locked=false;prompt=null;
            layout=new OrbitLayout(plan);
            zoneScale.ScaleX=zoneScale.ScaleY=(layout.Zone-7)/75;
            var arc=new StreamGeometry();
            using(var g=arc.Open())
            {
                g.BeginFigure(layout.PointAt(-layout.Arc*.32,203),false,false);
                g.ArcTo(layout.PointAt(layout.Arc*.32,203),new Size(203,203),0,false,SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();track.Data=arc;
            items=source.Order(plan);
            Page=0;
            PageView(animate,0);
            InvalidateVisual();
        }

        internal void Stop()
        {
            if(pending!=null){pending.Cancel();pending=null;}
            Loading=0;
        }

        internal void Release()
        {
            CancelEdit();marked=-1;
            Stop();
            petals.Children.Clear();tiles.Clear();
            items=null;catalog=null;
        }

        internal void RotateForward()
        {
            CancelEdit();
            Indicate(-1);
            plan.Rotate();
            layout=new OrbitLayout(plan);
            foreach(var tile in tiles)tile.RotateForward();
            InvalidateVisual();
        }

        internal void Turn(int step)
        {
            if(Training||locked||Pages<=1||step==0||held>=0)return;
            marked=-1;
            Page=(Page+Pages+step)%Pages;
            PageView(true,step);
        }

        private void PageView(bool animate,int turn)
        {
            Stop();
            var page=pending=new CancellationTokenSource();
            var loads=new List<Task>();
            tiles.Clear();petals.Children.Clear();
            OrbitArt.Fade(track,0,0,0);
            Selected=-1;
            for(int slot=0;slot<layout.Count;slot++)
            {
                int i=Page*layout.Count+slot;
                var item=i<items.Count?items[i]:null;
                var tile=new OrbitPetal(layout,slot,item,Page==0&&plan.Pins[slot]!=null,editing);
                tile.Borrow=Page==0&&plan.Temporary(slot,item);
                if(tile.Borrow)AutomationProperties.SetName(tile,item.Name+" · 临时用一笔");
                if(compact)tile.ResizeCaption(true);
                petals.Children.Add(tile);
                tiles.Add(tile);
                if(animate)tile.Bloom(slot*5,false,turn);
                if(item!=null)loads.Add(Load(tile,slot,page.Token));
            }
            Complete(page,loads);
            Previous.Visibility=Next.Visibility=Pages>1?Visibility.Visible:Visibility.Hidden;
            pageText.Text=Pages>1?(Page+1)+" / "+Pages:"";
            OrbitArt.Fade(hub,animate&&turn==0?.15:1,1,112);
            OrbitArt.Ease(coreScale,ScaleTransform.ScaleXProperty,animate&&turn==0?.8:1,1,152);
            OrbitArt.Ease(coreScale,ScaleTransform.ScaleYProperty,animate&&turn==0?.8:1,1,152);
            OrbitArt.Fade(this,animate&&turn==0?0:1,1,86);
            ShowItem();
        }

        private async void Complete(CancellationTokenSource page,List<Task> jobs)
        {
            try{await Task.WhenAll(jobs);}
            finally
            {
                if(pending==page)pending=null;
                page.Dispose();
            }
        }

        private async Task Load(OrbitPetal tile,int slot,CancellationToken token)
        {
            Loading++;
            try
            {
                var result=await cache.Get(catalog,tile.Brush,token);
                if(token.IsCancellationRequested)return;
                tile.ChangeSample(result);
                if(moving&&slot==held)CarrySample(result);
                if(Selected==slot)ShowItem();
            }
            catch(OperationCanceledException){}
            finally{if(!token.IsCancellationRequested)Loading--;}
        }

        internal int Hit(Point here,Point origin)
        {
            int slot=layout.Hit(here,origin,Selected);
            return editing||Item(slot)!=null?slot:-1;
        }

        internal void Indicate(int slot)
        {
            if(locked||slot==Selected||slot>=tiles.Count||items==null)return;
            if(Selected>=0)tiles[Selected].SetSelected(false);
            if(slot>=0)
            {
                double to=layout.Angle(slot);
                double from=Selected<0?to:to+Math.IEEERemainder(drift.Angle-to,360);
                OrbitArt.Ease(drift,RotateTransform.AngleProperty,from,to,95);
                tiles[slot].SetSelected(true);
            }
            OrbitArt.Fade(track,track.Opacity,slot<0?0:.94,96);
            Selected=slot;
            ShowItem();
        }

        internal void DemoSurface(bool playing,double opacity=1)
        {
            // Keep only the face of the hub behind the trace. In particular
            // the brush name and the navigation buttons must not sit under it.
            for(int i=1;i<hub.Children.Count;i++)
            {
                var item=hub.Children[i];
                item.Opacity=opacity;
                item.IsHitTestVisible=!playing&&(item==Previous||item==Next);
            }
        }

        internal void PracticeMeter(int hit,string label,double amount)
        {
            bool change=prompt!=label;
            Training=label!=null;
            prompt=label;
            if(hit!=Selected)Indicate(hit);
            else if(change&&items!=null)ShowItem();
            if(!Training||amount<=0||!SaitriWindow.MotionEnabled){progress.Data=null;return;}
            double radius=layout.Zone-4,angle=Math.Min(359,amount*360);
            var arc=new StreamGeometry();
            using(var g=arc.Open())
            {
                g.BeginFigure(layout.PointAt(0,radius),false,false);
                g.ArcTo(layout.PointAt(angle,radius),new Size(radius,radius),0,angle>180,SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();progress.Data=arc;
        }

        internal void Confirm(string message)
        {
            if(locked&&message==prompt)return;
            locked=true;prompt=message;ShowItem();
        }

        private void ShowItem()
        {
            var target=Item(Selected);
            string name=target==null?plan.Name:target.Name;
            bool wide=name.Length>7;
            var emblem=(MotionIcon)hub.Children[1];
            emblem.Visibility=wide?Visibility.Hidden:Visibility.Visible;
            emblem.SetActive(target!=null||practicing);
            title.FontSize=wide?12.5:compact?18:16;
            title.Width=wide?110:128;
            SetLeft(title,wide?22:13);
            title.TextWrapping=wide?TextWrapping.Wrap:TextWrapping.NoWrap;
            title.MaxHeight=wide?34:28;
            title.Text=wide?OrbitArt.DisplayName(name,106,12.5,true):name;
            detail.Text=target!=null?(String.IsNullOrWhiteSpace(target.Group)?"画笔":target.Group):
                Training?"仅试选 · 不换笔":editing&&!practicing?"按住圆心试选":"移向画笔后松开";
            caption.Text=prompt??(target!=null?(tiles[Selected].Sample==null?"读取笔迹…":tiles[Selected].Sample.Source):
                editing&&!practicing?(Pages>1?"滚轮翻页":"点花瓣固定"):"原地松开取消");
            if(prompt==null&&target!=null&&Page==0&&plan.Temporary(Selected,target))
            {
                detail.Text="临时用一笔";
                caption.Text="抬笔回到原工具";
            }
            if(moving)
            {
                detail.Text="正在移动 "+(held+1)+" 号位";
                caption.Text=Selected<0||Selected==held?"松开取消":target==null?"松开固定":"松开交换位置";
            }
            int offset=Pages==1?9:0;
            SetTop(hub.Children[1],13+offset);SetTop(title,(wide?30:40)+offset);
            SetTop(detail,65+offset);SetTop(caption,85+offset);
            AutomationProperties.SetName(this,name+" · "+detail.Text+" · "+caption.Text);
        }

        internal void Fold()
        {
            CancelEdit();Stop();locked=true;
            foreach(var tile in tiles)tile.Bloom(0,true,0);
            OrbitArt.Ease(coreScale,ScaleTransform.ScaleXProperty,coreScale.ScaleX,.77,95);
            OrbitArt.Ease(coreScale,ScaleTransform.ScaleYProperty,coreScale.ScaleY,.77,95);
            OrbitArt.Fade(this,Opacity,0,90);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var center=new Point(O,O);
            var shadow=new RadialGradientBrush();
            shadow.GradientStops.Add(new GradientStop(Color.FromArgb(76,5,18,35),.91));
            shadow.GradientStops.Add(new GradientStop(Color.FromArgb(0,5,18,35),1));
            shadow.Freeze();
            dc.DrawEllipse(shadow,null,new Point(O,O+3),217,217);
            dc.DrawEllipse(OrbitArt.Solid("#EAF3F4","#111D30"),OrbitArt.Line(SaitriWindow.OutlineBrush,1),center,208,208);
            dc.DrawEllipse(null,OrbitArt.Line(SaitriWindow.Halo,1),center,layout.Zone-4,layout.Zone-4);
            var marker=OrbitArt.Solid("#498685","#94BEC3");
            for(int index=0;index<layout.Count;index++)
            {
                double a=layout.Angle(index)+layout.Arc*.5;
                dc.DrawEllipse(marker,null,layout.PointAt(a,201),1.7,1.7);
            }
        }
    }
}
