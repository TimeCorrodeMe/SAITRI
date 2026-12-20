using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Border builtinSwitch,personalSwitch;
        private Grid customList;
        private ScrollViewer customScroll, customDetail;
        private BrushViewport customCards;
        private readonly Dictionary<SaiTool,string> brushSearchKeys=new Dictionary<SaiTool,string>();
        private TextBlock customCount;
        private EmptyState customEmpty;
        private TextBox customSearch;
        private SaiProfile galleryProfile;
        private SaiTool customTool;
        private List<SaiTool> customResults;
        private bool showCustom;
        private int? customGroup, paintedGroup;
        private readonly Dictionary<Button,int?> customFilters=new Dictionary<Button,int?>();
        private readonly Dictionary<SaiTool,Button> customButtons=new Dictionary<SaiTool,Button>();
        private readonly Dictionary<Button,Border> customPreviews=new Dictionary<Button,Border>();
        private Button replayCustomCards;

        private Border GallerySwitch(bool personal)
        {
            var choices=new GalleryChoices(98,30);
            foreach(bool mine in new[]{true,false})
            {
                string title=mine?"我的画笔":"内置笔刷";
                var item=choices.Add(title,mine?"ink-case":"ink-library");
                item.Click+=delegate{
                    if(mine==showCustom||galleryProfile==null)return;
                    if(choosingPens)ToggleChoosing();
                    if(batchStop!=null)batchStop.Cancel();
                    ShowGallery(mine);
                    var target=(GalleryChoices)(mine?personalSwitch:builtinSwitch).Child;
                    target.ContinueFrom(choices);
                    if(mine){RefreshCollections();UpdateRecentCards();}
                    if(MotionEnabled&&!mine&&!actualBrushMode)ReplayStudies();
                    AnimateBody(mine?-1:1);
                };
            }
            choices.Select(personal?0:1);
            return choices.FrameControl();
        }

        // Rebind by profile and tool identity. A background reload must not replace
        // the built-in scratchpad or lose an ongoing drawing.
        private void RefreshCustomGallery()
        {
            if(brushPage==null)return;
            var next=GallerySource();
            if(CompareOpen)CloseBrushCompare();
            if(choosingPens&&showCustom&&galleryProfile!=next)ToggleChoosing();
            if(batchStop!=null&&next!=galleryProfile)batchStop.Cancel();
            bool different=galleryProfile==null||next==null||
                !String.Equals(next.SettingsPath,galleryProfile.SettingsPath,StringComparison.OrdinalIgnoreCase);
            bool refocus=!different&&customSearch!=null&&customSearch.IsKeyboardFocusWithin;
            int caret=refocus?customSearch.CaretIndex:0;
            string query=!different&&customSearch!=null?customSearch.Text:"";
            double offset=!different&&customScroll!=null?customScroll.VerticalOffset:0;
            var previous=different?null:customTool;
            if(different){ResetCollections();lastObserved=null;}
            if(customDetail!=null)brushPage.Children.Remove(customDetail);
            if(customList!=null)brushPage.Children.Remove(customList);
            customList=null;customDetail=null;customTool=null;customSearch=null;
            personalSwitch=null;
            customScroll=null;customCards=null;customResults=null;customCount=null;customEmpty=null;
            customButtons.Clear();customFilters.Clear();customPreviews.Clear();
            brushSearchKeys.Clear();
            ResetThumbnails();
            galleryProfile=next;
            IndexBrushes();
            builtinSwitch.Visibility=next==null?Visibility.Collapsed:Visibility.Visible;
            libraryPicker.Visibility=next==null?Visibility.Visible:Visibility.Collapsed;
            if(next!=null)
            {
                if(different||!next.Brushes.Any(t=>t.GroupId==customGroup))customGroup=null;
                BuildCustomList(query);
                customScroll.ScrollToVerticalOffset(offset);
            }
            ShowGallery(next!=null&&brushDetail==null&&(different||showCustom));
            RefreshChengmoCount();
            if(refocus&&showCustom&&IsActive){customSearch.Focus();customSearch.CaretIndex=caret;}
            if(showCustom&&previous!=null)
            {
                var updated=customResults.FirstOrDefault(t=>t.GroupId==previous.GroupId&&t.Id==previous.Id);
                if(updated!=null)OpenCustomDetail(updated);
            }
        }

        private void ShowGallery(bool personal)
        {
            if(personal&&brushDetail is ChengmoPanel)
            {
                if(((ChengmoPanel)brushDetail).Writing)return;
                CloseBrushStudy();
            }
            showCustom=personal;
            brushList.Visibility=showCustom||brushDetail!=null?Visibility.Collapsed:Visibility.Visible;
            if(customList!=null)customList.Visibility=showCustom?Visibility.Visible:Visibility.Collapsed;
        }

        private void BuildCustomList(string query)
        {
            customList=new Grid{MaxWidth=1120,Margin=new Thickness(36,23,19,0)};
            customList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            customList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            customList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            customList.RowDefinitions.Add(new RowDefinition());
            var header=new DockPanel{Margin=new Thickness(0,0,17,0)};
            var selector=personalSwitch=GallerySwitch(true);
            DockPanel.SetDock(selector,Dock.Right);header.Children.Add(selector);
            var search=new DockPanel();
            var icon=(FrameworkElement)GuideIcons.Get("search",Muted,16);
            icon.Margin=new Thickness(10,0,7,0);search.Children.Add(icon);
            var clear=MakeButton("清除画笔搜索",GuideIcons.Get("close",Muted,15),Transparent,Hover,Transparent,26,26);
            clear.Margin=new Thickness(1,0,3,0);
            DockPanel.SetDock(clear,Dock.Right);search.Children.Add(clear);
            customSearch=CatalogTextBox("搜索画笔、分组、笔尖或标签",query);
            customSearch.ToolTip="支持组合搜索，例如「铅笔 #草稿」。右键画笔可编辑标签。";
            customSearch.Padding=new Thickness(0);
            var hint=new Border{Child=Label("Ctrl+F",11,Muted,FontWeights.Medium),VerticalAlignment=VerticalAlignment.Center,
                Padding=new Thickness(5,1,5,1),Margin=new Thickness(3,0,8,0),Background=Paper,CornerRadius=new CornerRadius(3)};
            DockPanel.SetDock(hint,Dock.Right);search.Children.Add(hint);
            var placeholder=Label("搜索画笔或标签",12.5,Muted,FontWeights.Normal);
            placeholder.IsHitTestVisible=false;placeholder.VerticalAlignment=VerticalAlignment.Center;
            var text=new Grid();text.Children.Add(customSearch);text.Children.Add(placeholder);search.Children.Add(text);
            var box=GallerySearchField(search,customSearch);
            box.Width=184;box.Margin=new Thickness(0,0,12,0);
            DockPanel.SetDock(box,Dock.Right);header.Children.Add(box);
            clear.Click+=delegate{customSearch.Clear();customSearch.Focus();};
            Action updateSearch=delegate {
                bool empty=customSearch.Text.Length==0;
                hint.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=empty?Visibility.Collapsed:Visibility.Visible;
                placeholder.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            };
            updateSearch();
            customSearch.TextChanged+=delegate{updateSearch();QueueBrushSearch();};
            var caption=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            caption.Children.Add(Label("画笔库",26,Ink,FontWeights.SemiBold));
            customCount=Label("",13,Muted,FontWeights.Normal);customCount.VerticalAlignment=VerticalAlignment.Center;
            caption.Children.Add(CountTag(customCount));
            TrialHint(caption);
            header.Children.Add(caption);AddAt(customList,header,0);

            var groups=new WrapPanel();
            paintedGroup=customGroup;
            AddBrushGroup(groups,null,"全部");
            foreach(var g in galleryProfile.Groups)
                if(g.Tools.Any(t=>t.IsBrush))AddBrushGroup(groups,g.Id,g.Name);
            var filter=new ScrollViewer{Content=groups,Focusable=false,Margin=new Thickness(0,19,17,11),MaxHeight=105,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var filters=new DockPanel();
            var batch=BatchControls();
            DockPanel.SetDock(batch,Dock.Right);filters.Children.Add(batch);
            replayCustomCards=BrushAction("重播全部笔迹","replay",null);
            replayCustomCards.Margin=new Thickness(0,19,0,11);
            replayCustomCards.Click+=delegate{
                LoadVisibleSwatches();
                int visible=0;
                foreach(var item in customPreviews)
                {
                    var card=item.Key;
                    if(!card.IsVisible||!card.IsArrangeValid)continue;
                    double top=card.TranslatePoint(new Point(),customScroll).Y;
                    if(top<customScroll.ViewportHeight&&top+card.ActualHeight>0)ReplayPreview(item.Value,Math.Min(160,visible++*32));
                }
            };
            DockPanel.SetDock(replayCustomCards,Dock.Right);filters.Children.Add(replayCustomCards);
            filters.Children.Add(filter);
            AddAt(customList,filters,1);
            BuildPersonalControls();
            customScroll=new ScrollViewer{Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            customCards=new BrushViewport(this,customScroll);
            AllowCardZoom(customScroll);
            customScroll.Content=customCards;
            AddAt(customList,customScroll,3);
            customEmpty=new EmptyState();AddAt(customList,customEmpty,3);
            brushPage.Children.Add(customList);
            PopulateCustomCards();
            LoadDuplicateFilter();
        }

        private void AddBrushGroup(Panel row,int? id,string title)
        {
            var caption=Label(title,13,Muted,FontWeights.Normal);
            caption.TextTrimming=TextTrimming.CharacterEllipsis;
            var item=MakeButton("筛选画笔组 "+title,caption,Transparent,Hover,Transparent,double.NaN,30);
            item.MinWidth=42;item.MaxWidth=168;item.Padding=new Thickness(7,0,7,0);
            item.Margin=new Thickness(0,0,9,5);
            item.ToolTip=title;
            BrushTab(item,id==customGroup);
            item.Click+=delegate{if(customGroup!=id){customGroup=id;PopulateCustomCards();}};
            customFilters[item]=id;row.Children.Add(item);
        }

        private void ResetPersonalFilters()
        {
            customGroup=null;shelfFilter=ShelfFilter.None;shelfName=null;
            RefreshCollections();
            if(customSearch.Text.Length>0)customSearch.Clear();else PopulateCustomCards();
            customSearch.Focus();
        }

        private bool MatchesBrush(SaiTool tool,string[] terms)
        {
            if(customGroup.HasValue && tool.GroupId!=customGroup.Value)return false;
            if(terms.Length==0)return true;
            string key;
            if(!brushSearchKeys.TryGetValue(tool,out key))
                brushSearchKeys[tool]=key=GuideData.Normalize(String.Join(" ",tool.Name,tool.Keys,tool.Group,tool.Kind,tool.Tip,tool.Texture));
            string tags;
            tagKeys.TryGetValue(tool.Id,out tags);
            foreach(string term in terms)
            {
                if(term[0]=='#')
                {
                    if(tags==null||!tags.Contains(term+" "))return false;
                }
                else if(!key.Contains(term)&&(tags==null||!tags.Contains(term)))return false;
            }
            return true;
        }

        private void PopulateCustomCards()
        {
            UpdateBrushResults(false);
        }

        private void UpdateBrushResults(bool retainPosition)
        {
            EndCardTrial();
            searchQueued=false;
            if(paintedGroup!=customGroup)
            {
                foreach(var pair in customFilters)
                    if(pair.Value==paintedGroup||pair.Value==customGroup)BrushTab(pair.Key,pair.Value==customGroup);
                paintedGroup=customGroup;
            }
            StopScroll();
            var query=GuideData.Normalize(customSearch.Text).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            customResults=orderedBrushes.Where(t=>MatchesBrush(t,query)).ToList();
            customResults=FilterCollection(customResults);
            customCount.Text=customResults.Count+" 支";
            replayCustomCards.IsEnabled=customResults.Count>0;
            if(customResults.Count>0)customEmpty.Visibility=Visibility.Collapsed;
            else if(galleryProfile.Brushes.Count==0)
                customEmpty.Show("brush","这套配置中没有可预览的画笔","可在设置里查看当前关联的 SAI2 配置。","查看配置",ShowProfileSettings);
            else if(shelfFilter==ShelfFilter.Duplicates&&duplicateBrushes==null)
                customEmpty.Show("search","正在检查画笔","正在比较绘制参数，忽略笔径和同一支笔的链接。","取消筛选",ResetPersonalFilters);
            else if(customGroup!=null||query.Length>0)
                customEmpty.Show("search","没有匹配的画笔","清除搜索和筛选即可回到全部画笔。","清除筛选",ResetPersonalFilters);
            else if(shelfFilter==ShelfFilter.Favorites)
                customEmpty.Show("brush","还没有收藏","将指针移到画笔卡片上，点击下方的爱心即可收藏。","浏览画笔",ResetPersonalFilters);
            else if(shelfFilter==ShelfFilter.Recent)
                customEmpty.Show("brush","最近没有用过画笔","从 SAITRI 选笔后，可以在这里找回。","浏览画笔",ResetPersonalFilters);
            else if(shelfFilter==ShelfFilter.Duplicates)
                customEmpty.Show("brush","未找到重复画笔","当前配置没有符合条件的画笔。","浏览画笔",ResetPersonalFilters);
            else
                customEmpty.Show("brush","画笔集还是空的","右键画笔卡片，选择「加入画笔集」。","浏览画笔",ResetPersonalFilters);
            if(!retainPosition)customScroll.ScrollToTop();
            customCards.SetResults(customResults,!retainPosition&&!customSearch.IsKeyboardFocusWithin);
        }

        private Button BuildPersonalCard(SaiTool tool)
        {
            var image=new SwatchImage();
            var source=Label("载入中",11.5,Muted,FontWeights.Medium);
            var holder=new Border{Child=image};
            var card=PreviewCard(tool.Name,ShortcutBadge(tool.Keys),holder,PersonalCaption(tool),source);
            ((BrushCardLayout)card.Content).EnableTrial(this,tool);
            EnableBrushMove(card,tool);
            customButtons[tool]=card;
            customPreviews[card]=holder;
            card.Click+=delegate{
                if(choosingPens){ToggleComparedPen(tool);return;}
                if(preferences.PickOnClick){UseTool(tool);return;}
                if(batchStop!=null)batchStop.Cancel();
                OpenCustomDetail(tool);
            };
            AttachCardTools(card,tool);
            card.MouseEnter+=delegate{InkClock.Hover(card,(FrameworkElement)holder.Child);};
            card.Tag=new ThumbnailSlot(tool,holder,source);
            return card;
        }

        private static string ToolSize(SaiTool t)
        {
            return t.Size>0?t.Size.ToString("0.#")+" px":"尺寸未记录";
        }

        private static void ReplayPreview(Border holder,int delay=0)
        {
            var paper=holder.Child as BrushPaper;
            if(paper!=null)paper.PlayAfter(delay);
            else ((SwatchImage)holder.Child).PlayAfter(delay);
        }

        private void OpenCustomDetail(SaiTool tool,int direction=0)
        {
            if(customDetail!=null)brushPage.Children.Remove(customDetail);
            customList.Visibility=Visibility.Collapsed;
            customTool=tool;
            var content=new StackPanel{MaxWidth=1020,Margin=new Thickness(36,19,36,28)};
            var header=new DockPanel();
            var steps=new StackPanel{Orientation=Orientation.Horizontal};
            var next=BrushAction("下一支画笔","chevron-right",null);
            var prev=BrushAction("上一支画笔","chevron-left",null);
            prev.Click+=delegate{StepCustom(-1);};next.Click+=delegate{StepCustom(1);};
            steps.Children.Add(prev);
            var position=Label((customResults.IndexOf(tool)+1)+" / "+customResults.Count,12.5,Muted,FontWeights.Medium);
            position.VerticalAlignment=VerticalAlignment.Center;position.Margin=new Thickness(7,0,7,0);
            steps.Children.Add(position);steps.Children.Add(next);
            DockPanel.SetDock(steps,Dock.Right);header.Children.Add(steps);
            var use=ProfileButton("在 SAI2 中使用",118,true,delegate{UseTool(tool);});
            use.Margin=new Thickness(0,0,15,0);
            DockPanel.SetDock(use,Dock.Right);header.Children.Add(use);
            var lab=BrushControl("打开试笔台","pressure","试笔台",84,delegate{ShowBrushCompare(galleryProfile,new List<SaiTool>{tool});});
            lab.Margin=new Thickness(0,0,9,0);
            DockPanel.SetDock(lab,Dock.Right);header.Children.Add(lab);
            var edit=BrushControl("编辑画笔副本","edit","编辑",74,delegate{OpenSaiLab(tool,null);});
            edit.Margin=new Thickness(0,0,9,0);
            DockPanel.SetDock(edit,Dock.Right);header.Children.Add(edit);
            header.SizeChanged+=delegate{
                bool small=header.ActualWidth<720;
                edit.Width=small?34:74;
                edit.Content=small?(object)GuideIcons.Get("edit",Ink,16):BrushCommandLabel("edit","编辑",Ink);
            };
            var back=BrushAction("返回画笔列表","back",null);
            back.Click+=delegate{CloseCustomDetail();};
            header.Children.Add(back);
            var badge=ShortcutBadge(tool.Keys);
            badge.Margin=new Thickness(10,0,18,0);DockPanel.SetDock(badge,Dock.Right);header.Children.Add(badge);
            var title=Label(tool.Name,24,Ink,FontWeights.SemiBold);
            title.Margin=new Thickness(10,0,0,0);title.VerticalAlignment=VerticalAlignment.Center;
            title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=tool.Name;header.Children.Add(title);
            content.Children.Add(header);

            var profile=galleryProfile;
            BitmapSource photo=null;
            SwatchState photoState=SwatchState.Missing;
            BitmapSource simulated=null;
            var canvas=new SwatchImage{Margin=new Thickness(12,6,12,6)};
            bool actual=false;
            BrushStudy measured=null;
            var controls=new DockPanel{Margin=new Thickness(0,22,0,9)};
            var source=Label("载入画笔…",15,Ink,FontWeights.SemiBold);
            source.VerticalAlignment=VerticalAlignment.Center;
            var toggle=MakeButton("切换预览来源",Label("",13,Muted,FontWeights.Medium),Transparent,Hover,Transparent,101,32);
            toggle.Margin=new Thickness(0,0,8,0);
            toggle.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(toggle,Dock.Right);controls.Children.Add(toggle);
            var replay=BrushAction("重播模拟笔迹","replay",null);
            replay.Visibility=Visibility.Collapsed;
            replay.Margin=new Thickness(6,0,0,0);
            controls.Children.Add(source);controls.Children.Add(replay);
            replay.HorizontalAlignment=HorizontalAlignment.Left;
            content.Children.Add(controls);
            var board=PreviewFrame(canvas,5);
            var lens=new SampleLens(board){Height=260};
            lens.Tools.Margin=new Thickness(0,0,10,0);
            DockPanel.SetDock(lens.Tools,Dock.Right);controls.Children.Insert(1,lens.Tools);
            var outline=new Border{Child=lens,CornerRadius=new CornerRadius(6),BorderBrush=Frame,BorderThickness=new Thickness(1)};
            content.Children.Add(outline);
            var help=Label("",12,Muted,FontWeights.Normal);
            help.TextWrapping=TextWrapping.Wrap;help.Margin=new Thickness(0,10,0,0);
            content.Children.Add(help);
            Action update=delegate{
                lens.Reset();
                if(measured!=null)
                {
                    board.Child=new BrushPaper(measured,actual,false);
                    bool native=measured.HasPathTrial;
                    source.Text=native?(actual?"内置实测":"内置实测回放"):"本地模拟";
                    ((TextBlock)toggle.Content).Text=actual?"动态演示":"静态样张";
                    toggle.Visibility=Visibility.Visible;
                    replay.Visibility=actual?Visibility.Collapsed:Visibility.Visible;
                    string replayName=native?"重播实测笔迹":"重播模拟笔迹";
                    replay.ToolTip=replayName;
                    AutomationProperties.SetName(replay,replayName);
                    var pack=BrushPack.ForStudy(measured.Index);
                    help.Text="画笔参数和素材与"+(pack==BrushPack.Legacy?"旧版":"")+"「"+pack.Name+"」的「"+measured.Name+"」一致。"+
                        (native?"图为 SAI2「"+measured.TrialLabel+"」实测（"+measured.Trial.Input+"）。":"按当前配方在本地模拟，可从 SAI2 取样。");
                    return;
                }
                canvas.SetSample(actual?photo:simulated,actual?photoState:SwatchState.Missing);
                board.Background=canvas.Paper;
                toggle.Visibility=photo==null?Visibility.Collapsed:Visibility.Visible;
                source.Text=actual?SampleCaption(photoState):"参数模拟";
                replay.Visibility=Visibility.Visible;
                var action=canvas.Trial!=null?"重播实测笔迹":actual?"重播预览笔迹":"重播模拟笔迹";
                replay.ToolTip=action;
                AutomationProperties.SetName(replay,action);
                ((TextBlock)toggle.Content).Text=actual?"查看模拟":"查看原图";
                help.Text=canvas.Trial!=null?"虚拟笔在 SAI2 中试画，按实测顺序回放。":actual?SampleDescription(photoState):
                    "根据笔尖、纹理和已保存的参数估算。可从 SAI2 取样，查看这支笔的实际效果。";
            };
            replay.Click+=delegate{ReplayPreview(board);};
            toggle.Click+=async delegate{
                // Show the personal sample immediately. Its unused simulation
                // can otherwise hold up navigation while reading a linked tip.
                if(actual&&measured==null&&simulated==null)
                {
                    var current=customDetail;
                    toggle.IsEnabled=false;
                    ((TextBlock)toggle.Content).Text="生成中…";
                    try{simulated=await Task.Run(()=>ParametricStroke.Render(profile,tool));}
                    catch(Exception ex)
                    {
                        if(!UserSwatch.ImageError(ex))throw;
                        help.Text="模拟笔迹暂时不可用，仍可查看原图。";
                        toggle.Visibility=Visibility.Collapsed;
                        return;
                    }
                    if(current!=customDetail||tool!=customTool||profile!=galleryProfile)return;
                    toggle.IsEnabled=true;
                }
                actual=!actual;
                update();
                if(!actual)ReplayPreview(board);
            };
            AddCaptureActions(content,tool,help);

            var settings=SettingsSection(content,"SAI2 画笔参数");
            var fields=new Grid{Margin=new Thickness(0,13,0,13)};
            for(int i=0;i<3;i++)fields.ColumnDefinitions.Add(new ColumnDefinition());
            for(int i=0;i<2;i++)fields.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            AddToolField(fields,0,"分组",tool.Group);
            AddToolField(fields,1,"直径",ToolSize(tool));
            AddToolField(fields,2,"浓度",tool.Density+"%");
            AddToolField(fields,3,"最小直径",tool.MinSize+"%");
            AddToolField(fields,4,"笔尖",String.IsNullOrEmpty(tool.Tip)?"默认":tool.Tip);
            AddToolField(fields,5,"纹理",String.IsNullOrEmpty(tool.Texture)?"无":tool.Texture);
            settings.Children.Add(fields);
            customDetail=new ScrollViewer{Content=content,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            brushPage.Children.Add(customDetail);
            if(currentPage=="brushes")AnimateBody(direction);
            var view=customDetail;
            var ui=Dispatcher;
            // Keep the UI responsive for OneDrive-backed materials and recipes.
            // A personal test image takes precedence over a matching reference.
            Task.Run(delegate{
                photo=UserSwatch.ReadTracked(profile,tool,false,out photoState);
                int index=CurrentSample(photoState)?-1:MeasuredBrush.Match(profile,tool);
                if(index<0&&photo==null)simulated=ParametricStroke.Render(profile,tool);
                return index;
            }).ContinueWith(task=>{
                var error=task.Exception;
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(delegate{
                    if(customDetail!=view||customTool!=tool||profile!=galleryProfile)return;
                    if(error!=null&&photo==null){source.Text="预览不可用";return;}
                    if(error==null&&task.Result>=0)measured=BrushStudy.All[task.Result];
                    actual=photo!=null&&measured==null;
                    update();
                    if(error!=null)toggle.Visibility=Visibility.Collapsed;
                }));
            });
        }

        private static void AddToolField(Grid owner,int index,string label,string value)
        {
            var cell=new StackPanel{Margin=new Thickness(4,4,8,7)};
            cell.Children.Add(Label(label,12,Muted,FontWeights.Normal));
            var text=Label(value,14,Ink,FontWeights.Medium);
            text.Margin=new Thickness(0,3,0,0);text.TextTrimming=TextTrimming.CharacterEllipsis;text.ToolTip=value;
            cell.Children.Add(text);Grid.SetRow(cell,index/3);Grid.SetColumn(cell,index%3);owner.Children.Add(cell);
        }

        private void ChooseSwatch(SaiTool tool,TextBlock status)
        {
            if(samplingBrush)return;
            var dialog=new OpenFileDialog {Title="选择「"+tool.Name+"」的 SAI2 试笔图",
                Filter="试笔图 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
                CheckFileExists=true,Multiselect=false};
            var profile=galleryProfile;
            try
            {
                if(dialog.ShowDialog(this)!=true)return;
                if(profile!=galleryProfile||customTool!=tool)return;
                UserSwatch.Import(profile,tool,dialog.FileName);
                RefreshCustomGallery();
            }
            catch(Exception ex)
            {
                if(!UserSwatch.ImageError(ex))throw;
                status.Foreground=Danger;
                status.Text="未能导入。请选择 32 MB 以内的 PNG、JPG 或 BMP 图片，并检查程序目录是否可写。";
            }
        }

        private void StepCustom(int delta)
        {
            int index=customResults.IndexOf(customTool);
            OpenCustomDetail(customResults[(index+delta+customResults.Count)%customResults.Count],delta);
        }

        private void CloseCustomDetail()
        {
            var returning=customTool;
            brushPage.Children.Remove(customDetail);
            customDetail=null;customTool=null;
            customList.Visibility=Visibility.Visible;
            customCards.Reveal(returning);
            AnimateBody(-1);
        }

        private bool HandleCustomKeys(Key key,ModifierKeys mods)
        {
            if(customDetail==null)
            {
                if(key==Key.F&&mods==ModifierKeys.Control){customSearch.Focus();customSearch.SelectAll();return true;}
                if(key==Key.Escape&&mods==ModifierKeys.None&&customSearch.Text.Length!=0){customSearch.Clear();return true;}
                return false;
            }
            if(mods!=ModifierKeys.None)return false;
            if(key==Key.Escape){CloseCustomDetail();return true;}
            if(key==Key.Left||key==Key.Right){StepCustom(key==Key.Left?-1:1);return true;}
            return false;
        }
    }

    internal enum SwatchState { Missing, Current, Stale, Unverified, PanelCurrent, PanelStale, PanelUnverified }

    // Copies are kept with the portable program. Never use a tool name as a path.
    internal static class UserSwatch
    {
        private const string RecipeTag = "/tEXt/{str=SAITRI-recipe-v1}";
        private const string PanelPrefix = "sai2-panel:";

        internal static bool ImageError(Exception e)
        {
            return e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException||
                e is NotSupportedException||e is ArgumentException||e is FormatException||e is InvalidOperationException||
                e is System.Runtime.InteropServices.COMException||e is InvalidDataException;
        }

        internal static string Destination(SaiProfile profile,SaiTool tool)
        {
            return CopyPath(profile,tool,false);
        }

        private static string PanelPath(SaiProfile profile,SaiTool tool)
        {
            return Path.ChangeExtension(Destination(profile,tool),".panel.png");
        }

        private static string CopyPath(SaiProfile profile,SaiTool tool,bool legacy)
        {
            string identity=profile.SettingsPath.ToUpperInvariant()+"\n"+tool.TargetId+"\n"+tool.Kind;
            if(legacy)identity+="\n"+tool.Name;
            using(var sha=SHA256.Create())
            {
                string name=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"实测图",name+".png");
            }
        }

        internal static BitmapSource Read(SaiProfile profile,SaiTool tool,bool thumbnail)
        {
            SwatchState state;
            var bitmap=ReadSized(profile,tool,thumbnail?560:2048,out state);
            return state==SwatchState.Current||state==SwatchState.PanelCurrent?bitmap:null;
        }

        internal static BitmapSource ReadTracked(SaiProfile profile,SaiTool tool,bool thumbnail,out SwatchState state)
        {
            return ReadSized(profile,tool,thumbnail?560:2048,out state,true);
        }

        internal static BitmapSource ReadSized(SaiProfile profile,SaiTool tool,int maximum,out SwatchState state,bool withReplay=false)
        {
            string file=Destination(profile,tool);
            if(!File.Exists(file))file=CopyPath(profile,tool,true);
            var personal=ReadCopy(profile,tool,file,maximum,false,out state);
            if(state==SwatchState.Current)
            {
                // The picker, batch scan and high resolution still only need the PNG.
                if(withReplay)PersonalTrial.Attach(file,personal);
                return personal;
            }
            SwatchState panelState;
            var panel=ReadCopy(profile,tool,PanelPath(profile,tool),maximum,true,out panelState);
            if(personal!=null&&panelState!=SwatchState.PanelCurrent)return personal;
            state=panelState;
            return panel;
        }

        private static BitmapSource ReadCopy(SaiProfile profile,SaiTool tool,string file,int maximum,
            bool panel,out SwatchState state)
        {
            state=SwatchState.Missing;
            if(!File.Exists(file))return null;
            try
            {
                string captured;
                var bitmap=DecodeCore(file,maximum,false,true,panel,out captured);
                string current=String.IsNullOrEmpty(captured)?null:MeasuredBrush.PersonalSignature(profile,tool);
                if(current==null)state=panel?SwatchState.PanelUnverified:SwatchState.Unverified;
                else if(captured==current)state=panel?SwatchState.PanelCurrent:SwatchState.Current;
                else state=panel?SwatchState.PanelStale:SwatchState.Stale;
                return bitmap;
            }
            catch(Exception ex)
            {
                if(!ImageError(ex))throw;
                return null;
            }
        }

        internal static BitmapSource Decode(string file,int maxSide,bool requireBmp)
        {
            string unused;
            return DecodeCore(file,maxSide,requireBmp,false,false,out unused);
        }

        private static BitmapSource DecodeCore(string file,int maxSide,bool requireBmp,bool readRecipe,
            bool panel,out string recipe)
        {
            recipe=null;
            using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                if(stream.Length>32*1024*1024)throw new InvalidDataException();
                var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
                if(!(decoder is BmpBitmapDecoder)&&
                    (requireBmp||!(decoder is PngBitmapDecoder||decoder is JpegBitmapDecoder)))throw new InvalidDataException();
                var source=decoder.Frames[0];
                if(readRecipe&&decoder is PngBitmapDecoder)
                {
                    var metadata=source.Metadata as BitmapMetadata;
                    if(metadata!=null&&metadata.ContainsQuery(RecipeTag))
                    {
                        var stored=metadata.GetQuery(RecipeTag) as string;
                        if(stored!=null&&stored.StartsWith(PanelPrefix,StringComparison.Ordinal))
                            recipe=panel?stored.Substring(PanelPrefix.Length):null;
                        else if(!panel)recipe=stored;
                    }
                }
                int w=source.PixelWidth,h=source.PixelHeight;
                if(w<=0||h<=0||(long)w*h>36000000||Math.Max(w,h)>16384)throw new InvalidDataException();
                stream.Position=0;
                var bitmap=new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.StreamSource=stream;
                if(w>=h&&w>maxSide)bitmap.DecodePixelWidth=maxSide;
                if(w<h&&h>maxSide)bitmap.DecodePixelHeight=maxSide;
                bitmap.EndInit();bitmap.Freeze();return bitmap;
            }
        }

        internal static void Import(SaiProfile profile,SaiTool tool,string file)
        {
            ImportBitmap(profile,tool,Decode(file,2048,false));
        }

        internal static void ImportBitmap(SaiProfile profile,SaiTool tool,BitmapSource bitmap)
        {
            Save(profile,tool,bitmap,false);
        }

        internal static void ImportPanel(SaiProfile profile,SaiTool tool,BitmapSource bitmap)
        {
            Save(profile,tool,bitmap,true);
        }

        private static void Save(SaiProfile profile,SaiTool tool,BitmapSource bitmap,bool panel)
        {
            if(bitmap==null||bitmap.PixelWidth<=0||bitmap.PixelHeight<=0||
                (long)bitmap.PixelWidth*bitmap.PixelHeight>36000000||Math.Max(bitmap.PixelWidth,bitmap.PixelHeight)>16384)
                throw new InvalidDataException("试笔图尺寸过大或为空。");
            double scale=2048.0/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight);
            if(scale<1)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(scale,scale));
            var metadata=new BitmapMetadata("png");
            string recipe=MeasuredBrush.PersonalSignature(profile,tool);
            if(panel||recipe!=null)metadata.SetQuery(RecipeTag,panel?PanelPrefix+recipe:recipe);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap,null,metadata,null));
            string dest=panel?PanelPath(profile,tool):Destination(profile,tool);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(stream);
                if(File.Exists(dest))File.Replace(tmp,dest,null);
                else File.Move(tmp,dest);
                if(!panel)PersonalTrial.Invalidate(dest);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }

    // A pressure sweep drawn from imported parameters. This is deliberately
    // separate from the fixed, measured samples in the built-in collection.
    internal sealed class ParametricStroke
    {
        private const int W=BrushPath.Width,H=BrushPath.Height;
        private static readonly int[] Palette={0x286DB8,0xC24271,0x6F4DAA,0x108C82,0xE36C42,0x3B5797,0xAA5472};
        private readonly byte[] mask=new byte[W*H];
        private static int Parameter(SaiTool tool,string key,int fallback)
        {
            string text;int n;
            return tool.Parameters.TryGetValue(key,out text)&&Int32.TryParse(text,out n)?n:fallback;
        }

        private sealed class Grain
        {
            internal int Width,Height;
            internal byte[] Data;
            internal static Grain Load(string file)
            {
                if(file==null)return null;
                try
                {
                    var gray=new FormatConvertedBitmap(UserSwatch.Decode(file,512,true),PixelFormats.Gray8,null,0);
                    var pattern=new Grain{Width=gray.PixelWidth,Height=gray.PixelHeight};
                    pattern.Data=new byte[pattern.Width*pattern.Height];
                    gray.CopyPixels(pattern.Data,pattern.Width,0);
                    return pattern;
                }
                catch(Exception ex){if(!UserSwatch.ImageError(ex))throw;return null;}
            }
        }

        private void Stamp(double x,double y,double radius,bool soft,Grain stamp,double pressureAlpha=1)
        {
            double r=radius+.5;
            int x0=Math.Max(0,(int)(x-r)),x1=Math.Min(W-1,(int)(x+r));
            int y0=Math.Max(0,(int)(y-r)),y1=Math.Min(H-1,(int)(y+r));
            for(int j=y0;j<=y1;j++)
            for(int i=x0;i<=x1;i++)
            {
                double dx=i-x,dy=j-y,a;
                if(stamp!=null)
                {
                    int sx=(int)((dx/r+1)*.5*stamp.Width),sy=(int)((dy/r+1)*.5*stamp.Height);
                    if(sx<0||sy<0||sx>=stamp.Width||sy>=stamp.Height)continue;
                    a=stamp.Data[sy*stamp.Width+sx]/255.0;
                }
                else
                {
                    double square=dx*dx+dy*dy;
                    if(square>=r*r)continue;
                    double falloff=1-square/(r*r);
                    a=soft?falloff*falloff:Math.Min(1,r-Math.Sqrt(square));
                }
                int k=j*W+i;
                a*=pressureAlpha;
                if(a*255>mask[k])mask[k]=(byte)(a*255);
            }
        }

        private BitmapSource Draw(SaiProfile profile,SaiTool tool,BrushPath path=null)
        {
            int seed=0;
            foreach(char c in tool.Name)seed=(seed*31+c)%65521;
            int color=path==null?Palette[seed%Palette.Length]:0x4054A5;
            var route=path==null?SampleRoute.ForSai(tool):null;
            if(route!=null)path=route.Path;
            var grain=Grain.Load(profile.ResolveTexture(tool));
            var tip=Grain.Load(profile.ResolveTip(tool));
            bool scatter=tool.Kind=="scatter",blend=tool.Kind=="blur"||tool.Kind=="smudge";
            bool soft=blend||tool.Kind=="airbrush"||tool.Kind=="water";
            double radius=Math.Min(44,Math.Max(1.65,tool.Size*.65));
            double min=Parameter(tool,"szprsf",1)==0?1:tool.MinSize/100.0;
            var points=new List<Point>();
            if(!scatter&&tip!=null&&tip.Width==63&&tip.Height==63)
            {
                for(int i=0;i<tip.Data.Length;i++)if(tip.Data[i]<128)
                    points.Add(new Point((i/63-31)/31.0,(i%63-31)/31.0));
            }
            int spacing=Parameter(tool,"scatspc",110);
            double stride=scatter?Math.Max(6,radius*2*Math.Min(2.4,Math.Max(.25,spacing*.01))):
                points.Count>0?1.1:Math.Min(3,Math.Max(.7,radius*.095));
            int steps=Math.Max(2,(int)Math.Round(414/stride));
            double freq=1.45+(seed%4)*.31;
            double minOpacity=Parameter(tool,"dnprsf",0)==0?1:Math.Max(0,Math.Min(100,Parameter(tool,"mindens",0)))*.01;
            Action<double,double,double> dab=(x,y,p)=>{
                double r=radius*(min+(1-min)*Math.Pow(Math.Max(0,p),.68));
                if(r<.1)return;
                double alpha=path==null?1:minOpacity+(1-minOpacity)*Math.Sqrt(p);
                if(points.Count>0)
                {
                    int skip=Math.Max(1,(points.Count+95)/96);
                    for(int j=0;j<points.Count;j+=skip)
                        Stamp(x+points[j].X*r,y+points[j].Y*r,Math.Max(.88,r*.048),false,null,alpha);
                }
                else Stamp(x,y,r,soft,scatter?tip:null,alpha);
            };
            double opacity=tool.Density/100.0;
            if(soft)opacity=Math.Sqrt(opacity);
            if(path!=null&&path.Layers)
            {
                // Each lift starts a new transparent wash. Dabs within one pass
                // still use the strongest coverage, just like the single stroke.
                var layers=new byte[mask.Length];
                Action lift=()=>{
                    for(int i=0;i<mask.Length;i++)
                        if(mask[i]!=0)
                        {
                            layers[i]+=(byte)Math.Round((255-layers[i])*opacity*mask[i]/255.0);
                            mask[i]=0;
                        }
                };
                path.Trace(stride,(x,y,p)=>{lift();dab(x,y,p);},dab);
                lift();
                Array.Copy(layers,mask,layers.Length);
                opacity=1;
            }
            else if(path!=null)path.Trace(stride,dab,dab);
            else for(int i=0;i<=steps;i++)
            {
                double t=(double)i/steps;
                dab(63+t*414,H*.5+26*Math.Sin(t*freq*Math.PI+.32)+48*(.5-t),Math.Sin(t*Math.PI));
            }
            var bits=new int[W*H];
            double strength=Math.Max(0,Math.Min(100,Parameter(tool,"texval",80)))*.01;
            double texScale=100.0/Math.Max(1,Parameter(tool,"texscl",100));
            bool invert=Parameter(tool,"texinvf",0)!=0;
            var density=new double[W];
            for(int x=0;x<W;x++)
            {
                double p=Math.Sin(Math.PI*Math.Max(0,Math.Min(1,(x-63)/414.0)));
                density[x]=path!=null?opacity:opacity*(minOpacity+(1-minOpacity)*Math.Sqrt(Math.Max(0,p)));
            }
            for(int i=0;i<bits.Length;i++)
            {
                int x=i%W,y=i/W;
                if(mask[i]==0){bits[i]=0xFFFFFF;continue;}
                double a=mask[i]/255.0*density[x];
                if(grain!=null)
                {
                    int u=(int)(x*texScale)%grain.Width,v=(int)(y*texScale)%grain.Height;
                    double value=grain.Data[v*grain.Width+u]/255.0;
                    a*=1-strength*(invert?value:1-value);
                }
                int rgb=color;
                if(blend)
                {
                    double t=Math.Min(1,Math.Max(0,(x-150)/240.0));
                    rgb=Mix(rgb,0xDC6E8C,t);
                }
                bits[i]=Mix(0xFFFFFF,rgb,a);
            }
            var result=BitmapSource.Create(W,H,96,96,PixelFormats.Bgr32,null,bits,W*4);
            result.Freeze();return SampleRoute.Attach(result,route);
        }

        private static int Mix(int first,int second,double t)
        {
            int n=(int)(t*256+.5),m=256-n;
            unchecked
            {
                return ((((first&0xff00ff)*m+(second&0xff00ff)*n)>>8)&0xff00ff)
                    |((((first&0x00ff00)*m+(second&0x00ff00)*n)>>8)&0x00ff00);
            }
        }

        internal static BitmapSource Render(SaiProfile profile,SaiTool tool)
        {
            return new ParametricStroke().Draw(profile,tool);
        }

        internal static BitmapSource RenderPath(SaiProfile profile,SaiTool tool,BrushPath path)
        {
            return new ParametricStroke().Draw(profile,tool,path);
        }
    }
}
