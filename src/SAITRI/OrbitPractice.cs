using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // Training is local to the active editor. No native window, host
        // selection or extra global shortcut is used to listen for the pen.
        private sealed partial class OrbitEditor
        {
            private readonly DispatcherTimer trainingTimer=new DispatcherTimer(DispatcherPriority.Input)
                {Interval=TimeSpan.FromMilliseconds(16)};
            private OrbitPress trial;
            private Point trialOrigin;
            private int trialKey;
            private string trialSource;
            private static readonly Point center=new Point(OrbitLayout.Origin,OrbitLayout.Origin);
            private bool TestPage {get{return inside&&tablet&&back==null&&read==null&&catalog!=null&&recorder==null;}}

            private string TrialHint()
            {
                return mapped==0?"从圆心按下可以模拟侧键。练习不会切换画布工具。":
                    "按下 "+ShortcutUsage.DisplayKeys(mapped)+" 或按住圆心试选。练习不会切换画布工具。";
            }

            private void WireTrial()
            {
                trainingTimer.Tick+=delegate{
                    if(!TestPage){EndTrial();return;}
                    if(demoKind>=0)
                    {
                        double length=demoKind==0?780:demoKind==1?1420:1030;
                        DemoFrame(Math.Min(1,unchecked(Environment.TickCount-demoStarted)/length));
                        return;
                    }
                    if(trial==null){EndTrial();return;}
                    SampleTrial(Mouse.GetPosition(wheel),false,Environment.TickCount);
                };
                wheel.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                    if(!TestPage)return;
                    if(trial!=null){e.Handled=true;EndTrial();return;}
                    StopDemo();
                    if(wheel.Navigating)return;
                    var p=e.GetPosition(wheel);
                    e.Handled=true;
                    if(!BeginTrial(p,0,Environment.TickCount))
                    {
                        Tell("请从圆心按下试选。切到「布局与键位」可调整画笔位置。");return;
                    }
                    if(!wheel.CaptureMouse())EndTrial();
                };
                wheel.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                    if(trial!=null)SampleTrial(e.GetPosition(wheel),false,Environment.TickCount);
                };
                wheel.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                    if(trial==null||trialKey!=0)return;
                    e.Handled=true;
                    SampleTrial(e.GetPosition(wheel),true,Environment.TickCount);
                };
                wheel.LostMouseCapture+=delegate{if(trial!=null&&trialKey==0)EndTrial();};
                wheel.PreviewMouseRightButtonDown+=delegate(object s,MouseButtonEventArgs e){
                    if(trial==null)return;
                    EndTrial();e.Handled=true;Tell("已取消试选。");
                };
                Unloaded+=delegate{EndTrial();};
            }

            private bool BeginTrial(Point anchor,int chord,int now)
            {
                if(!TestPage||!wheel.HasBrushes||trial!=null)return false;
                StopDemo();
                var attempt=new OrbitPress(Plan,chord==0||chord==mapped,holdMs,now);
                if(chord==0&&(anchor-center).Length>attempt.Layout.Zone-7)return false;
                if(replay.IsEnabled){replay.Stop();wheel.Bind(catalog,Plan,true,false);}
                if(wheel.Page!=0)wheel.Turn(-wheel.Page);
                trial=attempt;trialOrigin=anchor;trialKey=chord;
                trialSource=chord==0?"模拟侧键":ShortcutUsage.DisplayKeys(chord);
                SampleTrial(anchor,false,now);
                trainingTimer.Start();
                return true;
            }

            private void SampleTrial(Point point,bool released,int now)
            {
                if(trial==null)return;
                Vector movement=point-trialOrigin;
                Vector gesture=movement;
                if(Plan.Tuning!=null&&PresentationSource.FromVisual(wheel)!=null)
                {
                    var screen=PresentationSource.FromVisual(wheel).CompositionTarget.TransformFromDevice;
                    gesture=(screen.Transform(wheel.PointToScreen(point))-screen.Transform(wheel.PointToScreen(trialOrigin)))*
                        (OrbitLayout.Side/trial.Layout.Diameter);
                }
                var mode=trial.Sample(gesture,released,now);
                bool waiting=mode==OrbitPress.Mode.Waiting;
                bool tap=mode==OrbitPress.Mode.Previous;
                bool flick=mode==OrbitPress.Mode.Flick;
                bool ring=mode==OrbitPress.Mode.Ring;
                int hit=-1;
                if(flick)hit=trial.Direction;
                if(ring)hit=trialKey==0?wheel.Hit(point,trialOrigin):wheel.Hit(center+movement,center);
                var item=wheel.Item(hit);
                int badge=tap?0:ring?1:flick?2:waiting&&trial.CanTap?0:-1;
                string source=trialSource;
                if(!released)
                {
                    string caption=waiting?(trial.CanTap?"松开回上一支":"继续按住展开"):
                        item==null?(hit<0?"松开取消":"空位 · 松开取消"):flick?"快速划选":"长按试选";
                    if(guide!=null)guide.Report(source,trial.Elapsed,trial.HoldMs,null);
                    Highlight(badge);
                    wheel.PracticeMeter(hit,caption,waiting?(double)trial.Elapsed/trial.HoldMs:0);
                    return;
                }
                string duration=trial.Elapsed<16?"不到 16 ms":trial.Elapsed+" ms";
                bool trialPulse=trialKey!=0&&trial.Elapsed<32;
                string result=tap?"轻按 · 返回上一支":item!=null?(flick?"快划":"长按")+" · "+item.Name+
                    (Plan.Temporary(hit,item)?" · 临时一笔":""):
                    hit>=0?"空位 · 已取消":"已取消";
                if(guide!=null)guide.Report(source,trial.Elapsed,trial.HoldMs,result);
                EndTrial();
                if(item!=null||tap)Highlight(badge);
                if(item!=null)wheel.Indicate(hit);
                practiceHint.Text=source+"   ·   "+duration;
                if(tap&&trialPulse)
                    practiceHint.Text="按键不足 32 ms，若长按无效请检查驱动设置";
                Tell("试选 "+result+"  ·  "+duration);
            }

            internal void EndTrial()
            {
                if(tuning!=null)tuning.Abort(null);
                StopDemo();trainingTimer.Stop();
                if(trial==null)return;
                if(guide!=null)guide.Cancel();
                trial=null;trialKey=0;trialSource=null;
                if(wheel.IsMouseCaptured)wheel.ReleaseMouseCapture();
                wheel.PracticeMeter(-1,null,0);
                Highlight(-1);
            }

            private static int Modifier(Key key)
            {
                if(key==Key.LeftCtrl||key==Key.RightCtrl)return 0x10000;
                if(key==Key.LeftAlt||key==Key.RightAlt)return 0x20000;
                if(key==Key.LeftShift||key==Key.RightShift)return 0x40000;
                return 0;
            }

            internal bool TrialRepeat(Key key)
            {
                int code=KeyInterop.VirtualKeyFromKey(key);
                if(tuning!=null)return tuning.Busy||code==(mapped&255)||code==(trigger&255);
                if(!tablet||back!=null)return false;
                return recorder!=null||trial!=null||code==(mapped&255)||code==(trigger&255);
            }

            private bool HandleTrialKey(Key key,ModifierKeys mods)
            {
                if(!TestPage)return false;
                if(demoKind>=0&&key==Key.Escape)
                {EndTrial();Highlight(-1);Tell("已停止演示。");return true;}
                int vk=KeyInterop.VirtualKeyFromKey(key);
                if(trial!=null)
                {
                    if(trialKey!=0&&((trialKey&255)==vk||(trialKey&Modifier(key))!=0))return true;
                    EndTrial();Tell("已取消试选。");return true;
                }
                if(key==Key.Escape||Modifier(key)!=0||(mods&ModifierKeys.Windows)!=0||
                    Keyboard.FocusedElement is TextBox)return false;
                int chord=vk|((mods&ModifierKeys.Control)!=0?0x10000:0)|
                    ((mods&ModifierKeys.Alt)!=0?0x20000:0)|((mods&ModifierKeys.Shift)!=0?0x40000:0);
                if(chord==0||chord!=mapped&&chord!=trigger)return false;
                return BeginTrial(Mouse.GetPosition(wheel),chord,Environment.TickCount);
            }

            internal bool TrialUp(Key key)
            {
                if(tuning!=null)
                {
                    int held=tuning.HeldKey;
                    if(held==0||(held&255)!=KeyInterop.VirtualKeyFromKey(key)&&(held&Modifier(key))==0)return false;
                    tuning.Sample(Mouse.GetPosition(tuning),Environment.TickCount,true);
                    return true;
                }
                if(trial==null||trialKey==0)return false;
                if((trialKey&255)!=KeyInterop.VirtualKeyFromKey(key)&&(trialKey&Modifier(key))==0)return false;
                SampleTrial(Mouse.GetPosition(wheel),true,Environment.TickCount);
                return true;
            }
        }
    }
}
