using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Grid comparePage;
        private CancellationTokenSource compareLoad;
        private List<UIElement> behindCompare;
        private bool CompareOpen { get { return comparePage!=null; } }

        private sealed class Comparison
        {
            internal SaiTool Tool;
            internal BrushStudy Study;
            internal Border Board;
            internal TextBlock Source,Diameter;
            internal string Size {get{return Study!=null?Study.Size:ToolSize(Tool);}}
            internal string Name { get { return Study!=null?Study.Name:Tool.Name; } }
        }

        private void ShowBrushCompare(SaiProfile profile,List<SaiTool> tools)
        {
            if(profile==null||tools==null)return;
            OpenComparison(profile,tools.Where(t=>t!=null).Distinct().Take(4)
                .Select(t=>new Comparison{Tool=t}).ToList());
        }

        private void ShowStudyCompare(List<BrushStudy> studies)
        {
            if(studies==null)return;
            OpenComparison(null,studies.Where(t=>t!=null).Distinct().Take(4)
                .Select(t=>new Comparison{Study=t}).ToList());
        }

        private void CancelCompareLoad()
        {
            if(compareLoad==null)return;
            compareLoad.Cancel();
            compareLoad.Dispose();
            compareLoad=null;
        }

        private void CloseBrushCompare()
        {
            if(!CompareOpen)return;
            CancelCompareLoad();
            brushPage.Children.Remove(comparePage);
            comparePage=null;
            foreach(var view in behindCompare)
                if(view.Visibility==Visibility.Hidden)view.Visibility=Visibility.Visible;
            behindCompare=null;
            if(currentPage=="brushes")AnimateBody(-1);
        }

        private static FrameworkElement CompareTile(Comparison entry)
        {
            var grid=new Grid();
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            grid.RowDefinitions.Add(new RowDefinition());
            var top=new DockPanel{Margin=new Thickness(14,11,14,10)};
            var label=Label("",11.5,Accent,FontWeights.Medium);
            label.VerticalAlignment=VerticalAlignment.Center;
            entry.Source=label;
            var tag=new Border{Child=label,Background=AccentSoft,CornerRadius=new CornerRadius(3),
                Padding=new Thickness(8,4,8,4),VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(tag,Dock.Right);
            top.Children.Add(tag);
            var caption=Label(entry.Name,15,Ink,FontWeights.SemiBold);
            caption.ToolTip=entry.Name;
            caption.TextTrimming=TextTrimming.CharacterEllipsis;
            caption.VerticalAlignment=VerticalAlignment.Center;
            var diameter=entry.Diameter=Label(entry.Size,12,Muted,FontWeights.Normal);
            diameter.VerticalAlignment=VerticalAlignment.Center;
            diameter.Margin=new Thickness(10,0,10,0);
            var line=new DockPanel();
            DockPanel.SetDock(diameter,Dock.Right);
            line.Children.Add(diameter);
            line.Children.Add(caption);
            top.Children.Add(line);
            grid.Children.Add(top);
            entry.Board=PreviewFrame(null,4);
            entry.Board.Margin=new Thickness(6,0,6,6);
            AddAt(grid,entry.Board,1);
            return new Border{Child=grid,Background=Surface,BorderBrush=Frame,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(6),Margin=new Thickness(6)};
        }

        private void OpenComparison(SaiProfile profile,List<Comparison> items)
        {
            if(brushPage==null||items.Count==0)return;
            CloseBrushCompare();
            behindCompare=brushPage.Children.Cast<UIElement>().Where(v=>v.Visibility==Visibility.Visible).ToList();
            foreach(var child in behindCompare)child.Visibility=Visibility.Hidden;
            var page=new Grid{Background=Paper,MaxWidth=1152,Margin=new Thickness(24,14,24,14)};
            comparePage=page;
            page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            page.RowDefinitions.Add(new RowDefinition());
            page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var head=new DockPanel{Margin=new Thickness(4,0,4,10)};
            var back=BrushAction("返回画笔","back",null);
            back.Click+=delegate{CloseBrushCompare();};
            head.Children.Add(back);
            var replay=BrushAction("重播对比笔迹","replay","重播");
            DockPanel.SetDock(replay,Dock.Right);
            head.Children.Add(replay);
            ScrollViewer differences=null;
            Button compare=null;
            Action<bool> showDifferences=on=>{
                if(compare==null)return;
                if(on&&differences==null)
                {
                    differences=BenchDifferences(items);
                    AddAt(page,differences,2);
                }
                if(differences!=null)differences.Visibility=on?Visibility.Visible:Visibility.Collapsed;
                ((TextBlock)compare.Content).Text=on?"查看笔迹":"参数差异";
                BrushMode(compare,on);
            };
            if(items.Count>1)
            {
                compare=MakeButton("参数差异",Label("参数差异",13,Muted,FontWeights.Medium),
                    Transparent,Hover,Transparent,86,31);
                compare.Click+=delegate{showDifferences(differences==null||differences.Visibility!=Visibility.Visible);};
                DockPanel.SetDock(compare,Dock.Right);
                head.Children.Add(compare);
            }
            var before=MakeButton("对比落笔前",Label("落笔前",12.5,Muted,FontWeights.Medium),
                Transparent,Hover,Transparent,64,28);
            var after=MakeButton("对比落笔后",Label("落笔后",12.5,Muted,FontWeights.Medium),
                Transparent,Hover,Transparent,64,28);
            var pair=new Border{Background=Subtle,CornerRadius=new CornerRadius(5),Padding=new Thickness(2),
                Margin=new Thickness(6,0,10,0),Visibility=Visibility.Collapsed,
                Child=new StackPanel{Orientation=Orientation.Horizontal,Children={before,after}}};
            DockPanel.SetDock(pair,Dock.Right);
            head.Children.Add(pair);
            Action<bool> state=bare=>{BrushMode(before,bare);BrushMode(after,!bare);};
            Action<bool> frame=bare=>{
                showDifferences(false);
                state(bare);
                foreach(var item in items)
                {
                    var paper=item.Board.Child as PatternPaper;
                    if(paper!=null)paper.ShowBase(bare);
                }
            };
            before.Click+=delegate{frame(true);};
            after.Click+=delegate{frame(false);};
            var title=Label(items.Count==1?"试笔台":"试笔台 · "+items.Count+" 支对比",22,Ink,FontWeights.SemiBold);
            title.Margin=new Thickness(10,0,0,0);
            head.Children.Add(title);
            page.Children.Add(head);

            var selector=new WrapPanel();
            var buttons=new List<Button>();
            var help=Label("",12.5,Muted,FontWeights.Normal);
            help.Margin=new Thickness(6,8,6,0);
            help.TextWrapping=TextWrapping.Wrap;
            var canvas=new Grid{Margin=new Thickness(0,4,0,0)};
            int cols=Math.Min(2,items.Count);
            for(int c=0;c<cols;c++)canvas.ColumnDefinitions.Add(new ColumnDefinition());
            for(int r=0;r<(items.Count+cols-1)/cols;r++)canvas.RowDefinitions.Add(new RowDefinition());
            for(int j=0;j<items.Count;j++)
            {
                var card=CompareTile(items[j]);
                Grid.SetRow(card,j/cols);Grid.SetColumn(card,j%cols);
                if(j==2&&items.Count==3)Grid.SetColumnSpan(card,2);
                canvas.Children.Add(card);
            }
            int personalStart=BrushPath.Bench.Length+1;
            var personal=LabStorage.Paths().Where(p=>!String.IsNullOrEmpty(p.Data)).ToList();
            var caption=Label("我的运笔",13,Muted,FontWeights.Medium);
            caption.TextTrimming=TextTrimming.CharacterEllipsis;
            caption.VerticalAlignment=VerticalAlignment.Center;
            var option=new DockPanel{Margin=new Thickness(10,0,10,0)};
            var arrow=GuideIcons.Get("chevron-down",Muted,15);
            DockPanel.SetDock(arrow,Dock.Right);
            option.Children.Add(arrow);
            option.Children.Add(caption);
            var mine=MakeButton("我的运笔",option,Surface,Hover,Frame,126,31);
            mine.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            int mode=-1;
            Action<bool> refresh=null;
            var controls=new BenchControls(this,delegate{refresh(false);});
            refresh=play=>{
                if(comparePage!=page)return;
                showDifferences(false);
                pair.Visibility=Visibility.Collapsed;
                var source=mode>=personalStart?personal[mode-personalStart].Data:null;
                var preset=source==null&&mode>0?BrushPath.Bench[mode-1]:null;
                BenchScene scene=mode==0?null:controls.Select(preset,source);
                help.Text=source!=null?"按记录的运笔同步回放。当前为本地模拟，调整只在试笔台生效。":
                    preset==null?"保留原样张和配色，来源见卡片右上角。选择运笔后可统一笔径、压感、笔色和底纸。":
                    preset.Hint;
                LoadComparison(profile,items,scene,replay,play,measured=>{
                    if(preset==null)return;
                    // A local simulation also has a starting paper and a
                    // finished stroke. Keep both views available on the bench.
                    if(items.Any(item=>item.Board.Child is PatternPaper))
                    {
                        state(false);
                        pair.Visibility=Visibility.Visible;
                    }
                    help.Text=preset.Hint+(measured==items.Count?"  SAI2 虚拟笔实测，调整参数后切换为本地模拟。":
                        measured>0?"  实测与本地模拟同步展示，来源见各卡片。":"  本地模拟，仅在试笔台生效。");
                });
            };
            Action<int> select=index=>{
                if(mode==index){showDifferences(false);return;}
                mode=index;
                for(int j=0;j<buttons.Count;j++)BrushMode(buttons[j],j==index);
                bool personalMode=index>=personalStart;
                var path=personalMode?personal[index-personalStart]:null;
                caption.Text=personalMode?path.Name:"我的运笔";
                Tint(caption,TextBlock.ForegroundProperty,personalMode?Accent:Muted);
                Tint(mine,Control.BackgroundProperty,personalMode?AccentSoft:Surface);
                mine.ToolTip=personalMode?"我的运笔 · "+path.Name:"选择已保存的运笔";
                AutomationProperties.SetItemStatus(mine,personalMode?path.Name:"");
                controls.Visibility=index==0?Visibility.Collapsed:Visibility.Visible;
                refresh(true);
            };
            foreach(string name in new[]{"原预览"}.Concat(BrushPath.Bench.Select(p=>p.Name)))
            {
                int index=buttons.Count;
                var button=MakeButton("对比"+name,Label(name,13,Muted,FontWeights.Medium),
                    Transparent,Hover,Transparent,index==0?64:46,31);
                button.Click+=delegate{select(index);};
                buttons.Add(button);selector.Children.Add(button);
            }
            replay.Click+=delegate{
                showDifferences(false);
                if(pair.Visibility==Visibility.Visible)state(false);
                foreach(var item in items)
                {
                    var pattern=item.Board.Child as PatternPaper;
                    if(pattern!=null)pattern.Replay();
                    else if(item.Board.Child is BrushPaper||item.Board.Child is SwatchImage)ReplayPreview(item.Board);
                }
            };
            var choices=new WrapPanel();
            choices.Children.Add(new Border{Child=selector,Background=Subtle,CornerRadius=new CornerRadius(5),
                Padding=new Thickness(2),Margin=new Thickness(4,0,4,0)});
            if(personal.Count>0)
            {
                mine.Margin=new Thickness(8,0,0,0);
                choices.Children.Add(mine);
                var popup=new Popup{PlacementTarget=mine,Placement=PlacementMode.Bottom,
                    StaysOpen=false,VerticalOffset=5,AllowsTransparency=true};
                popup.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){popup.IsOpen=false;e.Handled=true;}};
                mine.IsVisibleChanged+=delegate{if(!mine.IsVisible)popup.IsOpen=false;};
                mine.Click+=delegate{
                    var list=new StackPanel();
                    foreach(var entry in personal)
                    {
                        int index=personalStart+list.Children.Count;
                        bool active=mode==index;
                        var text=Label(entry.Name,13,active?Accent:Ink,FontWeights.Medium);
                        text.TextTrimming=TextTrimming.CharacterEllipsis;
                        text.Margin=new Thickness(10,0,10,0);
                        var button=MakeButton("使用运笔 "+entry.Name,text,active?AccentSoft:Transparent,Hover,Transparent,double.NaN,34);
                        button.HorizontalContentAlignment=HorizontalAlignment.Left;
                        button.ToolTip=entry.Name;
                        button.Click+=delegate{popup.IsOpen=false;select(index);};
                        list.Children.Add(button);
                    }
                    var scroll=new ScrollViewer{Content=list,MaxHeight=240,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                    popup.Child=new Border{Width=205,Background=Surface,BorderBrush=Frame,BorderThickness=new Thickness(1),
                        Padding=new Thickness(5),CornerRadius=new CornerRadius(6),Child=scroll};
                    AnimatePopup(popup);
                    popup.IsOpen = true;
                    if(IsActive)((Button)list.Children[Math.Max(0,mode-personalStart)]).Focus();
                };
            }
            var bar=new StackPanel();
            bar.Children.Add(choices);bar.Children.Add(controls);
            AddAt(page,bar,1);
            AddAt(page,canvas,2);
            AddAt(page,help,3);
            brushPage.Children.Add(page);
            if(currentPage=="brushes")AnimateBody(1);
            select(0);
            if(IsActive)back.Focus();
        }

        private sealed class ComparisonImage
        {
            internal InkPlan Plan;
            internal bool Measured;
            internal BitmapSource Source;
            internal SwatchState State;
            internal int Match=-1;
        }

        private static ComparisonImage PrepareComparison(SaiProfile profile,Comparison item,BenchScene scene,CancellationToken token)
        {
            var result=new ComparisonImage();
            if(scene!=null)result.Plan=scene.Resolve(profile,item.Tool,item.Study,token,out result.Measured);
            else if(item.Study!=null)result.Match=item.Study.Index;
            else
            {
                result.Source=UserSwatch.ReadTracked(profile,item.Tool,false,out result.State);
                if(!CurrentSample(result.State))result.Match=MeasuredBrush.Match(profile,item.Tool);
                if(result.Match<0&&result.Source==null)result.Source=ParametricStroke.Render(profile,item.Tool);
            }
            return result;
        }

        private async void LoadComparison(SaiProfile profile,List<Comparison> items,BenchScene scene,Button replay,bool play,
            Action<int> loaded)
        {
            CancelCompareLoad();
            compareLoad=new CancellationTokenSource();
            var token=compareLoad.Token;
            replay.IsEnabled=false;
            // Coalesce slider changes before touching the rasterizers. Keep
            // the previous image on screen while the next frame is prepared.
            if(!play)
            {
                try { await Task.Delay(68,token); }
                catch(OperationCanceledException) { return; }
            }
            if(token.IsCancellationRequested)return;
            if(play)foreach(var item in items)item.Source.Text="载入中…";
            var jobs=items.Select(item=>Task.Run(()=>PrepareComparison(profile,item,scene,token),token)).ToArray();
            try { await Task.WhenAll(jobs); }
            catch(Exception) { /* Each failed job gets its own error card below. */ }
            if(token.IsCancellationRequested)return;
            PresentComparison(items,jobs,replay,scene,play);
            loaded(jobs.Count(job=>job.Status==TaskStatus.RanToCompletion&&job.Result.Measured));
        }

        private static void PresentComparison(List<Comparison> items,Task<ComparisonImage>[] jobs,Button replay,
            BenchScene scene,bool play)
        {
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                var board=item.Board;
                item.Diameter.Text=scene==null||scene.Size==0?item.Size:scene.Size+" px";
                if(jobs[i].Status!=TaskStatus.RanToCompletion)
                {
                    item.Source.Text="无法载入";
                    var message=Label("检查画笔素材后重试",13,Brushes.SlateGray,FontWeights.Normal);
                    message.VerticalAlignment=VerticalAlignment.Center;
                    message.HorizontalAlignment=HorizontalAlignment.Center;
                    board.Child=message;
                    continue;
                }
                var result=jobs[i].Result;
                if(result.Plan!=null)
                {
                    var paper=new PatternPaper(result.Plan,scene.Duration);
                    board.Child=paper;
                    item.Source.Text=result.Measured?(item.Study!=null?"SAI2 实测":"内置实测"):"本地模拟";
                    board.ToolTip=result.Measured?"SAI2 虚拟笔实测 · 可切换落笔前后":
                        result.Plan.Changed.Length==0?"底纸没有变化。试试「肤色」场景或换一种笔色。":null;
                }
                else if(result.Match>=0)
                {
                    board.Child=new BrushPaper(BrushStudy.All[result.Match],false,false);
                    item.Source.Text=BrushStudy.All[result.Match].HasPathTrial?(item.Study!=null?"SAI2 实测":"内置实测"):"本地模拟";
                }
                else
                {
                    var sample=new SwatchImage{Margin=new Thickness(5)};
                    board.Child=sample;
                    sample.SetSample(result.Source,result.State);
                    board.Background=sample.Paper;
                    item.Source.Text=SampleCaption(result.State);
                }
                AutomationProperties.SetName(board,item.Name+" · "+item.Source.Text);
                if(scene==null)board.ToolTip=null;
                if(play)Appear(board,150,.7);
                replay.IsEnabled=true;
            }
            if(play&&MotionEnabled&&scene!=null)
                foreach(var item in items)
                {
                    var paper=item.Board.Child as PatternPaper;
                    if(paper!=null&&paper.IsVisible)paper.Replay();
                }
        }
    }
}
