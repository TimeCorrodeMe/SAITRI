using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private readonly Dictionary<Button,Action<bool>> railStyles=new Dictionary<Button,Action<bool>>();
        private readonly Dictionary<string,Button> motionOptions=new Dictionary<string,Button>();
        private static readonly Brush accentEdge=ThemeBrush("#70ABA9","#7AABA9");
        private static readonly Brush railHover=ThemeBrush("#E1EDEC","#223449");
        private readonly Stopwatch wheelTime=new Stopwatch();
        private readonly Dictionary<ScrollViewer,Action> busyGalleries=new Dictionary<ScrollViewer,Action>();
        private ScrollViewer scrolling;
        internal bool IsScrolling { get { return scrolling!=null||busyGalleries.Count!=0; } }
        private double scrollTarget, lastWheelFrame, wheelEnd;
        private TimeSpan presentedAt;

        private bool GalleryBusy(ScrollViewer scroll) { return scroll!=null&&busyGalleries.ContainsKey(scroll); }

        // Observe actual travel so thumb drags, precision wheels and reduced-motion
        // scrolling share the same budget. A single jump still loads immediately.
        private void WatchGalleryScroll(ScrollViewer scroll,Action settled)
        {
            var sample=new Stopwatch();
            double travel=0;
            var idle=new DispatcherTimer(DispatcherPriority.Background,Dispatcher) {
                Interval=TimeSpan.FromMilliseconds(76)
            };
            Action finish=delegate {
                if(scrolling==scroll||!busyGalleries.Remove(scroll))return;
                idle.Stop();
                sample.Reset();
                if(scroll.IsVisible&&settled!=null)settled();
            };
            idle.Tick+=delegate { finish(); };
            scroll.IsVisibleChanged+=delegate {
                if(scroll.IsVisible)return;
                idle.Stop();
                sample.Reset();
                busyGalleries.Remove(scroll);
            };
            scroll.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs e) {
                if(e.OriginalSource!=scroll||!scroll.IsVisible||e.VerticalChange==0||
                    e.ExtentHeightChange!=0||e.ViewportHeightChange!=0)return;
                if(!idle.IsEnabled)
                {
                    if(!sample.IsRunning||sample.ElapsedMilliseconds>110)
                    {
                        sample.Restart();
                        travel=Math.Abs(e.VerticalChange);
                        return;
                    }
                    travel+=Math.Abs(e.VerticalChange);
                    if(travel<84)return;
                    busyGalleries.Add(scroll,finish);
                    InkClock.FinishIn(scroll);
                }
                idle.Stop();
                idle.Start();
            };
        }

        private void StopScroll()
        {
            if(scrolling!=null)CompositionTarget.Rendering-=ScrollFrame;
            scrolling=null;
            wheelTime.Reset();
        }

        // WPF may raise Rendering repeatedly for one presentation timestamp.
        private void ScrollFrame(object sender,EventArgs args)
        {
            if(scrolling==null||!scrolling.IsVisible||!MotionEnabled){StopScroll();return;}
            var frame=((RenderingEventArgs)args).RenderingTime;
            if(frame==presentedAt)return;
            presentedAt=frame;
            AdvanceWheel(wheelTime.Elapsed.TotalMilliseconds);
        }

        private void AdvanceWheel(double now)
        {
            if(now-lastWheelFrame<4&&now<wheelEnd)return;
            var view=scrolling;
            double remaining=now>=wheelEnd?0:(wheelEnd-now)/(wheelEnd-lastWheelFrame);
            double tail=(scrollTarget-view.VerticalOffset)*remaining*remaining*remaining;
            // Keep even a fractional first tick pending until WPF applies its
            // offset, so high-resolution inputs within this dispatch accumulate.
            if(lastWheelFrame>=0&&Math.Abs(tail)<.35)
            {
                view.ScrollToVerticalOffset(scrollTarget);
                StopScroll();
                // The animation knows its own endpoint. Drain the last layout
                // before refilling, without adding the thumb-drag idle timeout.
                Action finish;
                if(busyGalleries.TryGetValue(view,out finish))
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,finish);
            }
            else
            {
                lastWheelFrame=now;
                view.ScrollToVerticalOffset(scrollTarget-tail);
            }
        }

        private void ScrollStudio(object sender, MouseWheelEventArgs args)
        {
            EndCardTrial();
            if(!MotionEnabled||Keyboard.Modifiers!=ModifierKeys.None||args.Delta==0)return;
            for(var p=args.OriginalSource as Visual;p!=null;p=VisualTreeHelper.GetParent(p) as Visual)
            {
                if(p is System.Windows.Controls.Primitives.TextBoxBase||p is ComboBox)return;
                var view=p as ScrollViewer;
                if(view==null||view.ScrollableHeight<=0)continue;
                if(view.CanContentScroll)return;
                int lines=SystemParameters.WheelScrollLines;
                if(lines==0)return;
                double start=view.VerticalOffset;
                double step=lines<0?view.ViewportHeight:lines*16;
                double delta=-args.Delta*step/120;
                // Accumulate fast wheel ticks, but reverse immediately when the user changes direction.
                bool continuing=scrolling==view&&(scrollTarget-start)*delta>0;
                double from=continuing?scrollTarget:start;
                scrollTarget=Math.Max(0,Math.Min(view.ScrollableHeight,from+delta));
                args.Handled=true;
                if(scrollTarget==start)
                {
                    // A reversal at the boundary can precede WPF's first layout.
                    if(scrolling==view)view.ScrollToVerticalOffset(start);
                    StopScroll();
                    return;
                }
                if(!continuing)
                {
                    StopScroll();
                    scrolling=view;
                    lastWheelFrame=-16;
                    presentedAt=TimeSpan.MinValue;
                    wheelTime.Start();
                    CompositionTarget.Rendering+=ScrollFrame;
                }
                // Extend the deadline without restarting time since the last frame.
                double now=wheelTime.Elapsed.TotalMilliseconds;
                wheelEnd=now+(Math.Abs(args.Delta)<120?80:125);
                // Start promptly and keep input responsive if WPF throttles rendering.
                if(now-lastWheelFrame>=16)AdvanceWheel(now);
                return;
            }
        }

        private static void Ease(Animatable target,DependencyProperty property,double from,double to,int duration)
        {
            target.BeginAnimation(property,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(duration)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }

        private static void Appear(UIElement target,int duration,double opacity)
        {
            if(!MotionEnabled)return;
            target.BeginAnimation(OpacityProperty,new DoubleAnimation(opacity,1,TimeSpan.FromMilliseconds(duration)){
                EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }

        private static void Rise(UIElement target,double distance,double initialOpacity)
        {
            if(!MotionEnabled)return;
            var transform=new TranslateTransform();
            target.RenderTransform=transform;
            Ease(transform,TranslateTransform.YProperty,distance,0,210);
            Appear(target,185,initialOpacity);
        }

        private static void ReplaySpin(Button button,UIElement symbol)
        {
            symbol.RenderTransformOrigin=new Point(.5,.5);
            var spin=new RotateTransform();
            symbol.RenderTransform=spin;
            button.Click+=delegate{
                if(MotionEnabled)Ease(spin,RotateTransform.AngleProperty,spin.Angle-360,0,490);
            };
        }

        private static Border CountTag(TextBlock text)
        {
            text.Foreground=Accent;
            text.FontSize=12;
            text.FontWeight=FontWeights.Medium;
            text.VerticalAlignment=VerticalAlignment.Center;
            text.Margin=new Thickness(0);
            return new Border{Child=text,Background=AccentSoft,CornerRadius=new CornerRadius(4),
                VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(9,3,9,3),Margin=new Thickness(11,3,0,0)};
        }

        private static Border IdentityTile()
        {
            return new Border { Child = GuideIcons.Get("mark", Accent, 34), Margin = new Thickness(0,0,10,0) };
        }

        private static FrameworkElement SideIllustration()
        {
            return new Border { Child = BloomArt(), Margin = new Thickness(0,0,0,9),
                IsHitTestVisible = false };
        }

        private void AddMotionPicker(StackPanel settings)
        {
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(var id in new[]{"full","system","reduced"})
            {
                string title=id=="full"?"流畅":id=="system"?"跟随系统":"精简";
                var option=MakeButton("界面动效 "+title,Label(title,12.5,Muted,FontWeights.Normal),
                    Transparent,Hover,Transparent,id=="system"?80:59,28);
                motionOptions.Add(id,option);
                row.Children.Add(option);
                option.Click+=delegate {
                    preferences.Motion=id;
                    preferences.Save();
                    saveWarning.Text="本次选择已应用，窗口设置暂时无法写入。";
                    saveWarning.Visibility=preferences.SaveError?Visibility.Visible:Visibility.Collapsed;
                    UpdateAppearance();
                };
            }
            var chooser=new Border{Background=Subtle,Child=row,Padding=new Thickness(3),CornerRadius=new CornerRadius(6),
                ToolTip="精简模式会关闭界面过渡，仍可手动重播笔迹。"};
            SettingsLine(settings,"界面动效",chooser);
        }

        private static void UpdatePicker(Dictionary<string,Button> options,string value)
        {
            foreach(var entry in options)
            {
                bool chosen=value==entry.Key;
                Tint(entry.Value,Control.BackgroundProperty,chosen?SideSelected:Transparent);
                entry.Value.BorderBrush=Transparent;
                var text=(TextBlock)entry.Value.Content;
                Tint(text,TextBlock.ForegroundProperty,chosen?Accent:Muted);
                text.FontWeight=chosen?FontWeights.SemiBold:FontWeights.Normal;
                AutomationProperties.SetItemStatus(entry.Value,chosen?"已选择":"");
            }
        }
    }
}
