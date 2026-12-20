using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Grid brushPage, brushList;
        private FrameworkElement brushDetail;
        private WrapPanel brushCards;
        private ScrollViewer brushScroll;
        private readonly List<BrushPaper> swatches=new List<BrushPaper>();
        private readonly List<Button> filterButtons=new List<Button>(), modeButtons=new List<Button>();
        private GalleryChoices groupChoices,previewChoices;
        private readonly Dictionary<BrushStudy,TextBlock> brushKeyLabels=new Dictionary<BrushStudy,TextBlock>();
        private List<BrushStudy> visibleStudies;
        private BrushStudy selectedStudy;
        private BrushPaper trialPaper;
        private TextBlock brushCount;
        private Button replayBrushes;
        private Button returnCard;
        private TextBlock studyKey;
        private int brushGroup;
        private bool actualBrushMode;

        // Filter tabs leave the work surface open. Preview modes are a separate segmented control.
        private static void BrushTab(Button button,bool active)
        {
            button.Background=Transparent;
            button.BorderThickness=new Thickness(0,0,0,2);
            Tint(button,Control.BorderBrushProperty,active?Accent:Transparent);
            var label=(TextBlock)button.Content;
            Tint(label,TextBlock.ForegroundProperty,active?Accent:Muted);
            label.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetItemStatus(button,active?"已选择":"");
        }

        private static void BrushChoice(Button button,bool active)
        {
            Tint(button,Control.BackgroundProperty,active?AccentSoft:Transparent);
            Tint(button,Control.BorderBrushProperty,active?OutlineBrush:Transparent);
        }

        private static void BrushMode(Button button,bool active)
        {
            BrushChoice(button,active);
            var label=(TextBlock)button.Content;
            Tint(label,TextBlock.ForegroundProperty,active?Accent:Muted);
            label.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetItemStatus(button,active?"已选择":"");
        }

        private static Border GallerySearchField(UIElement content,TextBox input)
        {
            var field=new Border{Child=content,Height=34,VerticalAlignment=VerticalAlignment.Center,
                BorderThickness=new Thickness(1),BorderBrush=Transparent,Background=Subtle,CornerRadius=new CornerRadius(4)};
            field.MouseLeftButtonDown+=delegate{input.Focus();};
            FieldMotion(field,input);
            input.IsKeyboardFocusWithinChanged+=delegate{
                Tint(field,Border.BackgroundProperty,input.IsKeyboardFocusWithin?Surface:Subtle);
            };
            return field;
        }

        private static void TrialHint(StackPanel caption)
        {
            var hint=BrushCommandLabel("pen-contact","按住预览试画，抬笔恢复",Muted);
            hint.Margin=new Thickness(16,2,0,0);
            hint.Visibility=Visibility.Collapsed;
            caption.Children.Add(hint);
            caption.SizeChanged+=delegate{
                hint.Visibility=caption.ActualWidth>=372?Visibility.Visible:Visibility.Collapsed;
            };
        }

        private FrameworkElement BuildBrushGallery()
        {
            brushPage=new Grid{Background=Paper};
            brushList=new Grid {MaxWidth=1120,Margin=new Thickness(36,23,19,0)};
            brushPage.Children.Add(brushList);
            brushList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            brushList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            brushList.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            brushList.RowDefinitions.Add(new RowDefinition());
            var heading=new DockPanel{Margin=new Thickness(0,0,17,0)};
            previewChoices=new GalleryChoices(98,30);
            foreach(string name in new[]{"动态演示","静态样张"})
            {
                var select=previewChoices.Add(name,name=="动态演示"?"ink-play":"ink-still");
                select.Click+=delegate {
                    bool actual=name=="静态样张";
                    if(actualBrushMode!=actual)
                    {
                        actualBrushMode=actual;
                        PopulateBrushCards(false);
                    }
                    if(!actual)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(ReplayStudies));
                };
                modeButtons.Add(select);
            }
            var bar=previewChoices.FrameControl();
            DockPanel.SetDock(bar,Dock.Right);
            libraryPicker=ProfileButton("选择画笔库",92,false,ShowProfileSettings);
            DockPanel.SetDock(libraryPicker,Dock.Right);
            heading.Children.Add(libraryPicker);
            builtinSwitch=GallerySwitch(false);
            DockPanel.SetDock(builtinSwitch,Dock.Right);
            heading.Children.Add(builtinSwitch);
            var title=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            title.Children.Add(Label("内置笔刷",26,Ink,FontWeights.SemiBold));
            brushCount=Label("",13,Muted,FontWeights.Normal);
            title.Children.Add(CountTag(brushCount));
            TrialHint(title);
            heading.Children.Add(title);
            AddAt(brushList,heading,0);

            var controls=new DockPanel { Margin=new Thickness(0,10,17,10) };
            var info=new StackPanel {Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center};
            bar.ToolTip="动态演示可悬停重播，静态样张显示完整笔迹。来源见卡片。";
            var replay=BrushAction("重播全部笔迹","replay",null);
            replayBrushes=replay;
            replay.Margin=new Thickness(0,0,9,0);
            replay.ToolTip="重播全部笔迹";
            replay.Click+=delegate { ReplayStudies(); };
            info.Children.Add(replay);
            info.Children.Add(bar);
            BuildStudyControls(info);
            DockPanel.SetDock(info,Dock.Right);controls.Children.Add(info);
            groupChoices=new GalleryChoices(54,32,true);
            foreach(string name in new[]{"全部","常用","特殊"})
            {
                int group=filterButtons.Count;
                var filter=groupChoices.Add(name);
                AutomationProperties.SetName(filter,name+"画笔");
                filter.Click+=delegate {
                    if(brushGroup==group)return;
                    brushGroup=group;PopulateBrushCards(true);
                };
                filterButtons.Add(filter);
            }
            controls.Children.Add(groupChoices);
            AddAt(brushList,new StackPanel{Children={PackToolbar(),controls}},1);
            brushCards=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,16)};
            brushCards.SizeChanged+=delegate { FitBrushCards(); };
            brushScroll=new ScrollViewer {Content=brushCards,Focusable=false,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            WatchGalleryScroll(brushScroll,null);
            AllowCardZoom(brushScroll);
            AddAt(brushList,brushScroll,3);
            PopulateBrushCards(true);
            RefreshCustomGallery();
            return brushPage;
        }

        private void ReplayStudies()
        {
            int visible=0;
            foreach(var paper in swatches)
            {
                if(!paper.IsVisible)continue;
                if(paper.IsArrangeValid&&paper.ActualHeight>0)
                {
                    double top=paper.TranslatePoint(new Point(),brushScroll).Y;
                    if(top+paper.ActualHeight<=0||top>=brushScroll.ActualHeight)continue;
                }
                paper.PlayAfter(Math.Min(160,visible++*32));
            }
        }

        private void FitBrushCards()
        {
            FitGallery(brushCards,brushScroll);
        }
        private void PopulateBrushCards(bool reset)
        {
            EndCardTrial();
            brushCards.Children.Clear();
            swatches.Clear();brushKeyLabels.Clear();
            // Keep the working order independent of stable trial indices.
            visibleStudies=activePack.Order.Where(i=>brushGroup==0 || (brushGroup==2)==activePack.IsSpecial(i))
                .Select(i=>BrushStudy.All[i]).ToList();
            brushCount.Text=visibleStudies.Count+" 支";
            replayBrushes.Visibility=actualBrushMode?Visibility.Collapsed:Visibility.Visible;
            groupChoices.Select(brushGroup);
            previewChoices.Select(actualBrushMode?1:0);
            foreach(var study in visibleStudies) brushCards.Children.Add(BrushCard(study));
            returnCard=null;
            if(reset)brushScroll.ScrollToTop();
            FitBrushCards();
            RevealBrushCards(brushCards,brushScroll);
        }

        // One Loaded handler per population. Offscreen swatches stay untouched so
        // a large personal library costs the same number of clocks as a short one.
        private static void RevealBrushCards(Panel cards,ScrollViewer viewport)
        {
            if(!MotionEnabled||cards.Children.Count==0)return;
            var first=(FrameworkElement)cards.Children[0];
            if(first.IsLoaded)return;
            RoutedEventHandler reveal=null;
            reveal=delegate{
                first.Loaded-=reveal;
                if(!MotionEnabled||!first.IsVisible||!viewport.IsVisible)return;
                int visible=0;
                foreach(FrameworkElement card in cards.Children)
                {
                    double y=card.TranslatePoint(new Point(),viewport).Y;
                    if(y>=viewport.ActualHeight||visible>=15)break;
                    if(y+card.ActualHeight<=0)continue;
                    int delay=Math.Min(132,visible++*18);
                    var shift=new TranslateTransform();
                    card.RenderTransform=shift;
                    shift.BeginAnimation(TranslateTransform.YProperty,CardArrival(8,0,delay,248));
                    card.BeginAnimation(OpacityProperty,CardArrival(.46,1,delay,190));
                }
            };
            first.Loaded+=reveal;
        }

        private static DoubleAnimationUsingKeyFrames CardArrival(double from,double to,int delay,int duration)
        {
            var motion=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            motion.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if(delay>0)motion.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            motion.KeyFrames.Add(new EasingDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay+duration)),
                new CubicEase{EasingMode=EasingMode.EaseOut}));
            return motion;
        }

        private void RefreshBrushKeys()
        {
            if(studyKey!=null && selectedStudy!=null) {
                studyKey.Text=StudyKeys(selectedStudy);
                ((FrameworkElement)studyKey.Parent).Visibility=studyKey.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            }
            foreach(var pair in brushKeyLabels)
            {
                string keys=StudyKeys(pair.Key);
                pair.Value.Text=keys;
                ((FrameworkElement)pair.Value.Parent).Visibility=keys.Length==0?Visibility.Collapsed:Visibility.Visible;
            }
        }
        private static Border PreviewFrame(FrameworkElement child, double radius)
        {
            var view=new Border {Child=child,Background=Brushes.White, CornerRadius=new CornerRadius(radius)};
            view.SizeChanged+=delegate {
                view.Clip=new RectangleGeometry(new Rect(view.RenderSize),radius,radius);
            };
            return view;
        }
        private Border BrushShortcut(BrushStudy study, bool inDetail=false)
        {
            var key=ShortcutBadge(StudyKeys(study));
            if(inDetail)studyKey=(TextBlock)key.Child;
            else brushKeyLabels[study]=(TextBlock)key.Child;
            return key;
        }
        private static Border ShortcutBadge(string keys)
        {
            var label=Label(keys,12,Muted,FontWeights.SemiBold);
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.VerticalAlignment=VerticalAlignment.Center;
            label.HorizontalAlignment=HorizontalAlignment.Center;
            return new Border{Child=label,Padding=new Thickness(6,0,6,0),Height=23,MinWidth=25,MaxWidth=102,
                CornerRadius=new CornerRadius(3),Background=Subtle,Margin=new Thickness(6,0,0,0),
                Visibility=keys.Length==0?Visibility.Collapsed:Visibility.Visible};
        }
        private Button BrushCard(BrushStudy study)
        {
            var drawing=new BrushPaper(study,actualBrushMode,false);
            swatches.Add(drawing);
            string summary=actualBrushMode?"试笔尺寸  "+study.Size:study.Character;
            if(actualBrushMode&&study.HasPathTrial)summary=study.TrialLabel+"  ·  "+study.Trial.Input;
            var source=Label(study.HasPathTrial?"SAI2 实测":"本地模拟",11,study.HasPathTrial?Accent:Muted,FontWeights.Medium);
            source.Background=study.HasPathTrial?AccentSoft:Subtle;
            var button=PreviewCard(study.Name,BrushShortcut(study),drawing,summary,source);
            var layout=(BrushCardLayout)button.Content;
            var pad=layout.EnableTrial(this,study);
            if(!actualBrushMode)
            {
                layout.EnableReplay(study.Name,drawing);
                pad.MouseEnter+=delegate{InkClock.Hover(pad,drawing);};
            }
            AttachCardTools(button,study);
            button.Click+=delegate{
                if(choosingPens){ToggleComparedPen(study);return;}
                returnCard=button; OpenBrushStudy(study);
            };
            AutomationProperties.SetHelpText(button,source.Text+"。"+study.Character+"。按住预览试画，点笔名查看详情。");
            return button;
        }
        // Keep selection on the outside of the paper. A white or translucent source must
        // look exactly the same in both themes, including while a replay is in progress.
        private sealed partial class BrushCardLayout : Grid
        {
            private const int CaptionHeight=62;
            internal const int ExtraHeight=CaptionHeight+24;
            private readonly Border mat,keys,sheet;
            private readonly Grid corners;
            private readonly TranslateTransform lift=new TranslateTransform();
            private bool selected,over,focused,marked;
            private Grid rail;
            private DockPanel name,line;
            private TextBlock summary;
            private FrameworkElement actions;
            private Button pin;
            private bool pinned,showingActions;

            internal BrushCardLayout(FrameworkElement drawing,Border shortcut)
            {
                keys=shortcut;
                RowDefinitions.Add(new RowDefinition());
                RowDefinitions.Add(new RowDefinition{Height=new GridLength(CaptionHeight)});
                mat=new Border{CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1),
                    BorderBrush=Frame,Background=Surface};
                SetRowSpan(mat,2);
                Children.Add(mat);
                sheet=PreviewFrame(drawing,7);
                sheet.Margin=new Thickness(5,5,5,0);
                Children.Add(sheet);
                corners=new Grid{IsHitTestVisible=false,Opacity=0,SnapsToDevicePixels=true};
                SetRowSpan(corners,2);
                corners.Children.Add(new Border{CornerRadius=new CornerRadius(11),BorderBrush=Accent,BorderThickness=new Thickness(1.5)});
                Children.Add(corners);
            }

            internal void Caption(string title,FrameworkElement metric,string description,TextBlock source)
            {
                var footer=new Grid{Margin=new Thickness(13,4,11,3)};
                footer.RowDefinitions.Add(new RowDefinition{Height=new GridLength(27)});
                footer.RowDefinitions.Add(new RowDefinition());
                name=new DockPanel();
                DockPanel.SetDock(metric,Dock.Right);
                name.Children.Add(metric);
                var caption=LabText(title,14.5,Ink);
                caption.FontWeight=FontWeights.SemiBold;
                caption.ToolTip=title;
                name.Children.Add(caption);
                footer.Children.Add(name);
                line=new DockPanel();
                if(source!=null)
                {
                    source.Padding=new Thickness(6,2,6,2);
                    source.VerticalAlignment=VerticalAlignment.Center;
                    source.FontSize=11;
                    source.Margin=new Thickness(0,0,8,0);
                    source.SizeChanged+=delegate {source.Clip=new RectangleGeometry(new Rect(source.RenderSize),4,4);};
                    line.Children.Add(source);
                }
                rail=new Grid();
                summary=LabText(description,12,Muted);
                summary.ToolTip=description;
                rail.Children.Add(summary);
                line.Children.Add(rail);
                AddAt(footer,line,1);
                AddAt(this,footer,1);
            }

            internal CardTrial EnableTrial(StudioWindow owner,object brush)
            {
                var pad=new CardTrial(owner,this,brush){Margin=sheet.Margin};
                // Temporary paper also covers the comparison number.
                SetZIndex(pad,1);
                Children.Add(pad);
                return pad;
            }

            // Keep tools inside a fixed caption rail. Opacity preserves their keyboard
            // order, and disabling pointer hits routes an idle click to the card.
            internal void AttachActions(FrameworkElement tools,Button favorite=null)
            {
                actions=tools;
                tools.Opacity=0;
                tools.IsHitTestVisible=false;
                tools.HorizontalAlignment=HorizontalAlignment.Right;
                tools.VerticalAlignment=VerticalAlignment.Center;
                tools.RenderTransform=new TranslateTransform();
                rail.Children.Add(tools);
                if(favorite==null)return;
                pin=favorite;
                pin.HorizontalAlignment=HorizontalAlignment.Right;
                pin.Opacity=0;pin.IsHitTestVisible=false;
                tools.Margin=new Thickness(0,0,28,0);
                rail.Children.Add(pin);
            }

            internal void Describe(string text)
            {
                summary.Text=text;
                summary.ToolTip=text;
            }

            internal void PinAction(bool saved,bool enabled)
            {
                pinned=saved&&enabled;
                pin.Visibility=actions.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
                summary.Margin=new Thickness(0,0,pinned?30:0,0);
                ShowActions(0);
                pin.IsHitTestVisible=showingActions||pinned;
                FadeTo(pin,pin.IsHitTestVisible?1:0,0);
            }

            private void ShowActions(int ms)
            {
                if(actions==null)return;
                bool reveal=(over||focused)&&actions.Visibility==Visibility.Visible;
                if(showingActions==reveal)return;
                showingActions=reveal;
                actions.IsHitTestVisible=reveal;
                if(pin!=null&&!pinned)
                {
                    pin.IsHitTestVisible=reveal;
                    FadeTo(pin,reveal?1:0,ms);
                }
                FadeTo(actions,reveal?1:0,ms);
                FadeTo(summary,reveal?0:1,ms==0?0:90);
                var motion=(TranslateTransform)actions.RenderTransform;
                double from=motion.X;
                motion.X=reveal?0:5;
                if(ms>0&&MotionEnabled)Ease(motion,TranslateTransform.XProperty,reveal&&from==0?5:from,motion.X,ms);
                else motion.BeginAnimation(TranslateTransform.XProperty,null);
            }

            internal void Track(FrameworkElement host)
            {
                // The hit target stays still even when the pointer rests on its bottom edge.
                RenderTransform=lift;
                host.MouseEnter+=delegate{SetHover(true);};
                host.MouseLeave+=delegate{SetHover(false);};
                host.IsKeyboardFocusWithinChanged+=delegate{focused=host.IsKeyboardFocusWithin;Refresh();};
            }

            private void SetHover(bool value)
            {
                over=value;
                // A stationary pointer can cross many cards during inertial scroll.
                var studio=Window.GetWindow(this) as StudioWindow;
                bool animate=MotionEnabled&&IsVisible&&(studio==null||!studio.IsScrolling);
                Refresh(animate?135:0);
                if(tracing)return;
                Lift(animate);
            }

            private void Lift(bool animate)
            {
                double y=lift.Y;
                double target=over&&animate?-2:0;
                lift.Y=target;
                if(!animate||Math.Abs(y-target)<.01)lift.BeginAnimation(TranslateTransform.YProperty,null);
                else Ease(lift,TranslateTransform.YProperty,y,target,over?175:225);
            }

            internal void Mark(bool value)
            {
                if(value==selected)return;
                selected=value;
                Refresh();
            }

            private void Refresh(int ms=135)
            {
                bool active=selected||focused;
                ShowActions(ms);
                Tint(mat,Border.BorderBrushProperty,focused?FocusRing:selected?Halo:over?accentEdge:Frame,ms);
                if(marked!=active)
                {
                    marked=active;
                    FadeTo(corners,active?1:0,active?155:105);
                    if(active&&MotionEnabled&&IsVisible)
                    {
                        var scale=new ScaleTransform();
                        corners.RenderTransformOrigin=new Point(.5,.5);
                        corners.RenderTransform=scale;
                        Ease(scale,ScaleTransform.ScaleXProperty,.97,1,195);
                        Ease(scale,ScaleTransform.ScaleYProperty,.95,1,195);
                    }
                }
                if(keys==null)return;
                Tint(keys,Border.BackgroundProperty,active?Accent:over?AccentSoft:Subtle,ms);
                Tint((TextBlock)keys.Child,TextBlock.ForegroundProperty,active?OnAccent:over?Accent:Muted,ms);
            }
        }

        private static Button PreviewCard(string title, Border keys, FrameworkElement drawing, string subtitle, TextBlock source)
        {
            var layout=new BrushCardLayout(drawing,keys);
            layout.Caption(title,keys,subtitle,source);
            var button=MakeButton("查看画笔 "+title,layout,Transparent,Transparent,Transparent,double.NaN,double.NaN);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.VerticalContentAlignment=VerticalAlignment.Stretch;
            button.Margin=new Thickness(0,2,16,14);
            button.BorderThickness=new Thickness(0);
            layout.Track(button);
            return button;
        }

        private static Button BrushAction(string name,string icon,string label)
        {
            var panel=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            panel.Children.Add(GuideIcons.Get(icon,Ink,16));
            if(label!=null)
            {
                var text=Label(label,12.5,Ink,FontWeights.Medium);
                text.VerticalAlignment=VerticalAlignment.Center;
                text.Margin=new Thickness(5,0,0,0);
                panel.Children.Add(text);
            }
            var b=MakeButton(name,panel,Transparent,Hover,Transparent,label==null?32:76,32);
            if(icon=="replay"||icon=="sync")ReplaySpin(b,panel.Children[0]);
            b.ToolTip=name;return b;
        }
        private static SaiTool[] StudyMatches(SaiProfile profile,BrushStudy study)
        {
            var tools=profile.Brushes.GroupBy(tool=>tool.TargetId).Select(group=>group.First()).ToArray();
            return ChengmoImport.Find(profile,tools,study);
        }
        private async void UseStudy(BrushStudy study,Button button)
        {
            var profile=galleryProfile;
            if(profile==null){BrushMessage("请先选择 SAI2 画笔库。");return;}
            button.IsEnabled=false;
            try
            {
                var matches=await Task.Run(()=>StudyMatches(profile,study));
                if(profile!=galleryProfile||selectedStudy!=study||!button.IsVisible)return;
                if(matches.Length==1)
                {
                    if(matches[0].Size!=MeasuredBrush.Recipes[study.Index].Diameter/10.0)
                        BrushMessage("配方一致，保留 SAI2 中的 "+matches[0].Size.ToString("0.#")+" px 笔径。");
                    UseTool(matches[0]);
                }
                else if(matches.Length==0)ReviewSingleImport(study);
                else BrushMessage("有多支画笔使用同一配方，请在「我的画笔」中选择。");
            }
            finally { button.IsEnabled=true; }
        }

        private void OpenBrushStudy(BrushStudy study, int direction=0)
        {
            if(brushDetail!=null)brushPage.Children.Remove(brushDetail);
            selectedStudy=study;
            brushList.Visibility=Visibility.Collapsed;
            var content=new StackPanel{MaxWidth=1020,Margin=new Thickness(36,19,36,28)};
            var heading=new DockPanel();
            var stepper=new StackPanel{Orientation=Orientation.Horizontal};
            var prev=BrushAction("上一支画笔","chevron-left",null);
            var next=BrushAction("下一支画笔","chevron-right",null);
            prev.Click+=delegate{StepStudy(-1);};
            next.Click+=delegate{StepStudy(1);};
            stepper.Children.Add(prev);
            var position=Label((visibleStudies.IndexOf(study)+1)+" / "+visibleStudies.Count,12.5,Muted,FontWeights.Medium);
            position.VerticalAlignment=VerticalAlignment.Center;position.Margin=new Thickness(7,0,7,0);
            stepper.Children.Add(position);stepper.Children.Add(next);
            DockPanel.SetDock(stepper,Dock.Right);heading.Children.Add(stepper);
            var lab=BrushControl("打开试笔台","pressure","试笔台",86,delegate{ShowStudyCompare(new List<BrushStudy>{study});});
            lab.Margin=new Thickness(0,0,14,0);
            DockPanel.SetDock(lab,Dock.Right);heading.Children.Add(lab);
            var edit=BrushControl("编辑画笔副本","edit","编辑",74,delegate{OpenSaiLab(null,study);});
            edit.Margin=new Thickness(0,0,9,0);
            DockPanel.SetDock(edit,Dock.Right);heading.Children.Add(edit);
            var left=new StackPanel{Orientation=Orientation.Horizontal};
            var back=BrushAction("返回画笔列表","back",null);
            back.Click+=delegate{CloseBrushStudy();};
            left.Children.Add(back);
            var title=Label(study.Name,24,Ink,FontWeights.SemiBold);
            title.Margin=new Thickness(10,0,12,0);title.VerticalAlignment=VerticalAlignment.Center;
            left.Children.Add(title);
            var group=Label(activePack.GroupName(activePack.IsSpecial(study.Index)),12.5,Muted,FontWeights.Normal);
            group.VerticalAlignment=VerticalAlignment.Center;group.Margin=new Thickness(0,3,11,0);
            left.Children.Add(group);
            var key=BrushShortcut(study,true);
            left.Children.Add(key);
            heading.Children.Add(left);
            content.Children.Add(heading);

            BuildStudySheet(content,study);
            brushDetail=new ScrollViewer {Content=content,Focusable=false,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            brushPage.Children.Add(brushDetail);
            AnimateBody(direction);
        }
        private void CloseBrushStudy()
        {
            if(brushDetail==null)return;
            brushPage.Children.Remove(brushDetail);
            brushDetail=null;selectedStudy=null;trialPaper=null;studyKey=null;
            brushList.Visibility=Visibility.Visible;
            if(returnCard!=null && IsActive) returnCard.Focus();
            AnimateBody(-1);
        }
        private void StepStudy(int direction)
        {
            int index=visibleStudies.IndexOf(selectedStudy);
            int target=(index+direction+visibleStudies.Count)%visibleStudies.Count;
            OpenBrushStudy(visibleStudies[target],direction);
        }
        private bool HandleBrushKeys(Key key,ModifierKeys modifiers)
        {
            if(maintenancePage!=null)
            {
                if(key==Key.Escape)CloseMaintenance();
                return key==Key.Escape;
            }
            if(brushDetail is ChengmoPanel)
            {
                if(key!=Key.Escape||modifiers!=ModifierKeys.None)return false;
                if(!((ChengmoPanel)brushDetail).Writing)CloseBrushStudy();
                return true;
            }
            if(CompareOpen)
            {
                if(key==Key.Escape){CloseBrushCompare();return true;}
                return false;
            }
            if(choosingPens&&key==Key.Escape&&modifiers==ModifierKeys.None){ToggleChoosing();return true;}
            if(showCustom)return HandleCustomKeys(key,modifiers);
            if(brushDetail==null)return false;
            if(key==Key.Z && modifiers==ModifierKeys.Control&&trialPaper.IsHitTestVisible){trialPaper.Undo();return true;}
            if(modifiers!=ModifierKeys.None)return false;
            if(key==Key.Escape){CloseBrushStudy();return true;}
            if(Keyboard.FocusedElement is StudyTimeline)return false;
            if(key==Key.Left || key==Key.Right){StepStudy(key==Key.Right?1:-1);return true;}
            return false;
        }
    }
}
