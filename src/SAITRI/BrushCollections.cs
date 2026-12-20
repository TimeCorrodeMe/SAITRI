using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private enum ShelfFilter { None, Favorites, Recent, Collection, Duplicates }
        private ShelfFilter shelfFilter;
        private string shelfName;
        private Button shelfFavorites, shelfRecent, shelfSets, shelfOrganize, shelfPrevious;
        private Popup shelfPopup;

        private FrameworkElement CollectionBar()
        {
            var row = new WrapPanel { MinHeight = 32, VerticalAlignment = VerticalAlignment.Center };
            shelfFavorites = ShelfButton("收藏画笔", 96);
            shelfRecent = ShelfButton("最近使用的画笔", 96);
            var sets = shelfSets = ShelfButton("管理画笔集", 136);
            row.SizeChanged+=delegate{
                var compact=row.ActualWidth<466;
                foreach(Button item in row.Children){
                    item.Padding=new Thickness(compact?4:9,0,compact?4:9,0);
                    item.Margin=new Thickness(0,0,compact?2:5,0);
                }
                sets.MaxWidth=compact?102:136;
            };
            shelfOrganize = ShelfButton("整理画笔", 104);
            shelfPrevious = ShelfButton("换回上一支画笔", 94);
            shelfFavorites.Click += delegate { SelectShelf(ShelfFilter.Favorites, null); };
            shelfRecent.Click += delegate { SelectShelf(ShelfFilter.Recent, null); };
            shelfSets.Click += delegate { ManageCollections(null, shelfSets); };
            shelfOrganize.Click += delegate { OpenShelfPopup(null, shelfOrganize, Organizer); };
            shelfPrevious.Click+=delegate{
                var tool=BrushShelf.Previous(galleryProfile);
                if(tool!=null&&!choosingPens)UseTool(tool);
            };
            row.Children.Add(shelfFavorites);
            row.Children.Add(shelfRecent);
            row.Children.Add(shelfPrevious);
            row.Children.Add(shelfSets);
            row.Children.Add(shelfOrganize);
            RefreshCollections();
            return row;
        }

        private static Button ShelfButton(string title, double width)
        {
            var button = MakeButton(title, null, Transparent, Hover, Transparent, double.NaN, 30);
            button.MaxWidth = width;
            button.Margin = new Thickness(0, 0, 5, 0);
            button.Padding = new Thickness(9, 0, 9, 0);
            return button;
        }

        private static void ShelfCaption(Button button, bool active, string caption, string hint, string icon)
        {
            var color = active ? Accent : Muted;
            var content = new DockPanel();
            content.Children.Add(new Border { Child=GuideIcons.Get(icon,color,16),Margin=new Thickness(0,0,6,0) });
            if (icon=="folder")
            {
                var indicator = (FrameworkElement)GuideIcons.Get("chevron-down", color, 14);
                indicator.Margin = new Thickness(5, 0, 0, 0);
                DockPanel.SetDock(indicator, Dock.Right);
                content.Children.Add(indicator);
            }
            var text = Label(caption, 12.5, color, active ? FontWeights.SemiBold : FontWeights.Medium);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(text);
            button.Content = content;
            BrushChoice(button,active);
            button.ToolTip = hint;
            AutomationProperties.SetItemStatus(button, active ? "已选择" : "");
            AutomationProperties.SetHelpText(button, hint);
        }

        private static void PreviousCaption(Button button,string name)
        {
            button.Visibility=String.IsNullOrEmpty(name)?Visibility.Collapsed:Visibility.Visible;
            if(button.Visibility==Visibility.Collapsed)return;
            var hint="换回上一支画笔 · "+name;
            ShelfCaption(button,false,"上一支",hint,"brush-return");
            AutomationProperties.SetName(button,hint);
        }

        private void RefreshCollections()
        {
            if (galleryProfile == null || shelfSets == null) return;
            int count = BrushShelf.Count(galleryProfile, activeBrushIds, false, null);
            ShelfCaption(shelfFavorites, shelfFilter == ShelfFilter.Favorites, "收藏  " + count,
                count == 0 ? "点击画笔卡片上的爱心收藏" : "筛选已收藏的画笔，再次点击取消",
                shelfFilter == ShelfFilter.Favorites ? "favorite-full" : "favorite");
            int recent = BrushShelf.Count(galleryProfile, activeBrushIds, true, null);
            ShelfCaption(shelfRecent, shelfFilter == ShelfFilter.Recent, "最近  " + recent,
                "最近选用的 " + BrushShelf.RecentLimit + " 支画笔，再次点击取消", "clock");
            var previous=BrushShelf.Previous(galleryProfile);
            PreviousCaption(shelfPrevious,previous==null?null:previous.Name);
            shelfPrevious.IsEnabled=!choosingPens;
            ShelfCaption(shelfSets, shelfFilter == ShelfFilter.Collection, shelfName ?? "画笔集",
                shelfName == null ? "新建或管理画笔集" : "当前画笔集 · " + shelfName, "folder");
            bool repeated = shelfFilter == ShelfFilter.Duplicates;
            ShelfCaption(shelfOrganize, repeated, repeated ? "重复画笔" : "整理",
                "标签、重复画笔、排序与备份", "filter");
        }

        private void ResetCollections()
        {
            if (shelfPopup != null) shelfPopup.IsOpen = false;
            shelfFilter = ShelfFilter.None;
            shelfName = null;
            shelfFavorites = shelfRecent = shelfSets = shelfOrganize = shelfPrevious = null;
        }

        private List<SaiTool> FilterCollection(List<SaiTool> input)
        {
            if (shelfFilter == ShelfFilter.None || galleryProfile == null) return input;
            if (shelfFilter == ShelfFilter.Duplicates)
                return duplicateBrushes==null ? new List<SaiTool>() : input.Where(t => duplicateBrushes.Contains(t.Id)).ToList();
            return BrushShelf.Filter(galleryProfile, input, shelfFilter == ShelfFilter.Recent, shelfName);
        }

        private void SelectShelf(ShelfFilter filter, string name)
        {
            bool clear = shelfFilter == filter && shelfName == name;
            shelfFilter = clear ? ShelfFilter.None : filter;
            shelfName = clear ? null : name;
            RefreshCollections();
            PopulateCustomCards();
            Rise(customScroll, 5, .82);
        }

        private void ManageCollections(SaiTool tool, FrameworkElement anchor)
        {
            OpenShelfPopup(tool, anchor, close => CollectionMenu(tool, close));
        }

        private void OpenShelfPopup(SaiTool tool, FrameworkElement anchor, Func<Action,FrameworkElement> build)
        {
            if (galleryProfile == null || anchor == null) return;
            if (shelfPopup != null) shelfPopup.IsOpen = false;
            // Hover actions collapse when the pointer enters the popup. Anchor to
            // the persistent card while preserving the action button's position.
            Button card;
            var origin = new Point(0, anchor.ActualHeight);
            if (tool != null && customButtons.TryGetValue(tool, out card) && anchor != card)
            {
                origin = anchor.TranslatePoint(origin, card);
                anchor = card;
            }
            var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.RelativePoint,
                StaysOpen = false, AllowsTransparency = true, HorizontalOffset = origin.X, VerticalOffset = origin.Y + 4,
                PopupAnimation = MotionEnabled ? PopupAnimation.Fade : PopupAnimation.None };
            shelfPopup = popup;
            Action close = delegate { popup.IsOpen = false; };
            DependencyPropertyChangedEventHandler hide = delegate { if (!anchor.IsVisible) close(); };
            var menu = build(close);
            KeyboardNavigation.SetTabNavigation(menu, KeyboardNavigationMode.Cycle);
            menu.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; close(); if (anchor.IsVisible) anchor.Focus(); }
            };
            popup.Child = menu;
            popup.Opened += delegate { menu.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); };
            popup.Closed += delegate {
                anchor.IsVisibleChanged -= hide;
                if (shelfPopup == popup) shelfPopup = null;
            };
            anchor.IsVisibleChanged += hide;
            AnimatePopup(popup);
            popup.IsOpen = true;
        }

        private FrameworkElement CollectionMenu(SaiTool tool, Action close)
        {
            var profile = galleryProfile;
            var body = new StackPanel();
            var header = Label(tool == null ? "我的画笔集" : "收录画笔 · " + tool.Name, 16, Ink, FontWeights.SemiBold);
            header.TextTrimming = TextTrimming.CharacterEllipsis;
            header.Margin = new Thickness(4, 0, 4, 8);
            body.Children.Add(header);
            var rows = new StackPanel();
            body.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 210, Focusable = false,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var status = Label("", 12, Muted, FontWeights.Normal);
            status.Margin = new Thickness(4, 8, 4, 2);
            status.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(status);
            Action message = delegate { status.Text = BrushShelf.Error; status.Foreground = Danger; };
            var names = BrushShelf.Names(profile);
            status.Text = tool != null ? "勾选加入画笔集，再次点击移出。" :
                shelfName != null ? "再次点击已选画笔集可取消筛选。" : "从画笔卡片添加画笔，仅保存在 SAITRI。";
            foreach (var name in names)
            {
                int members = BrushShelf.Count(profile, activeBrushIds, false, name);
                bool active = tool == null ? name == shelfName : BrushShelf.Contains(profile, name, tool.Id);
                var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                if (tool == null)
                {
                    var remove = MakeButton("删除画笔集 " + name, GuideIcons.Get("delete", Muted, 16),
                        Transparent, Hover, Transparent, 30, 30);
                    remove.ToolTip = "仅删除画笔集，保留 SAI2 画笔";
                    remove.Click += delegate {
                        var initial = row.Children.Cast<UIElement>().ToArray();
                        row.Children.Clear();
                        var cancel = ProfileButton("取消", 54, false, delegate {
                            row.Children.Clear();
                            foreach (var child in initial) row.Children.Add(child);
                            remove.Focus();
                        });
                        var confirm = ProfileButton("确认删除", 76, false, delegate {
                            if (profile != galleryProfile) { close(); return; }
                            if (!BrushShelf.Delete(profile, name)) { message(); return; }
                            close();
                            if (name == shelfName) SelectShelf(ShelfFilter.None, null);
                            else RefreshCollections();
                        });
                        ((TextBlock)confirm.Content).Foreground = Danger;
                        confirm.Margin = new Thickness(4, 0, 0, 0);
                        DockPanel.SetDock(confirm, Dock.Right);
                        DockPanel.SetDock(cancel, Dock.Right);
                        row.Children.Add(confirm);
                        row.Children.Add(cancel);
                        var target = Label(name, 12.5, Ink, FontWeights.Medium);
                        target.VerticalAlignment = VerticalAlignment.Center;
                        target.TextTrimming = TextTrimming.CharacterEllipsis;
                        row.Children.Add(target);
                        status.Text = "仅移除画笔集，保留 SAI2 画笔。";
                        cancel.Focus();
                    };
                    DockPanel.SetDock(remove, Dock.Right);
                    row.Children.Add(remove);
                }
                var content = new DockPanel();
                var count = Label(members.ToString(), 12, Muted, FontWeights.Normal);
                count.Margin = new Thickness(5, 0, 0, 0);
                DockPanel.SetDock(count, Dock.Right);
                content.Children.Add(count);
                var caption = Label(name, 13, active ? Accent : Ink, FontWeights.Medium);
                caption.TextTrimming = TextTrimming.CharacterEllipsis;
                if (active) content.Children.Add(GuideIcons.Get("save", Accent, 17));
                content.Children.Add(caption);
                var choose = MakeButton((tool == null ? "筛选画笔集 " : "切换画笔集成员 ") + name, content,
                    active ? AccentSoft : Transparent, Hover, Transparent, double.NaN, 31);
                choose.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                choose.Padding = new Thickness(6, 0, 6, 0);
                choose.ToolTip = name;
                AutomationProperties.SetItemStatus(choose, active ? "已选择" : "");
                choose.Click += delegate {
                    if (profile != galleryProfile) { close(); return; }
                    if (tool == null) { close(); SelectShelf(ShelfFilter.Collection, name); return; }
                    if (!BrushShelf.ToggleMember(profile, name, tool)) { message(); return; }
                    close();
                    if (name == shelfName) PopulateCustomCards();
                    RefreshCollections();
                };
                row.Children.Add(choose);
                rows.Children.Add(row);
            }
            var actions = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var field = CatalogTextBox("新画笔集名称", "");
            field.MaxLength = BrushShelf.NameLimit;
            Action create = delegate {
                if (profile != galleryProfile) { close(); return; }
                if (!BrushShelf.Create(profile, field.Text.Trim(), tool)) { message(); return; }
                close();
                RefreshCollections();
            };
            var add = ProfileButton(tool == null ? "新建" : "新建并加入", tool == null ? 58 : 92, true, create);
            add.Margin = new Thickness(6, 0, 0, 0);
            add.IsEnabled = false;
            DockPanel.SetDock(add, Dock.Right);
            actions.Children.Add(add);
            var placeholder = Label("新画笔集名称", 12.5, Muted, FontWeights.Normal);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(9, 0, 0, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            var input = new Grid();
            input.Children.Add(field);
            input.Children.Add(placeholder);
            var box = new Border { Child = input, BorderBrush = Frame, Background = Paper,
                CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
            FieldMotion(box, field);
            field.TextChanged += delegate {
                placeholder.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                add.IsEnabled = !String.IsNullOrWhiteSpace(field.Text);
            };
            field.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter && add.IsEnabled) { e.Handled = true; create(); }
            };
            actions.Children.Add(box);
            body.Children.Add(actions);
            return new Border { Width = 292, Padding = new Thickness(12), Child = body, CornerRadius = new CornerRadius(6),
                BorderBrush = OutlineBrush, BorderThickness = new Thickness(1), Background = Surface };
        }
    }
}
