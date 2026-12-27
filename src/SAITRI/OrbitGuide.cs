using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            // Only measure the gesture being rehearsed inside this page.
            // A driver may limit a key to the painter's own application.
            private sealed class PenGuide : Border
            {
                private readonly TextBlock title=Text("",14,Ink,true);
                private readonly TextBlock detail=Text("",12.5,Muted);
                private readonly ScaleTransform amount=new ScaleTransform(0,1);
                private int previous=-1;

                internal PenGuide(string key,int threshold)
                {
                    CornerRadius=new CornerRadius(11);
                    BorderThickness=new Thickness(1);BorderBrush=Frame;
                    Background=Subtle;Padding=new Thickness(13,12,13,12);
                    Margin=new Thickness(0,15,0,0);
                    var stack=new StackPanel();
                    var value=Text("长按 "+threshold+" ms",12,Muted);
                    DockPanel.SetDock(value,Dock.Right);
                    var top=new DockPanel();top.Children.Add(value);top.Children.Add(title);
                    title.Text=key==null?"从圆心试按":"等待 "+key;
                    title.Margin=new Thickness(0,0,4,0);
                    stack.Children.Add(top);
                    stack.Children.Add(new Border{CornerRadius=new CornerRadius(2),Height=4,Background=Frame,
                        Margin=new Thickness(0,10,0,9),Child=new Border{Background=Accent,
                            CornerRadius=new CornerRadius(2),RenderTransform=amount}});
                    detail.Text="按住时显示时长，松开查看识别结果。";
                    detail.TextWrapping=TextWrapping.Wrap;
                    stack.Children.Add(detail);Child=stack;
                }

                internal void Cancel()
                {
                    if(previous<0)return;
                    previous=-1;amount.ScaleX=0;
                    title.Text="已取消试按";title.ToolTip=null;
                    detail.Text="再次按住侧键或圆心即可重试。";
                }

                internal void Report(string key,int elapsed,int hold,string result)
                {
                    int step=elapsed/32;
                    if(result==null&&previous==step)return;
                    previous=result==null?step:-1;
                    bool brief=result!=null&&elapsed<32&&key!="模拟侧键";
                    title.Text=key+"  ·  "+(elapsed<16?"不到 16 ms":elapsed+" ms");
                    title.ToolTip=title.Text;
                    amount.ScaleX=MotionEnabled?Math.Min(1,(double)elapsed/hold):elapsed>=hold?1:0;
                    detail.Text=brief?"只收到瞬时按键。若长按无效，请检查驱动是否在松开时才释放按键。":
                        result??(elapsed>=hold?"已达到长按时长":"正在按住…");
                    detail.Foreground=brief?Ink:Muted;
                }
            }

            private PenGuide guide;

            private void GuideStep(string icon,string name,string copy)
            {
                var line=Row(GuideIcons.Get(icon,Accent,18),Text(name,13.5,Ink,true));
                ((TextBlock)line.Children[1]).Margin=new Thickness(8,0,0,0);
                line.Margin=new Thickness(0,15,0,0);
                options.Children.Add(line);Block(copy);
            }

            private void ShowPenGuide()
            {
                EndTrial();StopRecording();
                scroll.ScrollToHome();options.Children.Clear();
                var head=new DockPanel{Margin=new Thickness(0,9,0,2)};
                var close=ActionButton("返回设置","back",86,ClosePenGuide);
                DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
                head.Children.Add(Text("设置指引",14,Ink,true));options.Children.Add(head);
                string key=mapped==0?null:ShortcutUsage.DisplayKeys(mapped);
                GuideStep("keyboard","在 SATRI 选键",key==null?
                    "点「沿用呼出键」或「单独录入」。想保留键盘原来的操作，建议单独录入。":
                    sideKey<0?"当前沿用 "+key+"。轻按键盘上的同一组键也会返回上一支。":
                    "已单独录入 "+key+"。"+(trigger==0?"呼出键已停用。":"原呼出键仍可用。"));
                GuideStep("pen-side","在驱动里映射侧键",
                    "选择键盘快捷键，按下侧键时按住"+(key==null?"同一组键":" "+key)+"，松开时释放。请避开连发和单次点按。");
                GuideStep("pen-hold","悬笔试按",
                    key==null?"先按住圆心练习。录入侧键后，悬笔试按可检查驱动是否支持长按。":
                    "把笔尖悬在板面上，按住侧键再松开。若驱动只对绘画软件生效，可用键盘试按。");
                options.Children.Add(guide=new PenGuide(key,holdMs));
                Tell("试按只在本页生效。设置完成后，点「保存并应用」。");
                if(MotionEnabled)CatalogEntrance(options,6,150);
            }

            private void ClosePenGuide()
            {
                EndTrial();ShowHome();Tell(TrialHint());
                if(MotionEnabled)CatalogEntrance(options,5,140);
            }
        }
    }
}
