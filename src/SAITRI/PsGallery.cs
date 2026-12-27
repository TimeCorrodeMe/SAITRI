using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private enum PsOperation { None, Read, Draw, Select }
        private sealed class PsCard
        {
            internal PsPreset Pen;
            internal readonly Grid Root=new Grid{Margin=new Thickness(0,2,16,14)};
            internal Grid Preview;
            internal BrushCardLayout Layout;
            internal Button Body, Draw, Enlarge, Favorite;
            internal StackPanel Actions;
            internal TextBlock Source;
            internal SwatchImage Sample;
            internal int Version;
        }

        private const int PsPageSize=36;
        private readonly DispatcherTimer psSearchDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(110)};
        private bool psImagesQueued;
        private readonly PsImages psThumbs=new PsImages(PsPageSize*2),psFull=new PsImages(4);
        private Grid psPage;
        private Grid psZoom;
        private TextBlock psZoomStatus,psZoomInfo;
        private Button psRoute;
        private PsPreset psZoomPen;
        private SwatchImage psLarge;
        private WrapPanel psCards;
        private ScrollViewer psScroll;
        private TextBox psQuery;
        private TextBlock psCount,psStatus,psSource,psPaging,psGroupLabel;
        private EmptyState psEmpty;
        private Button psRefresh,psBatch,psAuto,psReplay,psGroupButton,psPrev,psNext;
        private Border psTrack,psProgress,psDot;
        private FrameworkElement psPager;
        private TranslateTransform psKnob;
        private Popup psGroups;
        private readonly List<Button> psFilters=new List<Button>();
        private Dictionary<PsPreset,PsCard> psVisible=new Dictionary<PsPreset,PsCard>();
        private Dictionary<PsPreset,PsCard> psPrevious=new Dictionary<PsPreset,PsCard>();
        private List<PsPreset> psAll=new List<PsPreset>(),psResults=new List<PsPreset>();
        private HashSet<PsPreset> psMeasured=new HashSet<PsPreset>();
        private readonly Dictionary<PsPreset,string> psErrors=new Dictionary<PsPreset,string>();
        private readonly HashSet<string> psTried=new HashSet<string>();
        private Dictionary<string,PsCatalog.Tip> psTips=new Dictionary<string,PsCatalog.Tip>();
        private readonly DispatcherTimer psTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(6)};
        private CancellationTokenSource psStop;
        private PsOperation psOperation;
        private bool psActive,psConnected,psAutoEnabled,psProcess,psRescan;
        private int psFilter,psIndex,psRetries;
        private string psGroup,psLast;
        private bool PsWorking {get{return psOperation==PsOperation.Draw||psOperation==PsOperation.Select;}}
        private static string PsOptions {get{return Path.Combine(DrawingApps.DirectoryPath,"自动实测.ini");}}
        private const string PsTrialHint="在 Photoshop 临时文档中逐支试画。期间请暂停绘画，可随时停止。";

        private FrameworkElement BuildPsGallery()
        {
            var page=psPage=new Grid{Margin=new Thickness(36,23,19,0),MaxWidth=1120};
            for(int i=0;i<3;i++)page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            page.RowDefinitions.Add(new RowDefinition());
            page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var header=new DockPanel{Margin=new Thickness(0,0,16,15)};
            psBatch=ProfileButton("补齐实测",98,true,PsBatchClick);
            psBatch.Height=34;
            psBatch.ToolTip=PsTrialHint;
            DockPanel.SetDock(psBatch,Dock.Right);header.Children.Add(psBatch);
            psRefresh=BrushControl("刷新 Photoshop 画笔","sync","刷新",76,ReadPs);
            psRefresh.Height=34;psRefresh.Margin=new Thickness(9,0,9,0);
            psRefresh.ToolTip="重新读取 Photoshop 画笔  F5";
            DockPanel.SetDock(psRefresh,Dock.Right);header.Children.Add(psRefresh);
            var search=new DockPanel{Width=171,Margin=new Thickness(10,0,8,0)};
            search.Children.Add(GuideIcons.Get("search",Muted,16));
            psQuery=CatalogTextBox("搜索 Photoshop 画笔","");
            var field=new Grid();
            var hint=LabText("搜索画笔或分组",12.5,Muted);hint.IsHitTestVisible=false;hint.Margin=new Thickness(10,0,0,0);
            field.Children.Add(psQuery);field.Children.Add(hint);search.Children.Add(field);
            var frame=GallerySearchField(search,psQuery);
            DockPanel.SetDock(frame,Dock.Right);header.Children.Add(frame);
            psSearchDelay.Tick+=delegate{PsPopulate(0);};
            psQuery.TextChanged+=delegate{
                hint.Visibility=psQuery.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                psSearchDelay.Stop();
                if(psQuery.Text.Length==0||psAll.Count<=PsPageSize)PsPopulate(0);
                else psSearchDelay.Start();
            };
            var caption=new StackPanel{Orientation=Orientation.Horizontal};
            caption.Children.Add(Label("画笔库",26,Ink,FontWeights.SemiBold));
            psCount=LabText("…",12,Accent);caption.Children.Add(CountTag(psCount));
            TrialHint(caption);
            header.Children.Add(caption);page.Children.Add(header);

            var toolbar=new DockPanel{Margin=new Thickness(0,0,16,12)};
            psDensity=GalleryViewButton();
            psDensity.VerticalAlignment=VerticalAlignment.Top;
            DockPanel.SetDock(psDensity,Dock.Right);toolbar.Children.Add(psDensity);
            RefreshViewButtons();
            psReplay=BrushAction("重播可见实测","replay",null);
            psReplay.VerticalAlignment=VerticalAlignment.Top;
            psReplay.Click+=delegate{ReplayPs();};
            DockPanel.SetDock(psReplay,Dock.Right);toolbar.Children.Add(psReplay);
            var toggle=new StackPanel{Orientation=Orientation.Horizontal};
            toggle.Children.Add(LabText("自动补图",12.5,Muted));
            psKnob=new TranslateTransform();
            psTrack=new Border{Width=30,Height=18,CornerRadius=new CornerRadius(9),Margin=new Thickness(7,0,0,0),
                Child=new Border{Background=Brushes.White,Width=14,Height=14,CornerRadius=new CornerRadius(7),
                    HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(2,0,0,0),RenderTransform=psKnob}};
            toggle.Children.Add(psTrack);
            psAuto=MakeButton("自动补图",toggle,Transparent,Hover,Transparent,103,31);
            psAuto.VerticalAlignment=VerticalAlignment.Top;
            psAuto.ToolTip="开启后，在本页连接 Photoshop 时自动补齐缺少的实测图。"+PsTrialHint;
            psAuto.Click+=delegate{TogglePsAuto();};
            psAuto.Margin=new Thickness(0,0,5,0);DockPanel.SetDock(psAuto,Dock.Right);toolbar.Children.Add(psAuto);
            var groupRow=new DockPanel{Margin=new Thickness(10,0,9,0)};
            var down=GuideIcons.Get("chevron-down",Muted,14);
            DockPanel.SetDock(down,Dock.Right);groupRow.Children.Add(down);
            psGroupLabel=LabText("全部分组",13,Ink);groupRow.Children.Add(psGroupLabel);
            psGroupButton=MakeButton("选择画笔分组",groupRow,Surface,Hover,Frame,132,31);
            psGroupButton.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            psGroupButton.Click+=delegate{ShowPsGroups();};
            var choices=new WrapPanel();
            psGroupButton.Margin=new Thickness(0,0,12,0);choices.Children.Add(psGroupButton);
            var filters=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(string name in new[]{"全部","已实测","待实测"})
            {
                int index=psFilters.Count;
                var button=MakeButton("筛选"+name,LabText(name,13,Muted),Transparent,Hover,Transparent,index==0?42:56,31);
                button.Margin=new Thickness(0,0,9,0);
                button.Click+=delegate{psFilter=index;PsPopulate(0);};
                psFilters.Add(button);filters.Children.Add(button);
            }
            choices.Children.Add(filters);
            choices.Children.Add(PsShelfBar());
            toolbar.Children.Add(choices);AddAt(page,toolbar,1);

            var info=new StackPanel{Margin=new Thickness(1,0,16,9)};
            var line=new DockPanel();
            psSource=LabText("",12.5,Muted);
            psDot=new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=Muted,Margin=new Thickness(0,0,7,0)};
            line.Children.Add(psDot);line.Children.Add(psSource);
            var divider=new Border{Background=OutlineBrush,Width=1,Height=12,Margin=new Thickness(12,0,12,0)};
            line.Children.Add(divider);
            psStatus=LabText("",12.5,Muted);psStatus.TextWrapping=TextWrapping.Wrap;psStatus.MaxHeight=48;
            line.Children.Add(psStatus);info.Children.Add(line);
            psProgress=new Border{Height=3,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),
                Background=Accent,Margin=new Thickness(0,7,0,0),Width=0};
            info.Children.Add(psProgress);AddAt(page,info,2);

            psCards=new WrapPanel();
            psScroll=new ScrollViewer{Content=psCards,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            WatchGalleryScroll(psScroll,QueuePsImages);
            AllowCardZoom(psScroll);
            psScroll.ScrollChanged+=delegate{QueuePsImages();};
            psScroll.IsVisibleChanged+=delegate{if(psScroll.IsVisible)QueuePsImages();};
            psCards.SizeChanged+=delegate{FitGallery(psCards,psScroll);};
            AddAt(page,psScroll,3);
            psEmpty=new EmptyState();AddAt(page,psEmpty,3);
            var pager=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,16,9)};
            psPrev=BrushAction("上一页","chevron-left",null);psPrev.Click+=delegate{PsTurn(-1);};
            psNext=BrushAction("下一页","chevron-right",null);psNext.Click+=delegate{PsTurn(1);};
            psPaging=LabText("",12.5,Muted);psPaging.Margin=new Thickness(13,0,13,0);
            pager.Children.Add(psPrev);pager.Children.Add(psPaging);pager.Children.Add(psNext);
            psPager=pager;AddAt(page,psPager,4);
            psPager.Visibility=Visibility.Collapsed;
            try{psAutoEnabled=File.Exists(PsOptions)&&File.ReadLines(PsOptions).FirstOrDefault()=="enabled=1";}
            catch(Exception ex){if(!LabStorage.Recoverable(ex))throw;}
            ShowPsToggle(false);
            psTimer.Tick+=async delegate{
                if(!psActive||psOperation!=PsOperation.None||psZoom!=null)return;
                bool running=await Task.Run(()=>PsBridge.Running);
                if(!psActive||psOperation!=PsOperation.None||psZoom!=null)return;
                if(running!=psProcess){psRetries=0;ReadPs();}
                // Photoshop's process often appears before its COM object is ready.
                // Retry startup only, never poll the live preset list while connected.
                else if(running&&!psConnected&&psRetries<3){psRetries++;ReadPs();}
            };
            page.IsVisibleChanged+=delegate{if(page.IsVisible)PsPageShown();else PsPageHidden();};
            Closed+=delegate{PsPageHidden();};
            return page;
        }

        private static string PsGroupName(PsPreset item){return String.IsNullOrWhiteSpace(item.Group)?"未分组":item.Group;}
        private static string PsToolName(PsPreset item)
        {
            switch(item.Tool)
            {
                case "eraserTool":return "橡皮擦";
                case "smudgeTool":return "涂抹";
                case "wetBrushTool":return "混合器画笔";
                case "pencilTool":return "铅笔";
                default:return "画笔";
            }
        }
        private static string PsSize(PsPreset pen){return pen.Size>0?pen.Size.ToString("0.#")+" px":"";}
        private void ShowPsGroups()
        {
            if(psGroups!=null)psGroups.IsOpen=false;
            var popup=psGroups=new Popup{PlacementTarget=psGroupButton,Placement=PlacementMode.Bottom,
                StaysOpen=false,VerticalOffset=5,AllowsTransparency=true};
            var list=new StackPanel();
            Action<string,int> add=(group,count)=>{
                string name=group??"全部分组";
                var row=new DockPanel{Margin=new Thickness(10,0,10,0)};
                var n=LabText(count.ToString(),11.5,Muted);n.Margin=new Thickness(8,0,0,0);
                DockPanel.SetDock(n,Dock.Right);row.Children.Add(n);
                row.Children.Add(LabText(name,13,group==psGroup?Accent:Ink));
                var b=MakeButton("筛选画笔组 "+name,row,group==psGroup?AccentSoft:Transparent,Hover,Transparent,double.NaN,33);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.ToolTip=name;
                b.Click+=delegate{popup.IsOpen=false;psGroup=group;PsPopulate(0);};
                list.Children.Add(b);
            };
            add(null,psAll.Count);
            foreach(var group in psAll.GroupBy(PsGroupName))add(group.Key,group.Count());
            var scroll=new ScrollViewer{Content=list,MaxHeight=295,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var border=LabFrame(scroll,5);border.Width=258;
            popup.Child=border;
            popup.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){popup.IsOpen=false;e.Handled=true;}};
            AnimatePopup(popup);
            popup.IsOpen=true;
            if(IsActive)((Button)list.Children[0]).Focus();
        }
        private void ShowPsToggle(bool animate)
        {
            double x=psKnob.X;
            double target=psAutoEnabled?12:0;
            psKnob.X=target;
            if(animate&&MotionEnabled&&psTrack.IsVisible)Ease(psKnob,TranslateTransform.XProperty,x,target,150);
            else psKnob.BeginAnimation(TranslateTransform.XProperty,null);
            Tint(psTrack,Border.BackgroundProperty,psAutoEnabled?Primary:OutlineBrush,150);
            Tint((Border)psTrack.Child,Border.BackgroundProperty,psAutoEnabled?OnPrimary:Surface,150);
            AutomationProperties.SetItemStatus(psAuto,psAutoEnabled?"已开启":"已关闭");
        }
        private void TogglePsAuto()
        {
            try
            {
                GuideData.WriteTextAtomically(PsOptions,psAutoEnabled?"enabled=0":"enabled=1");
                psAutoEnabled=!psAutoEnabled;
                ShowPsToggle(true);
                psTried.Clear();
                if(psAutoEnabled&&psConnected)PsAutoRender();
                else PsTell(psAutoEnabled?"连接 Photoshop 后将自动在临时文档中试画。":"自动补图已关闭。");
            }
            catch(Exception ex){PsTell(ex.GetBaseException().Message,true);}
        }
        private static string PsSearchText(PsPreset p)
        {
            return GuideData.Normalize(String.Join(" ",p.Name,PsGroupName(p),PsSize(p),PsToolName(p)));
        }

        private void PsPopulate(int page)
        {
            psSearchDelay.Stop();
            var words=GuideData.Normalize(psQuery.Text).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            psShelf.Bind(psAll);
            var list=psShelfFilter==ShelfFilter.Favorites?psShelf.Favorites:
                psShelfFilter==ShelfFilter.Recent?psShelf.Recent:psAll;
            if(words.Length==0&&psGroup==null&&psFilter==0)psResults=list;
            else
            {
                psResults=new List<PsPreset>();
                foreach(var pen in list)
                {
                    if(psGroup!=null&&PsGroupName(pen)!=psGroup)continue;
                    if(psFilter!=0&&psMeasured.Contains(pen)!=(psFilter==1))continue;
                    int i=0;
                    while(i<words.Length&&pen.Search.Contains(words[i]))i++;
                    if(i==words.Length)psResults.Add(pen);
                }
            }
            PsDisplay(page);
        }

        private void PsTurn(int step)
        {
            if(psSearchDelay.IsEnabled)PsPopulate(step);
            else PsDisplay(psIndex+step);
        }

        private void PsDisplay(int page)
        {
            EndCardTrial();
            int pages=Math.Max(1,(psResults.Count+PsPageSize-1)/PsPageSize);
            psIndex=Math.Max(0,Math.Min(page,pages-1));
            psPrev.IsEnabled=psIndex>0;psNext.IsEnabled=psIndex+1<pages;
            psPaging.Text=(psIndex+1)+" / "+pages;
            psPager.Visibility=pages>1?Visibility.Visible:Visibility.Collapsed;
            psGroupLabel.Text=psGroup??"全部分组";psGroupButton.ToolTip=psGroupLabel.Text;
            psCount.Text=psResults.Count+" 支";
            for(int i=0;i<psFilters.Count;i++)BrushTab(psFilters[i],psFilter==i);
            int first=psIndex*PsPageSize,count=Math.Min(PsPageSize,psResults.Count-first);
            bool same=count==psVisible.Count&&count==psCards.Children.Count;
            for(int i=0;same&&i<count;i++)
            {
                PsCard current;
                same=psVisible.TryGetValue(psResults[first+i],out current)&&psCards.Children[i]==current.Root;
            }
            StopScroll();
            if(!same)
            {
                // Keep at most the previous page of controls. Preset object
                // identity ties the handlers to one specific catalog read.
                psCards.Children.Clear();
                var leaving=psVisible;
                psVisible=new Dictionary<PsPreset,PsCard>();
                for(int i=0;i<count;i++)
                {
                    var pen=psResults[first+i];
                    PsCard tile;
                    if(!leaving.TryGetValue(pen,out tile)&&!psPrevious.TryGetValue(pen,out tile))
                        tile=new PsCard{Pen=pen};
                    if(tile.Layout!=null)
                    {
                        tile.Layout.Mark(pen.Key==psLast);
                        PsCardInfo(tile);
                    }
                    psVisible.Add(pen,tile);
                    psCards.Children.Add(tile.Root);
                }
                psPrevious=leaving;
            }
            if(psResults.Count>0)psEmpty.Visibility=Visibility.Collapsed;
            else if(psOperation==PsOperation.Read)psEmpty.Show(null,"正在读取 Photoshop 画笔…");
            else if(psAll.Count==0)
                psEmpty.Show("brush","还没有读到画笔","在 Photoshop 中打开画笔面板，然后重新读取。","重新读取",ReadPs);
            else if(psShelfFilter==ShelfFilter.Favorites&&psShelf.Favorites.Count==0)
                psEmpty.Show("favorite","还没有收藏画笔","在画笔卡片上点爱心，常用画笔就会出现在这里。","查看全部",ResetPsFilters);
            else if(psShelfFilter==ShelfFilter.Recent&&psShelf.Recent.Count==0)
                psEmpty.Show("clock","还没有选用记录","连接 Photoshop 后，在这里选用过的画笔会按时间排列。","查看全部",ResetPsFilters);
            else if(psShelfFilter!=ShelfFilter.None)
                psEmpty.Show("search","没有匹配的画笔","可清除搜索、分组、收藏和实测筛选。","清除筛选",ResetPsFilters);
            else if(String.IsNullOrWhiteSpace(psQuery.Text)&&psGroup==null&&psFilter==2)
                psEmpty.Show("brush","现有画笔都已实测","可以回到全部画笔查看实测图。","查看全部",ResetPsFilters);
            else if(String.IsNullOrWhiteSpace(psQuery.Text)&&psGroup==null&&psFilter==1)
                psEmpty.Show("brush","还没有实测图","连接 Photoshop 后，可用「补齐实测」生成试笔图。","查看全部",ResetPsFilters);
            else psEmpty.Show("search","没有匹配的画笔","可以同时清除搜索、分组和实测筛选。","清除筛选",ResetPsFilters);
            psScroll.ScrollToTop();
            PsControls();
            QueuePsImages();
            if(!same&&!psQuery.IsKeyboardFocusWithin)RevealBrushCards(psCards,psScroll);
        }

        private void ResetPsFilters()
        {
            psFilter=0;psGroup=null;psShelfFilter=ShelfFilter.None;
            RefreshPsShelf();
            if(psQuery.Text.Length>0)psQuery.Clear();else PsPopulate(0);
            psQuery.Focus();
        }

        // The WrapPanel sizes each slot independently of its contents. Build
        // the controls and the preview together as the slot approaches the view.
        private void BuildPsCard(PsCard tile)
        {
            var pen=tile.Pen;
            var edge=tile.Root;
            tile.Preview=new Grid{Background=Subtle,ClipToBounds=true};
            var layout=tile.Layout=new BrushCardLayout(tile.Preview,null);
            var size=LabText(PsSize(pen),11.5,Muted);size.Margin=new Thickness(5,0,0,0);
            tile.Source=LabText("",11.5,Muted);
            layout.Caption(pen.Name,size,PsGroupName(pen),tile.Source);
            layout.EnableTrial(this,pen);
            tile.Body=MakeButton("选用画笔 "+pen.Name,layout,Transparent,Transparent,Transparent,double.NaN,double.NaN);
            tile.Body.BorderThickness=new Thickness(0);
            tile.Body.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            tile.Body.VerticalContentAlignment=VerticalAlignment.Stretch;
            AutomationProperties.SetAutomationId(tile.Body,"PsBrush_"+pen.Index);
            tile.Body.Click+=delegate(object sender,RoutedEventArgs e){if(e.OriginalSource==tile.Body)SelectPs(pen);};
            tile.Body.PreviewMouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(tile.Sample==null)return;
                e.Handled=true;ShowPsZoom(pen);
            };
            edge.Children.Add(tile.Body);
            var actions=tile.Actions=new StackPanel{Orientation=Orientation.Horizontal};
            tile.Draw=CardCommand("实测 "+pen.Name,"canvas-trial",b=>RenderPs(new[]{pen},false));
            actions.Children.Add(tile.Draw);
            tile.Favorite=CardCommand("收藏 "+pen.Name,"favorite",b=>TogglePsFavorite(tile));
            layout.AttachActions(actions,tile.Favorite);
            UpdatePsFavorite(tile,false);
            layout.Track(edge);
            layout.Mark(pen.Key==psLast);
            edge.MouseEnter+=delegate{InkClock.Hover(edge,tile.Sample);};
            tile.Draw.IsEnabled=psOperation==PsOperation.None&&psConnected;
        }

        private void AddPsSampleActions(PsCard tile)
        {
            var pen=tile.Pen;
            var replay=CardCommand("重播 "+pen.Name,"replay",b=>{if(tile.Sample!=null)tile.Sample.Replay();});
            tile.Enlarge=CardCommand("放大实测图 "+pen.Name,"details",b=>ShowPsZoom(pen));
            tile.Enlarge.ToolTip="放大实测图  ·  也可右键点击卡片";
            tile.Enlarge.IsEnabled=psOperation==PsOperation.None;
            tile.Actions.Children.Insert(0,tile.Enlarge);
            tile.Actions.Children.Insert(1,replay);
        }

        // Owned by the dispatcher. A slot represents the decode itself, so a
        // quick return shares even an unfinished read. Evicted work cannot
        // publish a result into a newer slot for the same preset.
        private sealed class PsImages
        {
            private readonly int capacity;
            private readonly List<object> recent=new List<object>();
            private readonly Dictionary<object,Task<BitmapSource>> images=new Dictionary<object,Task<BitmapSource>>();
            private readonly SemaphoreSlim workers=new SemaphoreSlim(2,2);
            internal PsImages(int capacity){this.capacity=capacity;}

            internal Task<BitmapSource> Get(object key,Func<BitmapSource> read)
            {
                Task<BitmapSource> task;
                if(images.TryGetValue(key,out task))recent.Remove(key);
                else if(recent.Count==capacity)Remove(recent[0]);
                recent.Add(key);
                if(task==null||task.IsFaulted)images[key]=task=Decode(read);
                return task;
            }

            private async Task<BitmapSource> Decode(Func<BitmapSource> read)
            {
                await workers.WaitAsync().ConfigureAwait(false);
                try{return await Task.Run(read).ConfigureAwait(false);}
                finally{workers.Release();}
            }

            internal void Remove(object key){if(images.Remove(key))recent.Remove(key);}
            internal void Clear(){images.Clear();recent.Clear();}
        }

        private Task<BitmapSource> LoadPsImage(PsPreset pen,int maximum)
        {
            return (maximum==480?psThumbs:psFull).Get(pen,()=>PsThumbnail(PsBridge.PreviewPath(pen),maximum));
        }

        private void PsImageSaved(PsPreset pen)
        {
            psPrevious.Remove(pen);
            psThumbs.Remove(pen);
            psFull.Remove(pen);
            psMeasured.Add(pen);
            psErrors.Remove(pen);
        }

        private void QueuePsImages()
        {
            if(!psActive||psImagesQueued)return;
            psImagesQueued=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                psImagesQueued=false;
                if(!psActive||psZoom!=null||psScroll.ViewportHeight<=0)return;
                // During a fast drag, spend at most one new card on this position.
                // Once settled the visible rows always go ahead of the adjacent rows.
                bool fast=GalleryBusy(psScroll);
                for(int pass=0;pass<(fast?1:2);pass++)
                foreach(var tile in psVisible.Values)
                {
                    if(tile.Version!=0||!tile.Root.IsArrangeValid||tile.Root.ActualHeight<=0)continue;
                    double y=tile.Root.TranslatePoint(new Point(),psScroll).Y;
                    double h=tile.Root.ActualHeight;
                    if(y>=psScroll.ViewportHeight+h||y+2*h<=0)continue;
                    if((y<psScroll.ViewportHeight&&y+h>0)!=(pass==0))continue;
                    if(tile.Layout==null)BuildPsCard(tile);
                    ShowPsImage(tile);
                    if(fast)return;
                }
            }));
        }

        private bool PsCurrent(PsCard tile,int version)
        {
            PsCard current;
            if(tile.Version!=version)return false;
            if(psActive&&psVisible.TryGetValue(tile.Pen,out current)&&tile==current)return true;
            // An unfinished card may still be retained for the return trip.
            // It will bind the finished cache entry when it is back in view.
            if(tile.Sample==null)tile.Version=0;
            return false;
        }

        private static BitmapSource PsThumbnail(string path,int maximum=480)
        {
            var source=UserSwatch.Decode(path,maximum,false);
            if(maximum==480)source=FrameStroke(source);
            var route=SampleRoute.FromFile(path);
            if(source.Format==PixelFormats.Bgr24||source.Format==PixelFormats.Bgr32)return SampleRoute.Attach(source,route,source);
            // Replay estimates travel over white paper. Flatten only the display copy.
            var pixels=InkPlan.Pixels(source);
            bool transparent=false;
            for(int i=0;i<pixels.Length;i++)
            {
                int a=(int)((uint)pixels[i]>>24);
                if(a==255)continue;
                transparent=true;
                pixels[i]=(pixels[i]&0xffffff)+(255-a)*0x010101|unchecked((int)0xff000000);
            }
            if(!transparent)return SampleRoute.Attach(source,route,source);
            var bitmap=BitmapSource.Create(source.PixelWidth,source.PixelHeight,96,96,
                PixelFormats.Bgra32,null,pixels,source.PixelWidth*4);
            bitmap.Freeze();return SampleRoute.Attach(bitmap,route,source);
        }

        // Computed Photoshop tips have no sampled bitmap. This diagram never
        // counts as a measurement and cannot be replayed as a Photoshop stroke.
        private static FrameworkElement PsTipDiagram(PsPreset pen)
        {
            var view=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            double diameter=Math.Max(34,Math.Min(74,6.5*Math.Sqrt(Math.Max(1,pen.Size))));
            double hardness=Math.Max(0,Math.Min(1,pen.Hardness*.01));
            var gradient=new RadialGradientBrush();
            gradient.GradientStops.Add(new GradientStop(Colors.Black,hardness));
            if(hardness<1)
            {
                gradient.GradientStops.Add(new GradientStop(Color.FromArgb(110,0,0,0),.48+.52*hardness));
                gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0,0,0,0),1));
            }
            var tip=new System.Windows.Shapes.Ellipse{Width=diameter,
                Height=diameter*Math.Max(.01,Math.Min(1,pen.Roundness*.01)),Fill=gradient,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-pen.Angle)};
            view.Children.Add(new Border{Height=76,Child=tip});
            var info=LabText("硬度 "+pen.Hardness.ToString("0.#")+"%",11.5,Brushes.SlateGray);
            info.HorizontalAlignment=HorizontalAlignment.Center;info.Margin=new Thickness(0,5,0,0);
            view.Children.Add(info);
            return view;
        }

        private async void ShowPsImage(PsCard tile)
        {
            int version=++tile.Version;
            var pen=tile.Pen;
            tile.Preview.Children.Clear();tile.Sample=null;
            tile.Preview.Background=Subtle;
            if(tile.Enlarge!=null)
            {
                tile.Actions.Children.RemoveRange(0,2);
                tile.Enlarge=null;
            }
            tile.Source.Foreground=Muted;
            tile.Source.Background=Subtle;
            tile.Source.Text="待实测";
            if(psMeasured.Contains(pen))
            {
                tile.Source.Text="载入中";
                try
                {
                    var image=await LoadPsImage(pen,480);
                    if(!PsCurrent(tile,version))return;
                    tile.Preview.Background=Brushes.White;
                    var swatch=tile.Sample=new SwatchImage();
                    tile.Preview.Children.Add(swatch);
                    // Missing here selects the generic white-paper replay in SwatchImage.
                    // Measured state is tracked separately by the Photoshop cache.
                    swatch.SetSample(image,SwatchState.Missing);
                    var path=PsBridge.PreviewPath(pen);
                    DetailWhenLarge(swatch,480,()=>UserSwatch.Decode(path,1024,false));
                    AddPsSampleActions(tile);
                    tile.Source.Text="实测";tile.Source.Foreground=Accent;tile.Source.Background=AccentSoft;
                    PsCardInfo(tile);
                    return;
                }
                catch(Exception ex)
                {
                    if(!PsCurrent(tile,version))return;
                    if(!LabStorage.Recoverable(ex))throw;
                    psMeasured.Remove(pen);psErrors[pen]="缓存图无法读取，请重新实测。";
                    PsControls();
                }
            }
            BitmapSource tip=null;
            PsCatalog.Tip mask;
            if(!String.IsNullOrEmpty(pen.SampleId)&&psTips.TryGetValue(pen.SampleId,out mask))
            {
                try{tip=await psThumbs.Get(mask,mask.Read);}
                catch(Exception ex){if(!UserSwatch.ImageError(ex))throw;}
                if(!PsCurrent(tile,version))return;
            }
            if(tip!=null)
            {
                var icon=new Image{Source=tip,Stretch=Stretch.Uniform,MaxHeight=80,MaxWidth=125};
                RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                tile.Preview.Background=Brushes.White;
                tile.Preview.Children.Add(icon);
                tile.Source.Text="笔尖";
            }
            else if(pen.Hardness>=0)
            {
                tile.Preview.Background=Brushes.White;
                tile.Preview.Children.Add(PsTipDiagram(pen));
                tile.Source.Text="参数图";
            }
            else
            {
                var hint=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                hint.Children.Add(GuideIcons.Get(pen.Tool=="eraserTool"?"eraser":"brush",Quiet,22));
                var text=LabText(PsToolName(pen),12,Muted);text.Margin=new Thickness(0,5,0,0);
                hint.Children.Add(text);tile.Preview.Children.Add(hint);
            }
            PsCardInfo(tile);
        }

        private void PsCardInfo(PsCard tile)
        {
            if(tile.Layout==null)return;
            var pen=tile.Pen;
            string failure;psErrors.TryGetValue(pen,out failure);
            bool measured=psMeasured.Contains(pen);
            if(!String.IsNullOrEmpty(failure))
            {
                tile.Source.Text=measured?"上次实测":"实测失败";
                tile.Source.Foreground=measured?Accent:Danger;
            }
            var detail=pen.Name+" · "+PsToolName(pen)+"\n"+PsGroupName(pen);
            if(pen.Size>0)detail+=" · "+PsSize(pen);
            if(!String.IsNullOrEmpty(failure))detail+="\n"+failure;
            else if(!measured)detail+=tile.Source.Text=="笔尖"?"\n仅显示笔尖形状，尚未实测。":
                tile.Source.Text=="参数图"?"\n按笔径、硬度与圆度绘制的示意图，尚未实测。":"\n尚未实测。";
            if(measured)detail+="\n右键放大实测图 · 模拟压力 · "+SampleRoute.TrialName(pen)+" "+PsTrialSize(pen)+" px";
            tile.Body.ToolTip=detail+(psConnected?"\n点击切换到这支画笔。":"\n打开 Photoshop 后可选用。");
            tile.Draw.ToolTip=psConnected?(measured?"重新实测 · 自动选路径":"单支实测")+" · "+PsTrialHint:"打开 Photoshop 后可实测。";
            AutomationProperties.SetItemStatus(tile.Body,tile.Source.Text);
        }

        private static int PsTrialSize(PsPreset pen)
        {
            return SampleRoute.TrialSize(pen,SampleRoute.FromFile(pen.PreviewFile));
        }

        private void ShowTrialPicker(Button anchor,PsPreset pen)
        {
            if(psStop!=null||!psConnected)return;
            var popup=new Popup{PlacementTarget=anchor,Placement=PlacementMode.Top,
                StaysOpen=false,AllowsTransparency=true,VerticalOffset=-6};
            var grid=new UniformGrid{Columns=2};
            var current=SampleRoute.FromFile(pen.PreviewFile);
            foreach(var route in SampleRoute.Routes)
            {
                var selected=route==current;
                var row=new StackPanel{Orientation=Orientation.Horizontal};
                var icon=new Canvas{Width=58,Height=26,Margin=new Thickness(0,0,7,0)};
                foreach(var line in route.Path.Strokes)
                {
                    var path=new System.Windows.Shapes.Polyline{Stroke=selected?Accent:Ink,StrokeThickness=1.45,
                        StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                    for(int i=0;i<=100;i+=5)path.Points.Add(new Point(line[i].X/9.3,line[i].Y/9.3));
                    icon.Children.Add(path);
                }
                row.Children.Add(icon);
                var label=LabText(route.Path.Name,13,selected?Accent:Ink);
                label.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(label);
                var b=MakeButton("实测路径 "+route.Path.Name,row,selected?AccentSoft:Transparent,Hover,Transparent,125,42);
                b.ToolTip=route.Path.Hint+"  "+route.Diameter+" px";
                b.Click+=delegate{
                    popup.IsOpen=false;
                    if(psZoomPen==pen)RenderPs(new[]{pen},false,route);
                };
                grid.Children.Add(b);
            }
            var content=new StackPanel();
            var caption=LabText("选择后在 PS 临时文档中实测",12,Muted);
            caption.Margin=new Thickness(10,6,0,7);content.Children.Add(caption);content.Children.Add(grid);
            popup.Child=new Border{Background=Surface,BorderBrush=Frame,BorderThickness=new Thickness(1),
                Padding=new Thickness(6),CornerRadius=new CornerRadius(7),Child=content};
            popup.KeyDown+=(s,e)=>{if(e.Key==Key.Escape){popup.IsOpen=false;anchor.Focus();e.Handled=true;}};
            RoutedEventHandler close=delegate{popup.IsOpen=false;};
            anchor.Unloaded+=close;
            popup.Closed+=delegate{anchor.Unloaded-=close;};
            AnimatePopup(popup);
            popup.IsOpen=true;
            if(IsActive)((Button)grid.Children[Math.Max(0,Array.IndexOf(SampleRoute.Routes,current))]).Focus();
        }

        private void ClosePsZoom()
        {
            if(psZoom==null)return;
            psPage.Children.Remove(psZoom);psZoom=null;psZoomPen=null;psLarge=null;psZoomStatus=psZoomInfo=null;psRoute=null;
            psScroll.Visibility=Visibility.Visible;
        }

        private void StepPsZoom(int move)
        {
            if(psZoomPen==null||psStop!=null)return;
            var pens=psResults.Where(psMeasured.Contains).ToList();
            if(pens.Count<2)return;
            ShowPsZoom(pens[(pens.IndexOf(psZoomPen)+move+pens.Count)%pens.Count]);
        }

        private void ShowPsZoom(PsPreset pen)
        {
            if(psStop!=null||!psActive)return;
            ClosePsZoom();
            psZoomPen=pen;
            var zoom=psZoom=new Grid{Background=Paper};
            Grid.SetRowSpan(zoom,5);
            KeyboardNavigation.SetTabNavigation(zoom,KeyboardNavigationMode.Cycle);
            for(int i=0;i<4;i++)zoom.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var heading=new DockPanel{Margin=new Thickness(0,0,16,19)};
            var back=BrushAction("返回 Photoshop 画笔列表","back",null);
            back.Click+=delegate{ClosePsZoom();};heading.Children.Add(back);
            var select=ProfileButton("在 PS 中使用",102,true,delegate{SelectPs(pen);});
            select.IsEnabled=psConnected;select.Margin=new Thickness(9,0,0,0);
            DockPanel.SetDock(select,Dock.Right);heading.Children.Add(select);
            var replay=BrushControl("重播实测图","replay","重播",74,delegate{if(psLarge!=null)psLarge.Replay();});
            DockPanel.SetDock(replay,Dock.Right);heading.Children.Add(replay);
            var name=LabText(pen.Name,24,Ink);name.FontWeight=FontWeights.SemiBold;name.ToolTip=pen.Name;
            name.Margin=new Thickness(11,0,9,0);heading.Children.Add(name);zoom.Children.Add(heading);
            var row=new DockPanel{Margin=new Thickness(0,0,16,11)};
            var index=psResults.Where(psMeasured.Contains).ToList();
            var controls=new StackPanel{Orientation=Orientation.Horizontal};
            var prev=BrushAction("上一张实测图","chevron-left",null);prev.Click+=delegate{StepPsZoom(-1);};
            var next=BrushAction("下一张实测图","chevron-right",null);next.Click+=delegate{StepPsZoom(1);};
            controls.Children.Add(prev);
            controls.Children.Add(LabText((index.IndexOf(pen)+1)+" / "+index.Count,12.5,Muted));
            controls.Children.Add(next);controls.Visibility=index.Count>1?Visibility.Visible:Visibility.Collapsed;
            DockPanel.SetDock(controls,Dock.Right);row.Children.Add(controls);
            var measured=CountTag(LabText("Photoshop 实测",12,Accent));measured.Margin=new Thickness(0,0,11,0);
            row.Children.Add(measured);row.Children.Add(LabText(PsGroupName(pen)+"  ·  "+PsToolName(pen),13,Muted));
            AddAt(zoom,row,1);
            var paper=PreviewFrame(psLarge=new SwatchImage(),5);
            var lens=new SampleLens(paper);
            lens.Tools.Margin=new Thickness(10,0,12,0);
            DockPanel.SetDock(lens.Tools,Dock.Right);row.Children.Insert(1,lens.Tools);
            var frame=LabFrame(lens,0);frame.Margin=new Thickness(0,0,16,15);
            zoom.SizeChanged+=delegate{
                if(zoom.ActualWidth>18)frame.Height=Math.Min((zoom.ActualWidth-18)*.4+2,Math.Max(150,zoom.ActualHeight-180));
            };
            AddAt(zoom,frame,2);
            var notes=new StackPanel{Margin=new Thickness(0,0,16,0)};
            notes.Children.Add(psZoomInfo=LabText("",13,Ink));
            psZoomStatus=LabText("重播根据实测图估算笔迹顺序。",12.5,Muted);
            psZoomStatus.Margin=new Thickness(0,7,0,0);psZoomStatus.TextWrapping=TextWrapping.Wrap;
            notes.Children.Add(psZoomStatus);
            var footer=new DockPanel();
            if(SampleRoute.CanChoose(pen))
            {
                psRoute=BrushControl("选择 Photoshop 实测路径","canvas-trial","换路径",94,()=>ShowTrialPicker(psRoute,pen));
                psRoute.ToolTip=psConnected?"选择笔迹，在 Photoshop 临时文档中重新实测。":"打开 Photoshop 后可换路径实测。";
                psRoute.IsEnabled=false;
                psRoute.Margin=new Thickness(8,0,16,0);
                DockPanel.SetDock(psRoute,Dock.Right);footer.Children.Add(psRoute);
            }
            footer.Children.Add(notes);AddAt(zoom,footer,3);
            psScroll.Visibility=Visibility.Hidden;
            psPage.Children.Add(zoom);
            if(IsActive)back.Focus();
            Rise(zoom,6,.8);
            RefreshPsZoom(zoom,pen);
        }

        private async void RefreshPsZoom(Grid zoom,PsPreset pen)
        {
            if(psRoute!=null)psRoute.IsEnabled=false;
            try
            {
                var bitmap=await LoadPsImage(pen,1024);
                if(psZoom!=zoom)return;
                psLarge.SetSample(bitmap,SwatchState.Missing);
                psZoomInfo.Text="880 × 352 px   ·   "+SampleRoute.TrialName(pen)+"   ·   试画笔径 "+PsTrialSize(pen)+" px   ·   模拟压力";
                if(psRoute!=null)psRoute.IsEnabled=psConnected&&psStop==null;
            }
            catch(Exception ex)
            {
                if(psZoom==zoom){ClosePsZoom();PsTell("无法读取实测图。"+ex.GetBaseException().Message,true);}
            }
        }

        private void ReplayPs()
        {
            int count=0;
            foreach(var tile in psVisible.Values)
            {
                if(tile.Sample==null||!tile.Body.IsVisible)continue;
                double top=tile.Body.TranslatePoint(new Point(),psScroll).Y;
                if(top<psScroll.ViewportHeight&&top+tile.Body.ActualHeight>0)tile.Sample.PlayAfter(Math.Min(180,35*count++));
            }
        }

        private bool HandlePsKeys(Key key,ModifierKeys mods)
        {
            if(psZoom!=null)
            {
                if(key==Key.Escape&&psOperation==PsOperation.Draw){PsBatchClick();return true;}
                if(key==Key.Escape){ClosePsZoom();return true;}
                if(key==Key.Left||key==Key.Right){StepPsZoom(key==Key.Left?-1:1);return true;}
                return false;
            }
            if(key==Key.F&&mods==ModifierKeys.Control){psQuery.Focus();psQuery.SelectAll();return true;}
            if(mods!=ModifierKeys.None)return false;
            if(key==Key.Escape)
            {
                if(psGroups!=null&&psGroups.IsOpen){psGroups.IsOpen=false;return true;}
                if(psOperation==PsOperation.Draw){PsBatchClick();return true;}
                if(psQuery.Text.Length>0){psQuery.Clear();return true;}
            }
            if(key==Key.F5){ReadPs();return true;}
            if(key==Key.PageDown&&psNext.IsEnabled){PsTurn(1);return true;}
            if(key==Key.PageUp&&psPrev.IsEnabled){PsTurn(-1);return true;}
            return false;
        }

        private void PsPageShown()
        {
            if(psActive||psPage==null||!psPage.IsVisible||currentPage!="psbrushes"||DrawingApps.Id!="photoshop")return;
            psActive=true;psRetries=0;psTimer.Start();
            if(psStop==null)ReadPs();else psRescan=true;
        }

        private void PsPageHidden()
        {
            psActive=psRescan=false;psTimer.Stop();psSearchDelay.Stop();
            psPrevious.Clear();
            ClosePsZoom();
            if(psGroups!=null)psGroups.IsOpen=false;
            if(psStop!=null)psStop.Cancel();
        }

        private void PsTell(string message,bool error=false)
        {
            psStatus.Text=message??"";psStatus.ToolTip=message;
            psStatus.Foreground=error?Danger:Muted;
            if(psZoomStatus!=null){psZoomStatus.Text=psStatus.Text;psZoomStatus.Foreground=psStatus.Foreground;}
        }

        private void PsControls()
        {
            bool idle=psOperation==PsOperation.None;
            bool rendering=psOperation==PsOperation.Draw;
            bool waiting=psStop!=null&&psStop.IsCancellationRequested;
            psReturn.IsEnabled=idle&&psConnected;
            if(psRoute!=null)psRoute.IsEnabled=idle&&psConnected&&psLarge.Source!=null;
            psRefresh.IsEnabled=idle;
            psAuto.IsEnabled=idle;
            psReplay.IsEnabled=psVisible.Values.Any(t=>psMeasured.Contains(t.Pen));
            psBatch.IsEnabled=!waiting&&(rendering||(idle&&psConnected&&psMeasured.Count<psAll.Count&&psResults.Any(p=>!psMeasured.Contains(p))));
            string caption=rendering?(waiting?"正在停止":"停止实测"):"补齐实测";
            if(AutomationProperties.GetName(psBatch)!=caption||psBatch.Content is TextBlock)
            {
                psBatch.Content=BrushCommandLabel(rendering?"stop":"measure-batch",caption,OnPrimary);
                AutomationProperties.SetName(psBatch,caption);
            }
            psBatch.ToolTip=rendering?"会在当前画笔完成后结束。按 Esc 也能停止。":"补齐当前筛选结果的实测图。"+PsTrialHint;
            psDot.Background=psConnected?Accent:Quiet;
            psSource.Text=psOperation==PsOperation.Read?"正在读取":(psConnected?"已连接":"离线")+"  ·  实测 "+psMeasured.Count+" / "+psAll.Count;
            foreach(var tile in psVisible.Values)
            {
                if(tile.Layout==null)continue;
                tile.Draw.IsEnabled=idle&&psConnected;
                if(tile.Enlarge!=null)tile.Enlarge.IsEnabled=idle;
            }
        }

        private CancellationTokenSource PsStart(PsOperation op)
        {
            psOperation=op;psStop=new CancellationTokenSource();
            if(op==PsOperation.Read&&psEmpty.Visibility==Visibility.Visible)
                psEmpty.Show(null,"正在读取 Photoshop 画笔…");
            PsControls();
            return psStop;
        }

        private void PsFinish(CancellationTokenSource job)
        {
            if(psStop!=job)return;
            psOperation=PsOperation.None;psStop=null;job.Dispose();
            psProgress.Width=0;
            if(!psActive)return;
            PsControls();
            if(psRescan){psRescan=false;ReadPs();}
        }

        private async void ReadPs()
        {
            if(!psActive||psStop!=null)return;
            ClosePsZoom();
            var job=PsStart(PsOperation.Read);
            bool ok=false;
            try
            {
                PsTell("正在读取 Photoshop 画笔…");
                var library=await PsBridge.ReadAsync(job.Token);
                job.Token.ThrowIfCancellationRequested();
                var list=library.Items??new List<PsPreset>();
                var images=await Task.Run(delegate{
                    var measured=PsBridge.Measured(list,job.Token);
                    foreach(var p in list)
                    {
                        job.Token.ThrowIfCancellationRequested();
                        p.Search=PsSearchText(p);
                    }
                    var tips=list.Any(p=>!measured.Contains(p)&&!String.IsNullOrEmpty(p.SampleId))?
                        PsCatalog.LoadTips(library.File):new Dictionary<string,PsCatalog.Tip>();
                    return Tuple.Create(measured,tips);
                });
                job.Token.ThrowIfCancellationRequested();
                psProcess=library.Running;psConnected=library.Online;
                psThumbs.Clear();psFull.Clear();
                psVisible.Clear();psPrevious.Clear();
                psAll=list;psMeasured=images.Item1;psTips=images.Item2;
                psShelf=new PsShelf();
                PsOrbit.Loaded=new PsOrbit(library,psTips,psShelf);
                RefreshPsShelf();
                psErrors.Clear();
                if(psGroup!=null&&!psAll.Any(p=>PsGroupName(p)==psGroup))psGroup=null;
                if(!String.IsNullOrEmpty(psShelf.Error))PsTell(psShelf.Error,true);
                else if(!String.IsNullOrWhiteSpace(library.Message))PsTell(library.Message,!psConnected&&psProcess);
                else PsTell(psConnected?"点击切换画笔，右键放大实测图。实测只用临时文档。":"打开 Photoshop 后可以选笔和实测。");
                ok=true;
            }
            catch(OperationCanceledException){}
            catch(Exception ex)
            {
                psConnected=false;
                foreach(var tile in psVisible.Values)PsCardInfo(tile);
                if(!job.IsCancellationRequested)PsTell(ex.GetBaseException().Message,true);
            }
            finally
            {
                bool display=psActive&&!job.IsCancellationRequested;
                PsFinish(job);
                if(display)
                {
                    PsPopulate(psIndex);
                    if(ok&&psConnected&&psAutoEnabled)PsAutoRender();
                }
            }
        }

        private void PsAutoRender()
        {
            var targets=psAll.Where(p=>!psMeasured.Contains(p)&&!psTried.Contains(p.Key)).ToList();
            if(targets.Count>0)RenderPs(targets,true);
            else PsTell("自动补图已开启。新画笔会在读取后自动实测。");
        }

        private void PsBatchClick()
        {
            if(psOperation==PsOperation.Draw)
            {
                psStop.Cancel();PsTell("正在停止，等待 Photoshop 关闭临时文档…");PsControls();
                return;
            }
            if(psSearchDelay.IsEnabled)PsPopulate(0);
            RenderPs(psResults.Where(p=>!psMeasured.Contains(p)).ToList(),false);
        }

        private async void SelectPs(PsPreset pen)
        {
            if(!psActive)return;
            if(psStop!=null){PsTell("请等待当前操作完成后再选笔。");return;}
            if(!psConnected){PsTell("请先打开 Photoshop，再刷新画笔。");return;}
            var job=PsStart(PsOperation.Select);
            try
            {
                PsTell("正在切换至「"+pen.Name+"」…");
                await PsBridge.SelectAsync(pen,job.Token);
                job.Token.ThrowIfCancellationRequested();
                PsSelected(pen);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){if(!job.IsCancellationRequested)PsTell(ex.GetBaseException().Message,true);}
            finally{PsFinish(job);}
        }

        private async void RenderPs(IList<PsPreset> list,bool automatic,SampleRoute route=null)
        {
            if(!psActive||psStop!=null||!psConnected||list.Count==0)return;
            var job=PsStart(PsOperation.Draw);
            var done=new HashSet<PsPreset>();
            int succeeded=0,failed=0;
            string lastError=null;
            if(automatic)foreach(var item in list)psTried.Add(item.Key);
            Action<PsProgress> update=report=>{
                if(psStop!=job||!psActive||psRescan||report==null||report.Brush==null||!done.Add(report.Brush))return;
                var pen=report.Brush;
                // The bridge reports success only after atomically publishing the PNG.
                if(report.Error==null)
                {
                    PsImageSaved(pen);succeeded++;
                }
                else
                {
                    psPrevious.Remove(pen);
                    failed++;lastError=String.IsNullOrWhiteSpace(report.Error)?"未生成实测图。":report.Error;
                    psErrors[pen]=lastError;
                }
                PsCard tile;
                if(psVisible.TryGetValue(pen,out tile)&&tile.Version!=0)ShowPsImage(tile);
                psProgress.Width=Math.Max(0,psPage.ActualWidth-18)*Math.Min(1,(double)done.Count/list.Count);
                PsTell("临时文档试画中  "+done.Count+" / "+list.Count+"  ·  "+pen.Name+"。请暂停绘画。");
                PsControls();
            };
            try
            {
                PsTell("正在 Photoshop 临时文档中试画 "+list.Count+" 支画笔，请暂停绘画。");
                var progress=new Progress<PsProgress>(p=>update(p));
                Exception failure=null;
                try{await PsBridge.RenderRouteAsync(list,progress,job.Token,route);}
                catch(Exception ex){failure=ex;}
                // A stop may follow an atomic save. Drain completed reports even
                // on cancellation instead of probing the entire directory on the UI.
                await Dispatcher.InvokeAsync(delegate{},DispatcherPriority.Background);
                job.Token.ThrowIfCancellationRequested();
                if(failure!=null)throw failure;
                PsTell("实测完成  "+succeeded+" / "+list.Count+(failed==0?"":"  ·  "+failed+" 支失败。"+lastError),failed>0);
            }
            catch(OperationCanceledException){if(psActive)PsTell("已停止实测，已生成的样张会保留。");}
            catch(Exception ex){if(psActive)PsTell(ex.GetBaseException().Message,true);}
            finally
            {
                bool display=psActive&&!psRescan;
                PsFinish(job);
                if(display&&route!=null&&psZoomPen==list[0])
                {
                    if(succeeded!=0)RefreshPsZoom(psZoom,list[0]);
                }
                else if(display&&psFilter!=0)PsPopulate(psIndex);
            }
        }
    }
}
