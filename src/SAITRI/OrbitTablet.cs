using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            private bool tablet;
            private readonly Grid tabs=new Grid();
            private readonly Border selectedTab=new Border{Background=AccentSoft,CornerRadius=new CornerRadius(6),
                BorderBrush=Halo,BorderThickness=new Thickness(1),IsHitTestVisible=false};
            private readonly ScaleTransform zoom=new ScaleTransform();
            private readonly Grid practiceBar=new Grid{Margin=new Thickness(12,2,12,9)};
            private readonly Border[] badges=new Border[3];
            private readonly MotionIcon[] marks=new MotionIcon[3];
            private readonly TextBlock practiceHint=Text("",12,Muted);
            private int activeBadge=-1;
            private int mapped {get{return sideKey==OrbitBook.Follow?trigger:sideKey;}}

            private DockPanel TabletTabs()
            {
                var panel=new DockPanel();
                var frame=new Border{Child=tabs,Background=Subtle,BorderBrush=Frame,BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(9),Padding=new Thickness(3),Margin=new Thickness(12,12,12,1)};
                DockPanel.SetDock(frame,Dock.Top);
                panel.Children.Add(frame);panel.Children.Add(scroll);
                tabs.Children.Add(selectedTab);
                for(int i=0;i<2;i++)
                {
                    tabs.ColumnDefinitions.Add(new ColumnDefinition());
                    bool pen=i==1;
                    string name=pen?"笔侧键与划选":"布局与键位";
                    var b=ActionButton(name,pen?"pen-side":"orbit",double.NaN,()=>ChooseTab(pen));
                    Grid.SetColumn(b,i);tabs.Children.Add(b);
                }
                return panel;
            }

            private void ChooseTab(bool pen)
            {
                if(catalog==null||read!=null||pen==tablet&&back==null&&guide==null)return;
                EndTrial();
                tablet=pen;
                var shift=new TranslateTransform();
                selectedTab.RenderTransform=shift;
                double dx=selectedTab.ActualWidth*(pen?-1:1);
                ShowHome();Draw(false);
                OrbitArt.Ease(shift,TranslateTransform.XProperty,dx,0,165);
                if(MotionEnabled)CatalogEntrance(options,5,140);
                Tell(pen?TrialHint():"首页拖动换位，按住圆心可以试选。");
            }

            private void UpdateTabs()
            {
                int active=tablet?1:0;
                Grid.SetColumn(selectedTab,active);
                for(int i=0;i<2;i++)
                {
                    var b=(Button)tabs.Children[i+1];
                    var label=(TextBlock)((StackPanel)b.Content).Children[1];
                    label.Foreground=i==active?Accent:Muted;
                    label.FontWeight=i==active?FontWeights.SemiBold:FontWeights.Normal;
                    AutomationProperties.SetItemStatus(b,i==active?"已选择":"");
                }
            }

            private void BuildPracticeBar()
            {
                string[] icons={"pen-tap","pen-hold","pen-flick"};
                string[] names={"轻按","长按","快划"};
                string[] actions={"上一支","展开","换笔"};
                for(int i=0;i<3;i++)
                {
                    practiceBar.ColumnDefinitions.Add(new ColumnDefinition());
                    var icon=marks[i]=(MotionIcon)GuideIcons.Get(icons[i],Accent,18);
                    var label=Text(names[i],12,Ink,true);label.Margin=new Thickness(5,0,5,0);
                    var line=Row(icon,label,Text(actions[i],12,Muted));
                    var box=new Viewbox{Child=line,StretchDirection=StretchDirection.DownOnly,Stretch=Stretch.Uniform};
                    var face=badges[i]=new Border{Padding=new Thickness(4,5,4,5),Margin=new Thickness(2,0,2,0),
                        CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Child=box};
                    int index=i;
                    var example=MakeButton("演示"+names[i],face,Transparent,Hover,Transparent,double.NaN,33);
                    example.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    example.ToolTip="演示"+names[i]+"，不改变设置或画布工具";
                    example.Click+=delegate{PlayGesture(index);};
                    Grid.SetColumn(example,i);practiceBar.Children.Add(example);
                }
                Grid.SetColumnSpan(practiceHint,3);
                practiceBar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                practiceBar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                practiceHint.TextAlignment=TextAlignment.Center;practiceHint.Margin=new Thickness(3,6,3,0);
                practiceHint.TextWrapping=TextWrapping.Wrap;
                AddAt(practiceBar,practiceHint,1);
                practiceBar.Visibility=Visibility.Collapsed;
                AddAt(plate,practiceBar,2);
            }

            private void Highlight(int index)
            {
                if(activeBadge==index)return;
                activeBadge=index;
                for(int i=0;i<badges.Length;i++)
                {
                    var face=badges[i];
                    face.BorderBrush=i==index?Halo:Transparent;
                    face.Background=i==index?AccentSoft:Transparent;
                    marks[i].SetActive(i==index);
                }
            }

            private void FitGesturePreview()
            {
                bool enabled=tablet&&back==null;
                practiceBar.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
                hint.Visibility=ActualHeight<540||enabled?Visibility.Collapsed:Visibility.Visible;
                practiceHint.Visibility=ActualHeight<498?Visibility.Collapsed:Visibility.Visible;
                double target=Plan.RingSize<0?.78:Plan.RingSize>0?1:.9;
                if(!enabled&&Plan.RingSize==0)target=1;
                if(Math.Min(plate.ActualWidth,plate.ActualHeight)<355)target=.5+.5*target;
                OrbitArt.Ease(zoom,ScaleTransform.ScaleXProperty,zoom.ScaleX,target,152);
                OrbitArt.Ease(zoom,ScaleTransform.ScaleYProperty,zoom.ScaleY,target,152);
                if(enabled)
                {
                    Highlight(-1);
                    badges[2].Opacity=Plan.Flick?1:.72;
                    practiceHint.Text=mapped==0?"按住圆心模拟侧键  ·  仅在这里试选":
                        "按住圆心或 "+ShortcutUsage.DisplayKeys(mapped)+" 试选";
                }
            }

            private static FrameworkElement Segments(string label,string[] values,int selected,Action<int> click,double width)
            {
                var group=new Grid{Width=width};
                for(int i=0;i<values.Length;i++)
                {
                    int n=i;
                    bool on=selected==i;
                    group.ColumnDefinitions.Add(new ColumnDefinition());
                    var b=MakeButton(label+" "+values[i],Text(values[i],12.5,on?Accent:Muted,on),on?AccentSoft:Transparent,
                        Hover,on?Halo:Transparent,double.NaN,30);
                    AutomationProperties.SetItemStatus(b,on?"已选择":"");
                    b.Click+=delegate{if(!on)click(n);};
                    Grid.SetColumn(b,i);group.Children.Add(b);
                }
                return group;
            }

            private void TabletLine(string name,string icon,FrameworkElement field)
            {
                var line=new DockPanel{Margin=new Thickness(0,4,0,4),MinHeight=30};
                DockPanel.SetDock(field,Dock.Right);line.Children.Add(field);
                var pic=GuideIcons.Get(icon,Accent,17);
                DockPanel.SetDock(pic,Dock.Left);line.Children.Add(pic);
                var title=Text(name,13,Ink);
                title.Margin=new Thickness(7,0,2,0);
                line.Children.Add(title);
                options.Children.Add(line);
            }

            private void Tune(Action update,bool bloom=false)
            {
                double keep=scroll.VerticalOffset;
                update();ShowHome();Edit(bloom);
                scroll.ScrollToVerticalOffset(keep);
            }

            private void TabletOptions()
            {
                var head=new DockPanel{Margin=new Thickness(0,10,0,5)};
                var help=ActionButton("设置指引","book",86,ShowPenGuide);
                DockPanel.SetDock(help,Dock.Right);head.Children.Add(help);
                var state=Text(mapped==0?"未启用":sideKey<0?"沿用呼出键":"独立按键",11.5,mapped==0?Muted:Accent);
                state.Margin=new Thickness(9,0,0,0);
                head.Children.Add(Row(Text("笔侧键",13,Ink,true),state));
                options.Children.Add(head);
                var keys=new DockPanel{Margin=new Thickness(0,1,0,1)};
                var clear=ActionButton("停用笔侧键","close",26,()=>Tune(()=>sideKey=0),false,true);
                clear.IsEnabled=sideKey!=0;
                DockPanel.SetDock(clear,Dock.Right);keys.Children.Add(clear);
                var use=MakeButton("沿用呼出键",Text("沿用呼出键",12.5,sideKey<0?Accent:Ink,sideKey<0),
                    sideKey<0?AccentSoft:Subtle,Hover,sideKey<0?Halo:Frame,100,33);
                use.Margin=new Thickness(0,0,6,0);
                use.IsEnabled=trigger!=0;
                use.ToolTip=trigger==0?"请先在布局与键位中设置呼出键":ShortcutUsage.DisplayKeys(trigger);
                use.Click+=delegate{if(sideKey>=0)Tune(()=>sideKey=OrbitBook.Follow);};
                DockPanel.SetDock(use,Dock.Left);keys.Children.Add(use);
                keys.Children.Add(SideRecorder());
                options.Children.Add(keys);
                Block(mapped==0?"先选按键，再到数位板驱动里设置侧键。":
                    "在数位板驱动里，将侧键设为按住 "+ShortcutUsage.DisplayKeys(mapped)+"。");
                var timing=Segments("长按时长",new[]{"160","220","300"},holdMs==160?0:holdMs==220?1:2,
                    i=>Tune(()=>holdMs=new[]{160,220,300}[i]),146);
                timing.ToolTip="按住多久展开选笔环，单位为毫秒。侧键和快速划选共用。";
                if(Plan.Tuning==null)TabletLine("长按 (ms)","pen-hold",timing);
                else
                {
                    TabletLine("长按展开","pen-hold",Nudge("长按时长",0,Plan.Tuning));
                    TabletLine("快划距离","pen-reach",Nudge("快划距离",1,Plan.Tuning));
                    TabletLine("轻按容错","pen-steady",Nudge("轻按容错",2,Plan.Tuning));
                    options.Children.Add(ActionButton("恢复原始手感","undo",double.NaN,ClearTuning));
                }

                options.Children.Add(new Border{Height=1,Background=Frame,Margin=new Thickness(0,10,0,10)});
                TabletLine("快速划选","pen-flick",Segments("快速划选",new[]{"关","开"},Plan.Flick?1:0,
                    i=>Tune(()=>Plan.Flick=i==1),100));
                Block(Plan.Flick?"划向首页画笔，松开选用。回到起点取消。":
                    "开启后，按键短划即可换笔，无需等选笔环展开。");
                if(Plan.Flick&&mapped==0&&trigger==0)Block("请设置呼出键或单独录入笔侧键，以便在画布上快划。",true);
                if(Plan.Flick)
                {
                    int pinned=Plan.Pins.Take(Plan.Count).Count(p=>p!=null);
                    bool full=pinned==Plan.Count;
                    var pin=full?ActionButton("调整位置","edit",double.NaN,()=>ChooseTab(false)):
                        ActionButton("固定首页方向","orbit-pin",double.NaN,PinPage);
                    pin.ToolTip=full?"回到布局页，拖动换位或取消固定。":"按当前顺序固定已有画笔，避免最近使用改变方向。";
                    Line("已固定 "+pinned+" / "+Plan.Count,pin);
                }
                Section("布局与手感",true);
                var choices=new[]{"小","标准","大"};
                TabletLine("环大小","orbit-size",Segments("选笔环大小",choices,Plan.RingSize+1,i=>Tune(()=>Plan.RingSize=i-1),146));
                var zone=Segments("取消区",choices,Plan.Zone+1,i=>Tune(()=>Plan.Zone=i-1),146);
                zone.ToolTip=Plan.Tuning==null?"取消区越大，触发快划需要移动的距离越长。":"已校准快划距离，取消区仅影响展开后的选笔环。";
                TabletLine("取消区","orbit-zone",zone);
                Line("惯用手",Segments("惯用手",new[]{"左手","右手"},Plan.Left?0:1,i=>Tune(()=>Plan.Left=i==0,true),146));
            }

            private Button SideRecorder()
            {
                var text=Text(sideKey>0?ShortcutUsage.DisplayKeys(sideKey):"单独录入",12.5,Accent,true);
                var b=MakeButton("录入笔侧键",text,sideKey>0?AccentSoft:Subtle,Hover,sideKey>0?Halo:Frame,double.NaN,33);
                b.ToolTip=sideKey>0?text.Text+" · 点击重新录入":"按下侧键映射的组合键或功能键";
                b.Click+=delegate{
                    EndTrial();StopRecording();
                    recorder=b;recordingLabel=text;savedLabel=text.Text;text.Text="请按键…";
                    record=chord=>{
                        if(chord==trigger&&trigger!=0){Tune(()=>sideKey=OrbitBook.Follow);return;}
                        if(chord==previous){Tell("这个键已用于「上一支」，请换一个按键。",true);return;}
                        if(!OrbitBook.ValidSide(chord,trigger,previous,holdMs))
                        {Tell("请用组合键、F1 至 F11 或 F13 至 F24，避开系统保留键。",true);return;}
                        var used=GuideData.Search("").FirstOrDefault(e=>e.Chord==chord);
                        if(used!=null){Tell("这个键已用于「"+used.Title+"」。",true);return;}
                        Tune(()=>sideKey=chord);
                        Tell("已录入 "+ShortcutUsage.DisplayKeys(chord)+"。试按后点「保存并应用」。");
                    };
                    Tell("按下侧键映射的组合键或功能键。按 Esc 取消录入。");
                    b.Focus();
                };
                return b;
            }

            private void PinPage()
            {
                var home=catalog.Home(Plan);
                int added=0;
                for(int i=0;i<Plan.Count;i++)
                {
                    if(Plan.Pins[i]!=null||home[i]==null||home[i].Id==null||Plan.Pins.Contains(home[i].Id))continue;
                    Plan.Pins[i]=home[i].Id;
                    added++;
                }
                if(added==0){Tell("没有可新增的固定画笔。请检查空位、重名或其他布局中已固定的画笔。");return;}
                Tune(delegate{});
                Tell("已固定 "+added+" 支画笔。可在「布局与键位」逐一调整。");
            }
        }
    }
}
