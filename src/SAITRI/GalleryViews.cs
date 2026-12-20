using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private static readonly string[] CardModes={"compact","standard","immersive"};
        private static readonly string[] CardModeTitles={"紧凑","标准","沉浸"};
        private Button psDensity;

        private static int MaxColumns(double width)
        {
            return Math.Max(1,Math.Min(6,(int)(width/184)));
        }

        private int CountColumns(double width)
        {
            if(preferences.CardColumns>0)return Math.Min(MaxColumns(width),preferences.CardColumns);
            if(preferences.CardView=="compact")return Math.Max(1,(int)(width/202));
            if(preferences.CardView=="immersive")return width>=664?2:1;
            return width>=1020?4:width>=722?3:width>=452?2:1;
        }

        private int ViewColumns(ScrollViewer scroll,double width=0)
        {
            if(width==0)width=scroll.ViewportWidth;
            // A wide two-column paper suits the built-in texture examples.
            if(scroll==brushScroll&&brushGroup==2&&preferences.CardView=="standard"&&
                preferences.CardColumns==0&&width>=452)return 2;
            return CountColumns(width);
        }

        private double CardHeight(double cell,bool photoshop)
        {
            // Real samples have different aspect ratios. Let the image scale uniformly,
            // including when a single column fills the work area.
            bool small=preferences.CardView=="compact";
            bool large=preferences.CardView=="immersive";
            double ratio=photoshop?(small?.41:large?.51:.47):(small?.46:large?.60:.56);
            double paper=Math.Round(Math.Min(430,Math.Max(90,(cell-20)*ratio)));
            return paper+BrushCardLayout.ExtraHeight;
        }

        private void FitGallery(WrapPanel cards,ScrollViewer scroll)
        {
            if(cards==null||cards.ActualWidth<=0)return;
            int columns=ViewColumns(scroll,cards.ActualWidth);
            double cell=Math.Floor(cards.ActualWidth/columns);
            double height=CardHeight(cell,cards==psCards);
            if(cards.ItemWidth==cell&&cards.ItemHeight==height)return;
            var old=cards.Tag as Tuple<int,int>;
            int index=0;
            if(old!=null)
            {
                int row=(int)(scroll.VerticalOffset/cards.ItemHeight);
                index=old.Item2/old.Item1==row?old.Item2:row*old.Item1;
            }
            cards.Tag=Tuple.Create(columns,index);
            cards.ItemWidth=cell;
            cards.ItemHeight=height;
            if(old!=null&&index>0)scroll.ScrollToVerticalOffset((index/columns)*height);
        }

        private void SetGalleryView(string mode,int columns)
        {
            if(preferences.CardView==mode&&preferences.CardColumns==columns)return;
            StopScroll();
            preferences.CardView=mode;
            preferences.CardColumns=columns;
            preferences.Save();
            FitPersonalCards();
            FitBrushCards();
            FitGallery(psCards,psScroll);
            RefreshViewButtons();
            if(psActive)QueuePsImages();
        }

        private void AllowCardZoom(ScrollViewer scroll)
        {
            if(scroll!=brushScroll)
            {
                scroll.ScrollChanged+=delegate{QueueDetail();};
                scroll.IsVisibleChanged+=delegate{if(scroll.IsVisible)QueueDetail();};
            }
            int remainder=0;
            scroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs args){
                if(Keyboard.Modifiers!=ModifierKeys.Control||args.Delta==0)return;
                args.Handled=true;
                // High-resolution wheels deliver several small deltas per detent.
                remainder+=args.Delta;
                int steps=remainder/120;
                if(steps==0)return;
                remainder%=120;
                int count=ViewColumns(scroll);
                int next=Math.Max(1,Math.Min(MaxColumns(scroll.ViewportWidth),count-steps));
                if(count!=next)SetGalleryView(preferences.CardView,next);
            };
        }

        private Button GalleryViewButton()
        {
            var button=MakeButton("画笔视图",GuideIcons.Get("small-cards",Muted,16),Transparent,Hover,Transparent,32,31);
            button.Margin=new Thickness(6,0,0,0);
            button.Click+=delegate{ShowGalleryView(button);};
            return button;
        }

        private void RefreshViewButtons()
        {
            string name=CardModeTitles[Array.IndexOf(CardModes,preferences.CardView)];
            foreach(var button in new[]{studyDensity,personalDensity,psDensity})
            {
                if(button==null)continue;
                button.Content=GuideIcons.Get(preferences.CardView=="immersive"?"large-cards":"small-cards",Muted,16);
                button.ToolTip="画笔视图 · "+name+"    Ctrl + 滚轮调整大小";
                AutomationProperties.SetItemStatus(button,name);
            }
        }

        // Draw a tiny version of each arrangement instead of relying on three similar icons.
        private static FrameworkElement ViewGlyph(int columns)
        {
            var canvas=new Canvas{Width=44,Height=23,IsHitTestVisible=false};
            int rows=columns==1?1:2;
            double w=(44.0+3)/columns-3,h=(23.0+3)/rows-3;
            for(int y=0;y<rows;y++)
            for(int x=0;x<columns;x++)
            {
                var rect=new Border{Width=w,Height=h,CornerRadius=new CornerRadius(2),
                    Background=Accent,Opacity=x==0&&y==0?.94:.42};
                Canvas.SetLeft(rect,x*(w+3));Canvas.SetTop(rect,y*(h+3));
                canvas.Children.Add(rect);
            }
            return canvas;
        }

        private void ShowGalleryView(Button anchor)
        {
            var scroll=anchor==psDensity?psScroll:anchor==studyDensity?brushScroll:customScroll;
            var panel=new StackPanel();
            var head=new DockPanel{Margin=new Thickness(2,0,2,12)};
            var auto=MakeButton("自动调整每行数量",LabText("自动",12,Accent),Transparent,Hover,Transparent,46,24);
            DockPanel.SetDock(auto,Dock.Right);head.Children.Add(auto);
            head.Children.Add(LabText("画笔视图",14,Ink));panel.Children.Add(head);
            var modes=new StackPanel{Orientation=Orientation.Horizontal};
            var count=LabText("",12.5,Accent);
            var slider=new Slider{Minimum=1,Maximum=MaxColumns(scroll.ViewportWidth),SmallChange=1,LargeChange=1,
                TickFrequency=1,IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,Height=23,Margin=new Thickness(3,3,3,0)};
            var track=new FrameworkElementFactory(typeof(LabTrack),"PART_Track");
            var area=new FrameworkElementFactory(typeof(Grid));
            area.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            area.AppendChild(track);
            slider.Template=new ControlTemplate(typeof(Slider)){VisualTree=area};
            AutomationProperties.SetName(slider,"每行画笔数量");
            bool syncing=false;
            Action refresh=delegate{
                syncing=true;
                int n=ViewColumns(scroll);
                count.Text=n+" 张";
                slider.Value=n;
                BrushChoice(auto,preferences.CardColumns==0);
                for(int i=0;i<modes.Children.Count;i++)
                {
                    var button=(Button)modes.Children[i];
                    bool active=preferences.CardView==CardModes[i];
                    BrushChoice(button,active);
                    AutomationProperties.SetItemStatus(button,active?"已选择":"");
                }
                syncing=false;
            };
            for(int i=0;i<CardModes.Length;i++)
            {
                string mode=CardModes[i];
                var stack=new StackPanel();
                stack.Children.Add(ViewGlyph(3-i));
                var title=LabText(CardModeTitles[i],12.5,Ink);
                title.Margin=new Thickness(0,7,0,0);title.HorizontalAlignment=HorizontalAlignment.Center;
                stack.Children.Add(title);
                var button=MakeButton(CardModeTitles[i]+"视图",stack,Transparent,Hover,Frame,78,72);
                if(i>0)button.Margin=new Thickness(7,0,0,0);
                button.Click+=delegate{SetGalleryView(mode,0);refresh();};
                modes.Children.Add(button);
            }
            panel.Children.Add(modes);
            var line=new DockPanel{Margin=new Thickness(3,16,3,0)};
            DockPanel.SetDock(count,Dock.Right);line.Children.Add(count);
            line.Children.Add(LabText("每行画笔",12.5,Muted));
            panel.Children.Add(line);panel.Children.Add(slider);
            auto.Click+=delegate{SetGalleryView(preferences.CardView,0);refresh();};
            slider.ValueChanged+=delegate{
                if(syncing)return;
                SetGalleryView(preferences.CardView,(int)slider.Value);refresh();
            };
            refresh();
            var frame=LabFrame(panel,14);
            frame.CornerRadius=new CornerRadius(10);
            var popup=new Popup{Child=frame,PlacementTarget=anchor,Placement=PlacementMode.Bottom,
                HorizontalOffset=anchor.ActualWidth-278,VerticalOffset=5,StaysOpen=false,AllowsTransparency=true};
            popup.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape){e.Handled=true;popup.IsOpen=false;anchor.Focus();}
            };
            AnimatePopup(popup);
            popup.IsOpen=true;
            if(IsActive)((Button)modes.Children[Array.IndexOf(CardModes,preferences.CardView)]).Focus();
        }
    }
}
