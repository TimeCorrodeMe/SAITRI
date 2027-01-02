using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            private OrbitMeter tuning;
            private StackPanel report;
            private int Delay {get{return Plan.Tuning==null?holdMs:Plan.Tuning.Hold;}}

            private void CloseTuning()
            {
                if(tuning==null)return;
                tuning.Changed=null;tuning.Abort(null);
                plate.Children.Remove(tuning);tuning=null;report=null;
                foreach(UIElement element in plate.Children)element.IsEnabled=true;
            }

            private void BeginTuning()
            {
                if(catalog==null||read!=null)return;
                BackTo(ShowHome,"手势校准");
                replay.Stop();wheel.CancelEdit();
                save.IsEnabled=false;
                tuning=new OrbitMeter(Plan,catalog.Home(Plan));
                foreach(UIElement element in plate.Children)element.IsEnabled=false;
                Grid.SetRowSpan(tuning,3);plate.Children.Add(tuning);
                report=new StackPanel();
                options.Children.Add(report);
                tuning.Changed=TuningReport;
                TuningReport(null,false);tuning.Focus();
                if(MotionEnabled)CatalogEntrance(tuning,5,152);
            }

            private void Metric(string label,string icon,string value)
            {
                var line=new DockPanel{Margin=new Thickness(0,6,0,6)};
                var number=Text(value,13,Accent,true);
                DockPanel.SetDock(number,Dock.Right);line.Children.Add(number);
                var mark=(FrameworkElement)GuideIcons.Get(icon,Accent,17);
                mark.Margin=new Thickness(0,0,8,0);
                DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
                line.Children.Add(Text(label,13,Ink));
                report.Children.Add(line);
            }

            private FrameworkElement Nudge(string name,int field,OrbitTuning values)
            {
                int number=field==0?values.Hold:field==1?values.Travel:values.Slop;
                var box=Text(number+(field==0?" ms":" px"),13,Accent,true);
                box.Width=66;box.TextAlignment=TextAlignment.Center;
                Func<int,Button> button=sign=>{
                    var result=values.Adjusted(field,sign);
                    var b=MakeButton((sign<0?"减小":"增大")+name,Text(sign<0?"−":"＋",16,Accent,true),
                        Subtle,Hover,Frame,26,26);
                    b.IsEnabled=result!=null;
                    b.Click+=delegate{Tune(()=>Plan.Tuning=result);};
                    return b;
                };
                return Row(button(-1),box,button(1));
            }

            private void History(OrbitCalibration c)
            {
                var grid=new Grid{Margin=new Thickness(0,7,0,8)};
                for(int i=0;i<3;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
                bool moved=c.Count>=3;
                for(int j=0;j<3;j++)
                {
                    int i=moved?j+3:j;bool sampled=i<c.Count;
                    string metric=sampled?(moved?c.SamplePx(i)+" px":c.SampleMs(i)+" ms"):"—";
                    var caption=Text(metric,12.5,sampled?Accent:Muted,sampled);
                    caption.TextAlignment=TextAlignment.Center;
                    var record=new Border{Child=caption,Margin=new Thickness(2,0,2,0),
                        Background=sampled?AccentSoft:Subtle,CornerRadius=new CornerRadius(7),Height=32};
                    if(sampled)record.ToolTip="第 "+(j+1)+" 次"+(moved?"短划":"轻按")+"    "+c.SampleMs(i)+" ms  ·  "+c.SamplePx(i)+" px";
                    Grid.SetColumn(record,j);grid.Children.Add(record);
                }
                report.Children.Add(grid);
            }

            private void TuningReport(string message,bool error)
            {
                var cal=tuning.Calibration;
                report.Children.Clear();
                var progress=new Grid{Margin=new Thickness(0,3,0,6)};
                for(int i=0;i<6;i++)
                {
                    progress.ColumnDefinitions.Add(new ColumnDefinition());
                    var stripe=new Border{CornerRadius=new CornerRadius(2),Height=4,Margin=new Thickness(2,0,2,0),
                        Background=i>=cal.Count?Frame:i<3?Accent:OrbitArt.Solid("#B7652F","#F0BE86")};
                    Grid.SetColumn(stripe,i);progress.Children.Add(stripe);
                }
                report.Children.Add(progress);
                string heading=cal.Done?"试一试建议的手感":cal.Tapping?"轻按    "+cal.Count+" / 3":"短划    "+(cal.Count-3)+" / 3";
                var title=Text(heading,16,Ink,true);
                title.Margin=new Thickness(0,9,0,3);report.Children.Add(title);
                int available=mapped!=0?mapped:trigger;
                var prompt=Text(cal.Done?"在圆心试轻按、长按和短划。虚线是建议的快划距离。":
                    cal.Tapping?"连续做三次自然的轻按，测量按住时间和手部晃动。":
                    "按住后向任意方向短划三次。每次从圆心出发，在终点松开。",13,Muted);
                prompt.TextWrapping=TextWrapping.Wrap;prompt.Margin=new Thickness(0,5,0,7);report.Children.Add(prompt);
                if(!cal.Done)
                {
                    var tip=Text(cal.Count>0?"当前使用 "+tuning.SourceName+"。保持同一种输入方式，按平时的速度操作。":
                        available==0?"可用笔尖或鼠标左键。":
                        "建议把笔尖悬在圆心，用 "+ShortcutUsage.DisplayKeys(available)+" 操作。也可以直接用笔尖或鼠标。",12.5,Accent);
                    tip.TextWrapping=TextWrapping.Wrap;
                    report.Children.Add(new Border{Background=AccentSoft,CornerRadius=new CornerRadius(9),
                        Padding=new Thickness(11,9,11,9),Margin=new Thickness(0,7,0,9),Child=tip});
                    History(cal);
                    Metric("最近一次","pen-hold",cal.Count==0?"等待输入":cal.LastMs+" ms");
                    Metric("移动距离","pen-reach",cal.Count==0?"—":cal.LastDistance+" px");
                }
                else
                {
                    History(cal);
                    Metric("长按展开","pen-hold",cal.Result.Hold+" ms");
                    Metric("快划距离","pen-reach",cal.Result.Travel+" px");
                    Metric("轻按容错","pen-steady",cal.Result.Slop+" px");
                    var basis=Text("轻按中位数 "+cal.TapMs+" ms   ·   短划中位数 "+cal.Reach+" px",11.5,Muted);
                    basis.TextWrapping=TextWrapping.Wrap;basis.Margin=new Thickness(0,6,0,12);report.Children.Add(basis);
                    var apply=ActionButton(Plan.Flick?"采用建议":"采用并开启快划","pen-tune",double.NaN,UseTuning,true);
                    report.Children.Add(apply);
                    if(mapped==0)
                    {
                        var note=Text(trigger==0?"快划需要先设置呼出键或笔侧键。":"轻按返回需要另行启用笔侧键。",12,Muted);
                        note.Margin=new Thickness(0,6,0,1);
                        note.TextWrapping=TextWrapping.Wrap;report.Children.Add(note);
                    }
                }
                var buttons=new Grid{Margin=new Thickness(0,9,0,1)};
                buttons.ColumnDefinitions.Add(new ColumnDefinition());buttons.ColumnDefinitions.Add(new ColumnDefinition());
                var undo=ActionButton("重做上次","undo",double.NaN,()=>tuning.Undo());
                undo.IsEnabled=cal.Count>0;
                buttons.Children.Add(undo);
                var restart=ActionButton("重新校准","replay",double.NaN,BeginTuning);
                Grid.SetColumn(restart,1);buttons.Children.Add(restart);report.Children.Add(buttons);
                if(Plan.Tuning!=null)
                    report.Children.Add(ActionButton("恢复原始手感","orbit-zone",double.NaN,ClearTuning));
                Tell(message??(cal.Done?"试用不会更换画笔。采用后仍需「保存并应用」。":"仅在本页采样，不会更换画笔。按 Esc 取消。"),error);
                if(cal.Count==3||cal.Done)scroll.ScrollToHome();
                if(error)tuning.InvalidateVisual();
            }

            private void UseTuning()
            {
                if(tuning==null||!tuning.Calibration.Done||tuning.Busy)return;
                Plan.Tuning=tuning.Calibration.Result.Copy();Plan.Flick=true;
                tablet=true;
                ShowHome();Edit(true);
                Tell(catalog.Demo?"已在示例中启用校准，可按住圆心试选。":"已采用建议并启用快划，保存后对当前工作方案生效。");
            }

            private void ClearTuning()
            {
                Plan.Tuning=null;ShowHome();Edit();
                Tell("已恢复原始手感。快划开关保持不变，保存后生效。");
            }

            private bool HandleTuningKey(Key key,ModifierKeys mods)
            {
                if(key==Key.Escape)
                {
                    if(tuning.Busy)tuning.Abort("已取消这一次。");
                    else {ShowHome();Tell("已退出校准，未更改手感。");}
                    return true;
                }
                if(Modifier(key)!=0)return false;
                if(tuning.Busy){tuning.Abort("已取消这一次。");return true;}
                if((mods&ModifierKeys.Windows)!=0)return false;
                int vk=KeyInterop.VirtualKeyFromKey(key);
                int chord=vk|((mods&ModifierKeys.Control)!=0?0x10000:0)|
                    ((mods&ModifierKeys.Alt)!=0?0x20000:0)|((mods&ModifierKeys.Shift)!=0?0x40000:0);
                if(chord==0||chord!=mapped&&chord!=trigger)return false;
                tuning.Begin(Mouse.GetPosition(tuning),chord,Environment.TickCount);
                return true;
            }
        }
    }
}
