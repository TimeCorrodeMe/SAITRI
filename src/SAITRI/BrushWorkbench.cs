using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private bool choosingPens;
        private readonly List<object> chosenPens=new List<object>();
        private Border studyTray,personalTray,brushToast;
        private Button studyChoose,personalChoose,pickOnClick,personalDensity,studyDensity;
        private readonly DispatcherTimer toastDelay=new DispatcherTimer { Interval=TimeSpan.FromSeconds(3.5) };

        private void BrushMessage(string text)
        {
            if(brushToast==null)
            {
                brushToast=new Border{Background=Ink,CornerRadius=new CornerRadius(5),
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,
                    MaxWidth=480,Padding=new Thickness(17,10,17,10),Margin=new Thickness(18,0,18,25),
                    IsHitTestVisible=false};
                Panel.SetZIndex(brushToast,20);
                brushPage.Children.Add(brushToast);
                toastDelay.Tick+=delegate{toastDelay.Stop();brushToast.Visibility=Visibility.Collapsed;};
            }
            var message=Label(text,13,Paper,FontWeights.Medium);
            message.TextWrapping=TextWrapping.Wrap;
            brushToast.Child=message;
            brushToast.Visibility=Visibility.Visible;
            Rise(brushToast,6,.5);
            toastDelay.Stop();
            toastDelay.Start();
        }

        private async void UseTool(SaiTool tool)
        {
            if(samplingBrush||BrushSwitch.Busy){BrushMessage("正在采集或切换，请稍后再试。");return;}
            var profile=galleryProfile;
            samplingBrush=true;
            string error;
            try { error=await BrushSwitch.UseAsync(profile,tool); }
            finally { samplingBrush=false; }
            if(error.Length>0){BrushMessage(error);return;}
            if(galleryProfile==profile)MarkObservedBrush(tool);
            if(!Program.IsPreview&&currentPage=="brushes"&&IsVisible&&!IsActive&&HideRequested!=null)HideRequested();
            if(brushToast!=null)brushToast.Visibility=Visibility.Collapsed;
            if(galleryProfile==profile){RefreshCollections();UpdateRecentCards();}
        }

        private void UpdateRecentCards()
        {
            if(customCards!=null&&shelfFilter==ShelfFilter.Recent&&customDetail==null&&!CompareOpen)
                PopulateCustomCards();
        }

        private void MarkObservedBrush(SaiTool tool)
        {
            if(lastObserved==tool)return;
            var previous=lastObserved;
            lastObserved=tool;
            if(choosingPens)return;
            Button card;
            if(previous!=null&&customButtons.TryGetValue(previous,out card))((BrushCardLayout)card.Content).Mark(false);
            if(tool!=null&&customButtons.TryGetValue(tool,out card))((BrushCardLayout)card.Content).Mark(true);
        }

        private static StackPanel BrushCommandLabel(string icon,string title,Brush color)
        {
            var line=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(GuideIcons.Get(icon,color,16));
            if(title.Length>0)
            {
                var label=Label(title,12.5,color,FontWeights.Medium);
                label.VerticalAlignment=VerticalAlignment.Center;
                label.Margin=new Thickness(5,0,0,0);
                line.Children.Add(label);
            }
            return line;
        }

        private Button BrushControl(string title,string icon,string label,int width,Action action)
        {
            var body=BrushCommandLabel(icon,label,Ink);
            bool bare=label.Length==0;
            var control=MakeButton(title,body,bare?Transparent:Surface,Hover,bare?Transparent:Frame,width,30);
            if(icon=="sync"||icon=="replay")ReplaySpin(control,body.Children[0]);
            control.ToolTip=title;
            control.Click+=delegate { action(); };
            control.Margin=new Thickness(7,0,0,0);
            return control;
        }

        private void RefreshBrushControls()
        {
            foreach(var button in new[]{studyChoose,personalChoose})
            {
                if(button==null)continue;
                BrushChoice(button,choosingPens);
                button.Content=BrushCommandLabel(choosingPens?"close":"compare",choosingPens?"取消":"对比",choosingPens?Accent:Ink);
                button.ToolTip=choosingPens?"取消选择  Esc":"选择 1 至 4 支画笔，按相同路径试笔";
                AutomationProperties.SetName(button,choosingPens?"取消选择画笔":"画笔对比");
                AutomationProperties.SetItemStatus(button,choosingPens?"已开启":"已关闭");
            }
            RefreshViewButtons();
            if(pickOnClick==null)return;
            bool on=preferences.PickOnClick;
            BrushChoice(pickOnClick,on);
            pickOnClick.Content=BrushCommandLabel(on?"pick-brush":"brush","点选换笔",on?Accent:Ink);
            pickOnClick.IsEnabled=!choosingPens;
            if(shelfPrevious!=null)shelfPrevious.IsEnabled=!choosingPens;
            pickOnClick.ToolTip=on?"已开启。点笔名切换 SAI2 画笔，点放大镜看详情。":"开启后，点笔名即可切换 SAI2 画笔并返回画布。";
            AutomationProperties.SetItemStatus(pickOnClick,on?"已开启":"已关闭");
        }

        private void FitPersonalCards()
        {
            if(customCards!=null)customCards.ResizeCards();
        }

        private void BuildStudyControls(Panel info)
        {
            studyDensity=GalleryViewButton();
            studyChoose=BrushControl("画笔对比","compare","对比",72,ToggleChoosing);
            info.Children.Add(studyDensity);
            info.Children.Add(studyChoose);
            studyTray=BuildTray();
            AddAt(brushList,studyTray,2);
            RefreshBrushControls();
        }

        private void BuildPersonalControls()
        {
            var stack=new StackPanel();
            var row=new DockPanel{Margin=new Thickness(0,0,17,13)};
            var right=new StackPanel{Orientation=Orientation.Horizontal};
            personalDensity=GalleryViewButton();
            pickOnClick=BrushControl("点选换笔","brush","点选换笔",101,delegate{
                preferences.PickOnClick=!preferences.PickOnClick;
                preferences.Save();
                RefreshBrushControls();
                BrushMessage(preferences.PickOnClick?"点笔名即可换笔，点放大镜查看详情。":"已恢复点击笔名查看详情。");
            });
            personalChoose=BrushControl("画笔对比","compare","对比",74,ToggleChoosing);
            right.Children.Add(personalDensity);
            right.Children.Add(pickOnClick);
            right.Children.Add(personalChoose);
            DockPanel.SetDock(right,Dock.Right);
            row.Children.Add(right);
            row.Children.Add(CollectionBar());
            stack.Children.Add(row);
            personalTray=BuildTray();
            stack.Children.Add(personalTray);
            AddAt(customList,stack,2);
            RefreshBrushControls();
            if(choosingPens&&showCustom)RefreshTray();
        }

        private static Border BuildTray()
        {
            return new Border{Background=AccentSoft,CornerRadius=new CornerRadius(4),Padding=new Thickness(12,7,8,7),
                BorderBrush=Accent,BorderThickness=new Thickness(2,0,0,0),
                Margin=new Thickness(0,0,17,11),Visibility=Visibility.Collapsed};
        }

        private void ToggleChoosing()
        {
            choosingPens=!choosingPens;
            chosenPens.Clear();
            RefreshBrushControls();
            RefreshTray();
            if(choosingPens)Rise(showCustom?personalTray:studyTray,5,.62);
        }

        private void ToggleComparedPen(object item)
        {
            if(!chosenPens.Remove(item))
            {
                if(chosenPens.Count>=4){BrushMessage("最多同时对比 4 支。点选中的画笔可以移出。");return;}
                chosenPens.Add(item);
            }
            RefreshTray();
        }

        private void RefreshTray()
        {
            var tray=showCustom?personalTray:studyTray;
            if(tray==null)return;
            tray.Visibility=choosingPens?Visibility.Visible:Visibility.Collapsed;
            var container=showCustom?(Panel)customCards:brushCards;
            if(container!=null)foreach(Button card in container.Children)
            {
                var refresh=card.GetValue(RedrawCardProperty) as Action;
                if(refresh!=null)refresh();
            }
            tray.Child=null;
            if(!choosingPens)return;
            var row=new DockPanel{MinHeight=30};
            var open=ProfileButton(chosenPens.Count==1?"单笔试验":"开始对比",83,true,delegate{
                if(showCustom)ShowBrushCompare(galleryProfile,chosenPens.Cast<SaiTool>().ToList());
                else ShowStudyCompare(chosenPens.Cast<BrushStudy>().ToList());
            });
            open.IsEnabled=chosenPens.Count>0;
            DockPanel.SetDock(open,Dock.Right);row.Children.Add(open);
            var count=Label(chosenPens.Count+" / 4",13,Accent,FontWeights.SemiBold);
            count.VerticalAlignment=VerticalAlignment.Center;
            count.Margin=new Thickness(0,0,12,0);row.Children.Add(count);
            var names=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            if(chosenPens.Count==0)names.Children.Add(Label("点选画笔，可跨分组选择",12.5,Muted,FontWeights.Normal));
            foreach(var item in chosenPens)
            {
                string name=showCustom?((SaiTool)item).Name:((BrushStudy)item).Name;
                var line=new DockPanel();
                var glyph=GuideIcons.Get("close",Muted,14);
                DockPanel.SetDock(glyph,Dock.Right);line.Children.Add(glyph);
                var label=Label(name,12,Ink,FontWeights.Medium);
                label.TextTrimming=TextTrimming.CharacterEllipsis;label.MaxWidth=74;
                label.Margin=new Thickness(0,0,3,0);line.Children.Add(label);
                var remove=MakeButton("移出对比 "+name,line,Surface,Hover,Transparent,double.NaN,26);
                remove.Margin=new Thickness(0,2,5,2);remove.Padding=new Thickness(7,0,4,0);
                remove.ToolTip=name+" · 移出对比";
                remove.Click+=delegate{ToggleComparedPen(item);};
                names.Children.Add(remove);
            }
            row.Children.Add(names);
            tray.Child=row;
        }

        // Card.Tag is reserved for deferred thumbnail loading. Keep the refresh
        // callback on the card itself so discarded search results can be collected.
        private static readonly DependencyProperty RedrawCardProperty=DependencyProperty.RegisterAttached(
            "RedrawCard",typeof(Action),typeof(StudioWindow));

        private Button CardCommand(string title,string icon,Action<Button> run)
        {
            var b=MakeButton(title,GuideIcons.Get(icon,Muted,16),Transparent,Hover,Transparent,28,28);
            b.ToolTip=title;
            if(icon=="replay")ReplaySpin(b,(UIElement)b.Content);
            b.Click+=delegate(object sender,RoutedEventArgs e){e.Handled=true;run(b);};
            return b;
        }

        private void AttachCardTools(Button card,object item)
        {
            var tool=item as SaiTool;
            var layout=(BrushCardLayout)card.Content;
            var order=Label("",12,Accent,FontWeights.SemiBold);
            order.HorizontalAlignment=HorizontalAlignment.Center;
            order.VerticalAlignment=VerticalAlignment.Center;
            var tick=new Border{Child=order,CornerRadius=new CornerRadius(3),BorderBrush=OutlineBrush,
                BorderThickness=new Thickness(1),Background=Surface,Height=22,Width=22,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                Margin=new Thickness(10,10,0,0),IsHitTestVisible=false};
            layout.Children.Add(tick);
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            Button star=null,primary=null;
            bool? favorite=null,pickMode=null;
            Action refresh=delegate{
                int index=chosenPens.IndexOf(item);
                tick.Visibility=choosingPens?Visibility.Visible:Visibility.Collapsed;
                layout.Mark(choosingPens?index>=0:tool!=null&&tool==lastObserved);
                Tint(tick,Border.BackgroundProperty,index>=0?Primary:Surface);
                Tint(tick,Border.BorderBrushProperty,index>=0?Primary:OutlineBrush);
                order.Text=index>=0?(index+1).ToString():"";
                order.Foreground=OnPrimary;
                AutomationProperties.SetItemStatus(card,index<0?"":"已选 "+(index+1));
                if(tool==null)return;
                bool saved=BrushShelf.IsFavorite(galleryProfile,tool);
                layout.PinAction(saved,!choosingPens);
                if(favorite!=saved)
                {
                    star.Content=GuideIcons.Get(saved?"favorite-full":"favorite",saved?Accent:Muted,16);
                    Tint(star,Control.BackgroundProperty,saved?AccentSoft:Transparent);
                    star.ToolTip=(saved?"取消收藏 ":"收藏 ")+tool.Name;
                    AutomationProperties.SetName(star,(string)star.ToolTip);
                    if(favorite.HasValue&&star.IsVisible)SaitriWindow.PulseFavorite(star.Content as UIElement);
                    favorite=saved;
                }
                if(pickMode!=preferences.PickOnClick)
                {
                    pickMode=preferences.PickOnClick;
                    primary.Content=GuideIcons.Get(preferences.PickOnClick?"details":"pick-brush",Accent,16);
                    primary.ToolTip=(preferences.PickOnClick?"画笔详情 ":"在 SAI2 中使用 ")+tool.Name;
                    AutomationProperties.SetName(primary,(string)primary.ToolTip);
                }
            };
            if(tool!=null)
            {
                primary=CardCommand("使用","brush",b=>{
                    if(preferences.PickOnClick)OpenCustomDetail(tool);
                    else UseTool(tool);
                });
                actions.Children.Add(primary);
                actions.Children.Add(CardCommand("加入画笔集 "+tool.Name,"folder-plus",b=>ManageCollections(tool,b)));
                star=CardCommand("收藏 "+tool.Name,"favorite",b=>{
                    if(!BrushShelf.ToggleFavorite(galleryProfile,tool)){BrushMessage(BrushShelf.Error);return;}
                    RefreshCollections();
                    if(shelfFilter==ShelfFilter.Favorites)
                    {
                        double offset=customScroll.VerticalOffset;
                        PopulateCustomCards();
                        customScroll.ScrollToVerticalOffset(offset);
                    }
                    else refresh();
                });
                layout.AttachActions(actions,star);
                card.IsKeyboardFocusWithinChanged+=delegate{refresh();};
                card.MouseEnter+=delegate{if(pickMode!=preferences.PickOnClick)refresh();};
                // Most cards are scrolled past without ever opening their menu.
                card.ContextMenuOpening+=delegate(object sender,ContextMenuEventArgs e){
                    if(card.ContextMenu!=null)return;
                    var menu=PersonalCardMenu(card,tool);
                    card.ContextMenu=menu;
                    menu.PlacementTarget=card;
                    e.Handled=true;
                    menu.IsOpen=true;
                };
            }
            card.SetValue(RedrawCardProperty,refresh);
            refresh();
        }

        private ContextMenu PersonalCardMenu(Button card,SaiTool tool)
        {
            var menu=CardCaptureMenu(tool);
            var use=new MenuItem{Header="在 SAI2 中使用"};
            use.Click+=delegate{UseTool(tool);};
            var view=new MenuItem{Header="查看画笔详情"};
            view.Click+=delegate{OpenCustomDetail(tool);};
            var collection=new MenuItem{Header="加入画笔集…"};
            collection.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>ManageCollections(tool,card)));};
            menu.Items.Insert(0,new Separator());
            menu.Items.Insert(0,collection);
            var tags=new MenuItem{Header="编辑标签…"};
            tags.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>OpenShelfPopup(tool,card,close=>EditTags(tool,close))));};
            menu.Items.Insert(0,tags);
            var editCopy=new MenuItem{Header="编辑画笔副本"};
            editCopy.Click+=delegate{OpenSaiLab(tool,null);};
            menu.Items.Insert(0,editCopy);
            var related=new MenuItem{Header="查看相似画笔"};
            related.Click+=delegate{ShowRelatedBrushes(galleryProfile,tool);};
            menu.Items.Insert(0,related);
            var workbench=new MenuItem{Header="打开试笔台"};
            workbench.Click+=delegate{ShowBrushCompare(galleryProfile,new List<SaiTool>{tool});};
            menu.Items.Insert(0,workbench);
            menu.Items.Insert(0,view);
            menu.Items.Insert(0,use);
            menu.Items.Add(new Separator());
            var maintenance=new MenuItem{Header="从 SAI2 分组移除…"};
            maintenance.Click+=delegate{OpenBrushMaintenance(galleryProfile,tool);};
            menu.Items.Add(maintenance);
            return menu;
        }
    }
}
