using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private readonly Dictionary<string,OrbitEditor> orbitEditors=new Dictionary<string,OrbitEditor>();
        private OrbitEditor orbitPage;

        private FrameworkElement BuildOrbitPage()
        {
            if(!orbitEditors.TryGetValue(DrawingApps.Id,out orbitPage))
                orbitEditors[DrawingApps.Id]=orbitPage=new OrbitEditor(this);
            return orbitPage;
        }

        private bool HandleOrbitKey(Key key,ModifierKeys mods){return orbitPage!=null&&orbitPage.Handle(key,mods);}

        private sealed partial class OrbitEditor : Grid
        {
            private readonly StudioWindow owner;
            private readonly bool ps;
            private readonly OrbitBook book;
            private readonly OrbitWheel wheel=new OrbitWheel();
            private readonly StackPanel options=new StackPanel();
            private readonly ScrollViewer scroll;
            private readonly Grid plate;
            private readonly TextBlock message=Text("",12.5,Muted), source=Text("",12,Muted);
            private readonly TextBlock workTitle=Text("",14,Ink,true),hint=Text("",12,Muted);
            private readonly Button save,revert,play;
            private readonly DispatcherTimer replay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(110)};
            private OrbitCatalog catalog;
            private OrbitBook.Library draft;
            private OrbitPlan Plan {get{return draft.Plans[draft.Active];}}
            private CancellationTokenSource read;
            private readonly OrbitSample.Cache samples=new OrbitSample.Cache();
            private CancellationTokenSource thumbnails;
            private int trigger,previous,sideKey,holdMs;
            private bool dirty,inside;
            internal bool Unsaved {get{return dirty&&catalog!=null&&!catalog.Demo;}}
            private Action back;
            private Popup menu;
            private Button recorder;
            private Action<int> record;
            private TextBlock recordingLabel;
            private string savedLabel;
            private int slot=-1;

            internal OrbitEditor(StudioWindow parent)
            {
                owner=parent;ps=DrawingApps.IsPhotoshop;book=OrbitBook.Current;
                MaxWidth=1140;
                Margin=new Thickness(28,18,28,22);
                RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                RowDefinitions.Add(new RowDefinition());
                RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});

                var header=new DockPanel{Margin=new Thickness(0,0,0,17)};
                var refresh=ActionButton("刷新画笔","sync",34,LoadAgain,false,true);
                var tools=Row(refresh);
                DockPanel.SetDock(tools,Dock.Right);header.Children.Add(tools);
                var label=Text("环形选笔",26,Ink,true);
                label.Margin=new Thickness(0,0,12,0);DockPanel.SetDock(label,Dock.Left);
                header.Children.Add(label);header.Children.Add(source);
                Children.Add(header);

                var content=new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.35,GridUnitType.Star)});
                content.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=282,MaxWidth=370,Width=new GridLength(1,GridUnitType.Star)});
                plate=new Grid{ClipToBounds=true};
                plate.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                plate.RowDefinitions.Add(new RowDefinition());
                plate.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                var stage=new Border{BorderBrush=Frame,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),
                    Margin=new Thickness(0,0,15,0),Child=plate};
                stage.SizeChanged+=delegate{
                    if(stage.ActualWidth>1&&stage.ActualHeight>1)plate.Clip=new RectangleGeometry(new Rect(plate.RenderSize),15,15);
                };
                var top=new DockPanel{Margin=new Thickness(18,15,14,0)};
                play=ActionButton("重播动效","replay",90,Replay);
                DockPanel.SetDock(play,Dock.Right);top.Children.Add(play);
                var mark=GuideIcons.Get("work-kit",Accent,19);
                DockPanel.SetDock(mark,Dock.Left);top.Children.Add(mark);
                workTitle.Margin=new Thickness(8,0,5,0);top.Children.Add(workTitle);
                plate.Children.Add(top);
                wheel.Pressed=at=>{if(loanList)EditLoan(at);else ShowPins(at);};
                wheel.Swapped=Swap;
                wheel.Rehearsed=b=>Tell(b==null?"已取消试选。":
                    "试选「"+b.Name+"」  ·  仅预览，未更换画笔。");
                var preview=new Viewbox{Child=wheel,MaxWidth=528,MaxHeight=528,Stretch=Stretch.Uniform,
                    RenderTransform=zoom,RenderTransformOrigin=new Point(.5,.5),
                    Margin=new Thickness(4,1,4,0)};
                preview.SizeChanged+=delegate{wheel.Compact=Math.Min(preview.ActualWidth,preview.ActualHeight)<365;};
                AddAt(plate,preview,1);
                hint.TextAlignment=TextAlignment.Center;
                hint.TextWrapping=TextWrapping.Wrap;
                hint.Margin=new Thickness(10,0,10,17);AddAt(plate,hint,2);
                BuildPracticeBar();WireTrial();
                replay.Tick+=delegate{replay.Stop();if(catalog!=null)wheel.Bind(catalog,Plan,true,true);};
                content.Children.Add(stage);
                scroll=new ScrollViewer{Content=options,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                options.Margin=new Thickness(17,4,17,14);
                var side=new Border{Background=Surface,BorderBrush=Frame,BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(14),Child=TabletTabs()};
                Grid.SetColumn(side,1);content.Children.Add(side);
                AddAt(this,content,1);

                var footer=new DockPanel{Margin=new Thickness(1,16,0,0)};
                save=ActionButton("保存并应用","save",126,Apply,true);
                revert=ActionButton("还原更改","undo",96,Reset);
                var actions=Row(revert,save);
                DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);
                message.TextWrapping=TextWrapping.Wrap;
                message.Margin=new Thickness(0,0,9,0);message.MaxHeight=54;
                footer.Children.Add(message);
                AddAt(this,footer,2);
                SizeChanged+=delegate{
                    bool small=ActualWidth<756,shortView=ActualHeight<540;
                    header.Margin=new Thickness(0,0,0,shortView?7:17);
                    top.Margin=new Thickness(18,shortView?5:15,14,0);
                    footer.Margin=new Thickness(1,shortView?8:16,0,0);
                    hint.Visibility=shortView||tablet?Visibility.Collapsed:Visibility.Visible;
                    practiceHint.Visibility=ActualHeight<498?Visibility.Collapsed:Visibility.Visible;
                    options.Margin=new Thickness(small?12:18,4,small?12:18,14);
                    stage.Margin=new Thickness(0,0,small?10:16,0);
                };
                Palette();
            }

            private static TextBlock Text(string label,double size,Brush ink,bool strong=false)
            {
                var t=Label(label,size,ink,strong?FontWeights.SemiBold:FontWeights.Normal);
                t.VerticalAlignment=VerticalAlignment.Center;
                t.TextTrimming=TextTrimming.CharacterEllipsis;
                return t;
            }

            private static StackPanel Row(params UIElement[] children)
            {
                var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                foreach(var item in children)row.Children.Add(item);
                return row;
            }

            private static Button ActionButton(string name,string icon,double width,Action click,bool primary=false,bool iconOnly=false)
            {
                var ink=primary?OnPrimary:Accent;
                var group=Row();
                if(icon!=null)group.Children.Add(GuideIcons.Get(icon,ink,17));
                if(!iconOnly)
                {
                    var label=Text(name,13,ink,true);
                    if(icon!=null)label.Margin=new Thickness(7,0,0,0);
                    group.Children.Add(label);
                }
                var b=MakeButton(name,group,primary?Primary:Transparent,primary?PrimaryHover:Hover,
                    Transparent,width,primary?36:32);
                if(iconOnly)b.ToolTip=name;
                b.Click+=delegate{click();};
                return b;
            }

            private void Tell(string value,bool error=false)
            {
                message.Text=value??"";message.ToolTip=message.Text;message.Foreground=error?Danger:Muted;
            }

            internal void Palette()
            {
                plate.Background=OrbitArt.Wash("#E6F3F1","#F2F5F6","#1B3141","#131D30");
                if(catalog!=null&&inside)Draw(false);
            }

            private void Replay()
            {
                if(catalog==null)return;
                if(loanList&&loanDemo!=null)
                {
                    if(MotionEnabled)loanDemo.Play();
                    else Tell("已关闭动效。可按住右侧的笔迹试擦一笔。");
                    return;
                }
                if(TestPage){PlayGesture(Plan.Flick?2:1);return;}
                EndTrial();replay.Stop();
                if(!MotionEnabled){Tell("已关闭界面动效，可在设置中开启。");return;}
                wheel.Fold();replay.Start();
            }

            internal void Leave()
            {
                CloseTuning();
                EndTrial();inside=false;
                if(read!=null){read.Cancel();read=null;}
                EndSamples();
                CloseMenu();StopRecording();replay.Stop();
                wheel.Release();
            }

            private void LoadAgain()
            {
                if(!ps&&!ProfileSync.Busy)
                {
                    if(ProfileSync.Linked)ProfileSync.Poll(true);
                    else ProfileSync.Detect(null);
                }
                Reload(true);
            }

            internal async void Reload(bool force)
            {
                inside=true;
                if(read!=null){read.Cancel();read=null;}
                if(ps)
                {
                    var list=PsOrbit.Loaded;
                    if(force||list==null||!list.Library.Online&&PsBridge.Running)
                    {
                        var job=read=new CancellationTokenSource();
                        save.IsEnabled=false;
                        source.Text="读取 Photoshop 画笔…";
                        try
                        {
                            list=await PsOrbit.ReadAsync(job.Token);
                            if(job!=read)return;
                        }
                        catch(OperationCanceledException){return;}
                        catch(Exception ex)
                        {
                            if(job!=read)return;
                            list=null;Tell(ex.GetBaseException().Message,true);
                        }
                        finally{if(read==job)read=null;job.Dispose();}
                    }
                    Present(list==null||list.Library.Items.Count==0?new OrbitCatalog():list.Catalog);
                }
                else
                {
                    var library=BrushPicker.Library();
                    Present(library==null||library.Brushes.Count==0?new OrbitCatalog():new OrbitCatalog(library));
                    ProfileSync.CheckOnDemand();
                }
            }

            private void Present(OrbitCatalog next)
            {
                bool keep=draft!=null&&dirty&&draft.Scope==next.Scope;
                catalog=next;
                source.Text=catalog.Demo?"内置示例":catalog.All.Count+" 支画笔"+
                    (ps&&!catalog.Photoshop.Library.Online?"  ·  离线":"");
                if(!keep)Revert();
                ShowHome();
                Draw(true);
                if(book.Error!=null)Tell(book.Error,true);
                else if(catalog.Demo)Tell(ps?"当前为示例。打开 Photoshop 后可刷新画笔。":
                    "当前为示例。请在画笔管理中选择 SAI2 画笔库。");
                else Tell(keep?"保留了未应用的更改。":tablet?TrialHint():"在画布按住快捷键，移向画笔后松开。");
            }

            private void Revert()
            {
                draft=book.Draft(catalog.Scope);
                trigger=book.Open;previous=book.Previous;sideKey=book.Side;holdMs=book.HoldMs;dirty=false;
                if(catalog.Demo)Plan.Name="示例画笔";
            }

            private void Reset()
            {
                if(catalog==null)return;
                Revert();ShowHome();Draw(true);Tell("已恢复已保存的工作方案。");
            }

            private void Draw(bool animate)
            {
                EndTrial();replay.Stop();
                wheel.Bind(catalog,Plan,true,animate);
                FitGesturePreview();
                workTitle.Text=Plan.Name;workTitle.ToolTip=Plan.Name;
                UpdateHint();
                save.IsEnabled=!catalog.Demo&&read==null&&tuning==null;
                revert.IsEnabled=dirty;
            }

            private void UpdateHint()
            {
                hint.Text=wheel.HasBrushes?"按住圆心试选    ·    点选固定    ·    首页拖动换位"+(wheel.Pages>1?"    ·    滚轮翻页":""):
                    "当前没有画笔，点空位添加或更换画笔集";
            }

            private void Edit(bool animate=false)
            {
                dirty=true;
                Tell(catalog.Demo?"示例仅用于体验，关联画笔库后可保存。":"尚未应用更改");
                Draw(animate);
            }

            private void CloseMenu()
            {
                if(menu==null)return;
                menu.IsOpen=false;menu=null;
            }

            private void Section(string label,bool line=false)
            {
                if(line)options.Children.Add(new Border{Height=1,Background=Frame,Margin=new Thickness(0,15,0,0)});
                var t=Text(label,13,Muted,true);
                t.Margin=new Thickness(0,15,0,8);
                options.Children.Add(t);
            }

            private void Block(string text,bool error=false)
            {
                var note=Text(text,12.5,error?Danger:Muted);
                note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,7,0,5);
                options.Children.Add(note);
            }

            private void Line(string label,FrameworkElement control)
            {
                var row=new DockPanel{Margin=new Thickness(0,5,0,4),MinHeight=32};
                DockPanel.SetDock(control,Dock.Right);
                row.Children.Add(control);
                row.Children.Add(Text(label,13,Ink));
                options.Children.Add(row);
            }

            private Button Choice(string action,string value,Action<Button> open)
            {
                var row=new DockPanel{Margin=new Thickness(10,0,10,0)};
                var arrow=GuideIcons.Get("chevron-down",Muted,16);
                DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
                var text=Text(value,13,Ink);text.Margin=new Thickness(0,0,6,0);
                row.Children.Add(text);
                var b=MakeButton(action,row,Subtle,Hover,Frame,double.NaN,34);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                b.ToolTip=value;b.Click+=delegate{open(b);};
                AutomationProperties.SetItemStatus(b,value);
                return b;
            }

            private Button Option(string value,string selected,Action<string> select)
            {
                var t=Text(value,13,value==selected?Accent:Ink,value==selected);
                t.Margin=new Thickness(10,0,10,0);
                var b=MakeButton(value,t,value==selected?AccentSoft:Transparent,Hover,Transparent,double.NaN,32);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.ToolTip=value;
                b.Click+=delegate{CloseMenu();select(value);};
                return b;
            }

            private void Menu(Button target,IEnumerable<string> values,string selected,Action<string> select)
            {
                CloseMenu();
                var names=values.ToList();
                if(names.Count>12)
                {
                    BackTo(ShowHome,AutomationProperties.GetName(target));
                    var search=AddEntryField(options,"按名称筛选","筛选项目","");
                    var results=new StackPanel();
                    options.Children.Add(results);
                    int skip=0;
                    Action render=null;
                    render=delegate{
                        results.Children.Clear();
                        string query=search.Text.Trim();
                        var page=names.Where(n=>n.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)
                            .Skip(skip).Take(17).ToList();
                        foreach(string name in page.Take(16))
                            results.Children.Add(Option(name,selected,select));
                        if(page.Count==0)results.Children.Add(Text("没有匹配项",12,Muted));
                        var more=Row();
                        if(skip>0)more.Children.Add(ActionButton("上一页","chevron-left",97,()=>{skip-=16;render();scroll.ScrollToHome();}));
                        if(page.Count>16)more.Children.Add(ActionButton("下一页","chevron-right",97,()=>{skip+=16;render();scroll.ScrollToHome();}));
                        results.Children.Add(more);
                    };
                    search.TextChanged+=delegate{skip=0;render();};
                    render();search.Focus();
                    return;
                }
                var entries=new StackPanel();
                foreach(var v in names)
                    entries.Children.Add(Option(v,selected,select));
                var panel=new Border{Background=Surface,BorderBrush=OutlineBrush,BorderThickness=new Thickness(1),
                    Width=Math.Max(190,target.ActualWidth),Padding=new Thickness(4),CornerRadius=new CornerRadius(8),
                    Child=new ScrollViewer{Content=entries,MaxHeight=224,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
                menu=new Popup{AllowsTransparency=true,PlacementTarget=target,Placement=PlacementMode.Bottom,
                    VerticalOffset=4,Child=panel,StaysOpen=false,PopupAnimation=MotionEnabled?PopupAnimation.Fade:PopupAnimation.None};
                menu.IsOpen=true;
            }

            private void BackTo(Action go,string name)
            {
                CloseTuning();
                if(loanList){loanList=false;loanDemo=null;wheel.HomeOnly=false;UpdateHint();}
                EndTrial();EndSamples();
                CloseMenu();StopRecording();options.Children.Clear();back=go;guide=null;
                ((Border)tabs.Parent).Visibility=go==null?Visibility.Visible:Visibility.Collapsed;
                if(go!=null)practiceBar.Visibility=Visibility.Collapsed;
                LabelReplay();
                scroll.ScrollToHome();
                save.IsEnabled=catalog!=null&&!catalog.Demo&&read==null;
                if(go!=null)
                {
                    var header=new DockPanel{Margin=new Thickness(0,10,0,9)};
                    var close=ActionButton("返回布局","back",30,go,false,true);
                    close.Margin=new Thickness(0,0,5,0);header.Children.Add(close);
                    header.Children.Add(Text(name,15,Ink,true));
                    options.Children.Add(header);
                    if(IsVisible&&MotionEnabled)CatalogEntrance(options,6,152);
                }
            }

            private void ShowHome()
            {
                BackTo(null,null);
                slot=-1;
                wheel.Mark(-1);
                UpdateTabs();
                FitGesturePreview();
                StrokeActions();
                if(tablet){TabletOptions();return;}
                Section("工作方案");
                var head=new DockPanel();
                var add=ActionButton("新建工作方案","add",32,()=>NamePlan(true),false,true);
                var rename=ActionButton("重命名工作方案","edit",31,()=>NamePlan(false),false,true);
                var remove=ActionButton("删除工作方案","delete",31,RemovePlan,false,true);
                remove.IsEnabled=draft.Plans.Count>1;
                var buttons=Row(add,rename,remove);
                DockPanel.SetDock(buttons,Dock.Right);
                head.Children.Add(buttons);
                head.Children.Add(Choice("选择工作方案",Plan.Name,b=>Menu(b,draft.Plans.Select(p=>p.Name),Plan.Name,name=>{
                    draft.Active=draft.Plans.FindIndex(p=>p.Name==name);ShowHome();Edit(true);
                })));
                options.Children.Add(head);
                Section("选笔布局",true);
                var sizes=Row();
                foreach(int n in new[]{4,6,8})
                {
                    int size=n;
                    bool selected=n==Plan.Count;
                    var b=MakeButton("每页 "+n+" 支",Text(n+" 支",12.5,selected?Accent:Muted,selected),
                        selected?AccentSoft:Transparent,Hover,selected?Halo:Transparent,51,30);
                    AutomationProperties.SetItemStatus(b,selected?"已选择":"");
                    b.Click+=delegate{Plan.Count=size;ShowHome();Edit(true);};
                    sizes.Children.Add(b);
                }
                var rotate=ActionButton("顺时针旋转一格","orbit-turn",32,delegate{
                    Plan.Rotate();
                    if(replay.IsEnabled){Edit(false);return;}
                    wheel.RotateForward();dirty=true;revert.IsEnabled=true;
                    Tell(catalog.Demo?"已旋转示例布局。":"已顺时针旋转一格，保存后生效。");
                },false,true);
                rotate.Margin=new Thickness(4,0,0,0);sizes.Children.Add(rotate);
                Line("每页",sizes);
                var groups=new Dictionary<string,string>{{"","收藏优先"},{"favorite","仅收藏"},{"recent","最近使用"}};
                foreach(string group in catalog.Groups)groups["set:"+group]=(ps?"分组 · ":"画笔集 · ")+group;
                if(!ps)foreach(string group in catalog.All.Select(b=>b.Group).Where(g=>!String.IsNullOrEmpty(g)).Distinct())
                    groups["group:"+group]="分组 · "+group;
                string active;
                if(!groups.TryGetValue(Plan.Source,out active))active="原画笔集已移除";
                var choice=Choice("选择画笔来源",active,b=>Menu(b,groups.Values,active,label=>{
                    Plan.Source=groups.First(p=>p.Value==label).Key;ShowHome();Edit(true);
                }));
                choice.Margin=new Thickness(0,6,0,0);choice.IsEnabled=!catalog.Demo;options.Children.Add(choice);
                Section("画布快捷键",true);
                Line("呼出选笔环",KeyControl(true));
                Line("上一支",KeyControl(false));
                if(!ps&&!catalog.Demo)
                {
                    Section("联动键位",true);
                    var key=Choice("选择关联键位方案",String.IsNullOrEmpty(Plan.Keys)?"仅切换画笔":Plan.Keys,ChooseScheme);
                    options.Children.Add(key);
                    if(!ProfileSync.Linked)Block("先在「快捷键」中关联 SAI2。");
                }
                if(catalog.Demo)
                    options.Children.Add(ActionButton("前往画笔管理","brush",132,()=>owner.Navigate("brushes")));
            }
        }
    }
}
