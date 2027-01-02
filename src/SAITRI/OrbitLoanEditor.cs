using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            private bool loanList;
            private OrbitLoanDemo loanDemo;

            private void StrokeActions()
            {
                var row=new Grid{Margin=new Thickness(0,10,0,3)};
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var once=ShortcutTile("临时用一笔","one-stroke",ShowLoans,Plan.Once.Take(Plan.Count).Any(b=>b));
                var tune=ShortcutTile("手势校准","pen-tune",BeginTuning,Plan.Tuning!=null);
                once.Margin=new Thickness(0,0,3,0);tune.Margin=new Thickness(3,0,0,0);
                row.Children.Add(once);Grid.SetColumn(tune,1);row.Children.Add(tune);
                options.Children.Add(row);
            }

            private Button ShortcutTile(string label,string icon,Action action,bool chosen)
            {
                var glyph=GuideIcons.Get(icon,Accent,18);
                var caption=Text(label,12.5,chosen?Accent:Ink,true);
                caption.Margin=new Thickness(6,0,0,0);
                var content=new Viewbox{StretchDirection=StretchDirection.DownOnly,Child=Row(glyph,caption)};
                var b=MakeButton(label,content,chosen?AccentSoft:Subtle,Hover,chosen?Halo:Frame,double.NaN,38);
                b.Click+=delegate{action();};
                AutomationProperties.SetItemStatus(b,chosen?"已设置":"未设置");
                return b;
            }

            private void EditLoan(int at)
            {
                if(wheel.Page!=0)wheel.Turn(-wheel.Page);
                ChooseBrush(at,true);
            }

            private void ShowLoans()
            {
                if(catalog==null||read!=null)return;
                BackTo(ShowHome,"临时用一笔");loanList=true;
                replay.Stop();
                wheel.HomeOnly=true;
                wheel.Mark(-1);
                FitGesturePreview();
                hint.Text="点击方向更换工具    ·    拖动换位    ·    借笔跟随画笔";
                loanDemo=new OrbitLoanDemo();
                options.Children.Add(loanDemo);
                Block("在首页选一支笔，抬笔后自动回到原工具。手动换笔、切出画布或按 Esc 会取消回切。");
                var home=catalog.Home(Plan);
                var title=Text("首页方向",12,Muted,true);
                var row=new DockPanel{Margin=new Thickness(0,8,0,5)};
                var number=Text(Enumerable.Range(0,Plan.Count).Count(i=>Plan.Temporary(i,home[i]))+" / "+Plan.Count+"  临时",12,Accent,true);
                DockPanel.SetDock(number,Dock.Right);row.Children.Add(number);row.Children.Add(title);
                options.Children.Add(row);
                var positions=new OrbitLayout(Plan);
                for(int i=0;i<Plan.Count;i++)
                {
                    int at=i;
                    var pen=home[i];
                    bool on=Plan.Temporary(i,pen);
                    var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
                    var toggle=MakeButton("切换 "+(i+1)+" 号位临时用笔",Text(on?"一笔":"常用",12,on?Accent:Muted,on),
                        on?AccentSoft:Subtle,Hover,on?Halo:Frame,54,30);
                    toggle.IsEnabled=pen!=null&&pen.Id!=null;
                    toggle.ToolTip=pen==null?"选择画笔":pen.Eraser?"移除临时橡皮擦":on?"改为普通选笔":"固定到首页，临时用一笔";
                    AutomationProperties.SetItemStatus(toggle,on?"一笔":"普通选笔");
                    toggle.Click+=delegate{
                        double offset=scroll.VerticalOffset;
                        Plan.Assign(at,on&&pen.Eraser?null:pen.Id);
                        Plan.Once[at]=!on;
                        Edit(false);ShowLoans();scroll.ScrollToVerticalOffset(offset);
                        wheel.Mark(at);
                    };
                    DockPanel.SetDock(toggle,Dock.Right);line.Children.Add(toggle);
                    var face=new DockPanel{Margin=new Thickness(6,0,5,0)};
                    var direction=(FrameworkElement)GuideIcons.Get("chevron-right",on?Accent:Muted,16);
                    direction.RenderTransformOrigin=new Point(.5,.5);
                    direction.RenderTransform=new RotateTransform(positions.Angle(i)-90);
                    direction.Margin=new Thickness(0,0,8,0);
                    DockPanel.SetDock(direction,Dock.Left);face.Children.Add(direction);
                    var name=Text(pen==null?(Plan.Pins[i]==null?"选择画笔":"缺少画笔"):pen.Name,13,on?Accent:Ink,on);
                    face.Children.Add(name);
                    var edit=MakeButton("选择 "+(i+1)+" 号位临时工具",face,Transparent,Hover,Transparent,double.NaN,34);
                    edit.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    edit.ToolTip="选择 "+(i+1)+" 号位的画笔或橡皮擦";
                    edit.Click+=delegate{EditLoan(at);};
                    edit.MouseEnter+=delegate{if(wheel.Page==0)wheel.Mark(at);};
                    edit.MouseLeave+=delegate{wheel.Mark(-1);};
                    line.Children.Add(edit);options.Children.Add(line);
                }
                Tell(catalog.Erasers.Count==0?"先点方向选笔，或将「常用」改为「一笔」。":
                    "点笔名或左侧花瓣，可将这个方向换成橡皮擦。");
            }
        }
    }
}
