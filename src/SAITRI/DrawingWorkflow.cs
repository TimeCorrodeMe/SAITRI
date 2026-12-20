using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // The study owns the sample, diameter and pressure advice. This page
        // adds the layer context and a visual check for each drawing task.
        private sealed class DrawingStep
        {
            internal readonly int Study;
            internal readonly string Title, Layer, Gesture, Check;
            internal DrawingStep(int study,string title,string layer,string gesture,string check)
            {
                Study=study;Title=title;Layer=layer;Gesture=gesture;Check=check;
            }
        }

        private static readonly DrawingStep[] PortraitSteps={
            new DrawingStep(13,"整理草稿","新建草稿层。先画头、颈和肩，再确定大卷发的外形。",
                "放轻笔尖，先画倾斜的眼线轴和下颌，再用长弧找出两侧发梢。选定轮廓后再压实。",
                "看肩线和衣领能否接上，分清哪些发束在肩前、哪些在肩后。"),
            new DrawingStep(14,"长发轮廓","调淡草稿，在上方建轮廓层。选平缓的弧段接笔。",
                "从耳侧向外画大弯。第二笔从旧线里面轻落，离开接缝前压到原来的线宽。",
                "外轮廓用 12–16 px，内侧用 7–9 px。放大检查接头。"),
            new DrawingStep(15,"五官线稿","五官单独建层，便于调整眼睛位置。画完后隐藏草稿层。",
                "从上眼线中段向眼尾压出弧度，再从里面向外挑出睫毛。下眼睑用 4–5 px 轻带。",
                "下眼睑留一点空隙。缩小画面，看两眼的视线和笑意是否一致。"),
            new DrawingStep(16,"分区铺色","在线稿下方建组。从下到上分别放后发、皮肤、衣服、配饰和前发。",
                "用笔腹沿发束铺开，窄缝放轻。先画后发，再补前发和两侧卷发。",
                "暂时隐藏线稿，检查肩后的头发和刘海边缘。底色要伸进遮挡处。"),
            new DrawingStep(17,"大块阴影","在每个底色层上方建阴影层，开启剪贴。先画刘海、下巴、角根和衣领的投影。",
                "顺卷发内侧压出暗面，在转折前提笔。下巴下方的投影保持整块。",
                "缩小画面。阴影应能连成几块清晰的形状，亮部不要被碎笔切散。"),
            new DrawingStep(18,"局部加深","在第一层阴影上方再建剪贴层，单独控制发束内侧、领口和角根的暗部。",
                "沿角根、颈侧和发束重叠处各扫一遍。提笔后只在最暗的一小块叠第二遍。",
                "开关加深层做对照。最深的颜色只留在小范围的遮挡处。"),
            new DrawingStep(19,"肤色过渡","复制肤色阴影层，隐藏原层，在副本上混色。需要混合的颜色要在同一层。",
                "在面颊的明暗交界取中间色，沿弧度短扫，把暖色带向颧骨。",
                "脸颊过渡可以软一些，刘海投在脸上的边缘仍要看得清。"),
            new DrawingStep(20,"面颊暖色","在皮肤组内，阴影层上方再建剪贴层。腮红和环境色分开画。",
                "从眼睛下方轻扫一遍。只在面颊中心补一层暖色，避开眼线。",
                "过红就调低这层的不透明度，眼下和嘴角的结构应当仍然清楚。"),
            new DrawingStep(21,"柔化边缘","选中已有颜色的阴影层，保留副本。空白图层上没有可模糊的颜色。",
                "用小笔径在脸颊与底色交界的中段轻扫。转到鼻尖前收笔，留下清楚的转折。",
                "对照同一条边的两端。若还要补颜色，回到肤色组用混色水彩。"),
            new DrawingStep(22,"零散发丝","在线稿上方新建碎发层，关闭剪贴，让少量发丝越过轮廓。",
                "顺着左侧大卷挑两笔，在轮廓内起笔，向外提锋。让两缕细发疏密不同。",
                "发梢有疏有密。若间距过于整齐，擦掉一两根，换单线补回。"),
            new DrawingStep(23,"头发高光","在头发组中单独建高光层，剪贴到对应的头发底色。",
                "顺着头顶弧线短扫，在刘海转弯处提笔。两侧留出深色间隔。",
                "把最亮的一段留给受光面，卷发拐弯处断开，两侧高光逐渐缩短。"),
            new DrawingStep(24,"虹膜光点","在虹膜底色上方建剪贴层，眼线留在上方。主高光另建一层。",
                "在两眼虹膜下缘点出一圈疏密不同的亮粒。沿同一光向给两眼加主高光。",
                "缩小看视线，按 100% 检查白缝和碎光。保留分层原稿。")
        };

        private static readonly DrawingStep[] PracticeSteps={
            new DrawingStep(25,"叶片起形","在草稿层斜画一条主轴，用三枚大小不同的圆确定花心。顺着枝干安排长叶。",
                "轻画叶片的中轴和两边，顺着叶脉排短线。根部密一些，叶尖留白。",
                "让最大的花与两侧小花错开。缩小画面，确认叶尖朝向不同。"),
            new DrawingStep(26,"枝干描线","调淡草稿，新建线稿层。画花瓣和缎带的轮廓，在遮挡处断开后方的枝干。",
                "从主干压下，在转弯前提锋。分枝从主干里起笔，向外挑细。",
                "从花心向外看，检查叶脉有没有穿过花瓣。保留前方蝴蝶结的完整轮廓。"),
            new DrawingStep(27,"剪影铺色","隐藏草稿。在线稿下方分层画叶片、花朵和缎带，先铺后面的叶片。",
                "从叶根朝叶尖推一笔，先轻后重再提起。用小笔径补齐蝴蝶结的尖角。",
                "暂时关掉线稿。叶尖要清楚，花瓣之间不要漏出叶片的绿色。"),
            new DrawingStep(28,"花瓣罩染","在花朵上方新建剪贴层，用偏红的颜色从根部扫向外缘。内外两圈花瓣分开画。",
                "从花心向瓣尖轻扫，第二笔只罩住根部。保持花瓣的外轮廓清楚。",
                "比较花心和瓣尖。根部可叠第二遍，亮面要留出浅色。"),
            new DrawingStep(29,"衔接花色","保留原层副本，在同一层合并需要衔接的颜色。从花瓣中段取暖色。",
                "在同一层取浅橙色，沿着红色与米色之间短扫一两次。两端保留硬边。",
                "放大检查花心。只揉开中段，花瓣外缘和互相遮挡处仍然清楚。"),
            new DrawingStep(30,"布面干刷","在缎带上方新建剪贴层。取比布面略浅的蓝灰色，在右侧转折处轻扫。",
                "顺着缎带的弯度压下再提起。第二道稍短、稍轻，让中间露出原有的蓝色。",
                "放大看断续的纤维。暗部保持干净，笔触跟着布褶转弯。"),
            new DrawingStep(31,"缎带提光","在最上方新建亮边层，沿缎带转折断续描边，最后给中央的扣饰加一道反光。",
                "用暖黄沿亮面走几段短弧。在扣饰左上角压实一次，留出右下角的暗面。",
                "还原大小。最亮的一点留给扣饰，其他亮边要有间隔。保留分层原稿。")
        };
        private DrawingStep[] DrawingSteps {get{return preferences.WorkflowPractice?PracticeSteps:PortraitSteps;}}
        private int WorkflowPosition
        {
            get{return preferences.WorkflowPractice?preferences.PracticeStep:preferences.WorkflowStep;}
            set{if(preferences.WorkflowPractice)preferences.PracticeStep=value;else preferences.WorkflowStep=value;}
        }

        private readonly List<Button> workflowChoices=new List<Button>();
        private readonly WorkflowPlates workflowPlates=new WorkflowPlates();
        private readonly List<TextBlock> workflowGroups=new List<TextBlock>();
        private StackPanel workflowSteps;
        private GalleryChoices workflowPacks;
        private bool workflowSamples;
        private Button workflowPrev,workflowNext;
        private TextBlock workflowCount,workflowStatus;
        private ScrollViewer workflowDetail;
        private Border workflowAction;
        private Grid workflowSample;
        private WorkflowDivider workflowDivider;
        private SaiProfile workflowLibrary;
        private int workflowRequest;
        private Action replayWorkflow;

        private FrameworkElement BuildWorkflow()
        {
            var page=new Grid{MaxWidth=1060,Margin=new Thickness(36,20,24,16)};
            page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            page.RowDefinitions.Add(new RowDefinition());
            var header=new DockPanel{Margin=new Thickness(0,0,12,18)};
            var nav=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            workflowPrev=BrushAction("上一步 · ←","chevron-left",null);
            workflowNext=BrushAction("下一步 · →","chevron-right",null);
            workflowPrev.Click+=delegate{MoveWorkflow(WorkflowPosition-1);};
            workflowNext.Click+=delegate{MoveWorkflow(WorkflowPosition+1);};
            workflowCount=Label("",13,Muted,FontWeights.Medium);
            workflowCount.VerticalAlignment=VerticalAlignment.Center;
            workflowCount.Margin=new Thickness(9,0,9,0);
            nav.Children.Add(workflowPrev);nav.Children.Add(workflowCount);nav.Children.Add(workflowNext);
            DockPanel.SetDock(nav,Dock.Right);header.Children.Add(nav);
            var title=new StackPanel{Orientation=Orientation.Horizontal};
            title.Children.Add(Label("绘画流程",26,Ink,FontWeights.SemiBold));
            workflowPacks=new GalleryChoices(115,34);
            var portrait=workflowPacks.Add(BrushPack.Default.Name,"pack-portrait");
            var practice=workflowPacks.Add(BrushPack.Classic.Name,"pack-practice");
            portrait.ToolTip="角色插画 · 从草稿到虹膜光点，12 步";
            practice.ToolTip="花枝与缎带 · 从起形到提光，7 步";
            portrait.Click+=delegate{SelectWorkflow(false);};
            practice.Click+=delegate{SelectWorkflow(true);};
            var topic=workflowPacks.FrameControl();
            topic.Margin=new Thickness(20,0,0,0);
            title.Children.Add(topic);header.Children.Add(title);
            AddAt(page,header,0);

            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=138,MaxWidth=188});
            columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(3.8,GridUnitType.Star)});
            workflowSteps=new StackPanel();
            var index=new ScrollViewer{Content=workflowSteps,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            columns.Children.Add(index);
            workflowDetail=new ScrollViewer{Focusable=false,Margin=new Thickness(21,0,0,0),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            Grid.SetColumn(workflowDetail,1);columns.Children.Add(workflowDetail);
            AddAt(page,columns,1);
            workflowDetail.SizeChanged+=delegate{FitWorkflow();};
            PopulateWorkflow();
            ShowWorkflowStep();
            return page;
        }

        private void PopulateWorkflow()
        {
            bool practice=preferences.WorkflowPractice;
            workflowPacks.Select(practice?1:0);
            workflowSteps.Children.Clear();workflowChoices.Clear();workflowGroups.Clear();
            var titles=practice?new[]{"枝叶与花形",null,"底色与明暗",null,null,"纹理与收尾",null}:
                new[]{"草稿与线稿",null,null,"铺色与阴影",null,null,"过渡与边缘",null,null,"细节与收尾",null,null};
            for(int i=0;i<DrawingSteps.Length;i++)
            {
                int position=i;
                if(titles[i]!=null)
                {
                    var group=Label(titles[i],12,Muted,FontWeights.Medium);
                    group.Margin=new Thickness(12,i==0?0:10,0,5);
                    workflowGroups.Add(group);workflowSteps.Children.Add(group);
                }
                string text=(i+1).ToString("00")+"     "+DrawingSteps[i].Title;
                var button=MakeButton(text,Label(text,13,Muted,FontWeights.Medium),Transparent,Hover,Transparent,Double.NaN,36);
                button.HorizontalContentAlignment=HorizontalAlignment.Left;
                button.Padding=new Thickness(11,0,0,0);
                button.ToolTip=BrushStudy.All[DrawingSteps[i].Study].Name;
                button.Click+=delegate{MoveWorkflow(position);};
                workflowChoices.Add(button);workflowSteps.Children.Add(button);
            }
        }

        private void SelectWorkflow(bool practice)
        {
            if(preferences.WorkflowPractice==practice)return;
            preferences.WorkflowPractice=practice;
            preferences.Save();
            PopulateWorkflow();ShowWorkflowStep();
            workflowChoices[WorkflowPosition].BringIntoView();
            Rise(workflowDetail,6,.75);
        }

        private void FitWorkflow()
        {
            double height=workflowDetail.ActualHeight;
            int count=workflowChoices.Count;
            bool labels=height>=count*30+workflowGroups.Count*34;
            foreach(var group in workflowGroups)group.Visibility=labels?Visibility.Visible:Visibility.Collapsed;
            double room=height-(labels?workflowGroups.Count*33:1);
            foreach(var step in workflowChoices)step.Height=Math.Max(30,Math.Min(43,Math.Floor(room/count)));
            workflowSample.Height=Math.Max(116,Math.Min(350,
                Math.Min((workflowDetail.ActualWidth-14)*.44,workflowDetail.ActualHeight-268)));
        }

        private void MoveWorkflow(int index)
        {
            if(index<0||index>=DrawingSteps.Length||index==WorkflowPosition)return;
            WorkflowPosition=index;
            preferences.Save();
            ShowWorkflowStep();
            workflowChoices[index].BringIntoView();
            Rise(workflowDetail,6,.75);
        }

        private static FrameworkElement WorkflowLine(string caption,string text)
        {
            var line=new DockPanel{Margin=new Thickness(0,12,0,0)};
            var tag=Label(caption,13,Accent,FontWeights.SemiBold);
            tag.Width=52;tag.LineHeight=22;
            var detail=Label(text,13.5,Ink,FontWeights.Normal);
            detail.TextWrapping=TextWrapping.Wrap;detail.LineHeight=22;
            line.Children.Add(tag);line.Children.Add(detail);
            return line;
        }

        private void ShowWorkflowStep()
        {
            int index=WorkflowPosition;
            var step=DrawingSteps[index];
            var study=BrushStudy.All[step.Study];
            workflowCount.Text=(index+1).ToString("00")+"  /  "+DrawingSteps.Length;
            workflowPrev.IsEnabled=index>0;
            workflowNext.IsEnabled=index+1<DrawingSteps.Length;
            for(int i=0;i<workflowChoices.Count;i++)BrushMode(workflowChoices[i],i==index);

            var page=new StackPanel{Margin=new Thickness(0,0,12,8)};
            var toolbar=new DockPanel{Margin=new Thickness(0,0,0,12)};
            workflowAction=new Border{Width=118,Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(workflowAction,Dock.Right);toolbar.Children.Add(workflowAction);
            var detail=ProfileButton("画笔详情",82,false,delegate{OpenWorkflowStudy(study,false);});
            DockPanel.SetDock(detail,Dock.Right);toolbar.Children.Add(detail);
            var pen=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            pen.Children.Add(new StudyEmblem(study.Index){Width=43,Height=43,Margin=new Thickness(0,0,9,0)});
            var brushTitle=Label(study.Name,17,Ink,FontWeights.SemiBold);
            brushTitle.VerticalAlignment=VerticalAlignment.Center;
            pen.Children.Add(brushTitle);
            var diameter=Label(study.Size,13,Muted,FontWeights.Medium);
            diameter.ToolTip="建议起始笔径，选笔时保留你的实际尺寸";
            diameter.Margin=new Thickness(11,1,0,0);diameter.VerticalAlignment=VerticalAlignment.Center;
            pen.Children.Add(diameter);toolbar.Children.Add(pen);page.Children.Add(toolbar);
            workflowStatus=Label("",12.5,Accent,FontWeights.Medium);
            workflowStatus.TextWrapping=TextWrapping.Wrap;
            workflowStatus.Margin=new Thickness(0,0,0,10);
            workflowStatus.Visibility=Visibility.Collapsed;
            page.Children.Add(workflowStatus);

            var drawingTip=WorkflowLine("运笔",step.Gesture);
            var sampleTip=WorkflowLine("试笔",study.Tip);
            page.Children.Add(WorkflowPreview(step,index,study,samples=>{
                drawingTip.Visibility=samples?Visibility.Collapsed:Visibility.Visible;
                sampleTip.Visibility=samples?Visibility.Visible:Visibility.Collapsed;
            }));
            page.Children.Add(WorkflowLine("图层",step.Layer));
            page.Children.Add(drawingTip);
            page.Children.Add(sampleTip);
            page.Children.Add(WorkflowLine("检查",step.Check));
            workflowDetail.Content=page;workflowDetail.ScrollToTop();
            MatchWorkflowBrush(study);
        }

        private FrameworkElement WorkflowPreview(DrawingStep step,int index,BrushStudy study,Action<bool> changeTip)
        {
            var art=new WorkflowArtwork(step,index,preferences.WorkflowPractice,workflowPlates);
            var paper=new BrushPaper(study,false,false);
            var under=new BrushPaper(study,true,false);
            under.ShowBase(true);
            var surface=PreviewFrame(art,5);
            var lens=new SampleLens(surface);
            var divider=workflowDivider=new WorkflowDivider(lens,surface);
            var previous=new Image{Stretch=Stretch.Uniform};
            divider.Drag+=moving=>{
                if(surface.Child!=art)return;
                art.Source=art.Plate(false,moving,lens);
                previous.Source=art.Plate(true,moving,lens);
            };
            lens.ViewChanging+=delegate{
                if(divider.IsMouseCaptured)divider.ReleaseMouseCapture();
                if(!art.Source.IsFrozen)art.ShowStage(art.Before,false);
            };
            workflowSample=new Grid{Children={lens,divider.View}};
            FitWorkflow();
            var modes=new GalleryChoices(95,28);
            var scene=modes.Add("分层示意","layers");
            scene.ToolTip="Illustrator 分层示意，演示这一步画在哪里";
            var sample=modes.Add(study.HasPathTrial?"SAI2 实测":"本地模拟",study.HasPathTrial?"sample-host":"sample-local");
            sample.ToolTip=study.HasPathTrial?"查看笔迹样张 · "+study.Trial.Input:"查看本地模拟笔迹，实际效果以 SAI2 为准";
            var strip=new DockPanel{Margin=new Thickness(6,6,6,5)};
            var replay=BrushAction("重播这一步 · R","replay",null);
            DockPanel.SetDock(replay,Dock.Right);strip.Children.Add(replay);
            var pair=new GalleryChoices(54,28);
            var before=pair.Add("落笔前");
            var split=pair.Add("对照","ink-split");
            var after=pair.Add("落笔后");
            split.ToolTip="拖动分界线，左侧看落笔前，右侧看落笔后";
            AutomationProperties.SetName(split,"滑动对照落笔前后");
            AutomationProperties.SetName(before,"查看落笔前的底色");
            AutomationProperties.SetName(after,"查看落笔后的效果");
            var compare=pair.FrameControl();
            compare.Margin=new Thickness(2,0,2,0);
            DockPanel.SetDock(compare,Dock.Right);strip.Children.Add(compare);
            var focus=BrushAction("放大当前步骤的局部","ink-focus","看局部");
            var focusIcon=(StackPanel)focus.Content;
            focus.Click+=delegate{if(lens.Enlarged)lens.Reset();else art.Inspect(lens);};
            bool enlarged=false;
            lens.ZoomChanged+=zoomed=>{
                if(enlarged==zoomed)return;
                enlarged=zoomed;
                string name=zoomed?"返回完整示意图":"放大当前步骤的局部";
                AutomationProperties.SetName(focus,name);
                focus.ToolTip=name;
                ((TextBlock)focusIcon.Children[1]).Text=zoomed?"看全图":"看局部";
                focusIcon.Children.RemoveAt(0);
                focusIcon.Children.Insert(0,GuideIcons.Get(zoomed?"expand":"ink-focus",Ink,16));
            };
            DockPanel.SetDock(focus,Dock.Right);strip.Children.Add(focus);
            var views=modes.FrameControl();
            DockPanel.SetDock(views,Dock.Left);strip.Children.Add(views);
            lens.Tools.HorizontalAlignment=HorizontalAlignment.Center;
            strip.Children.Add(new Grid{Children={lens.Tools}});
            Action fit=delegate{
                bool compact=strip.ActualWidth<478;
                focus.Width=compact?32:76;
                focusIcon.Children[1].Visibility=compact?Visibility.Collapsed:Visibility.Visible;
                lens.Tools.Visibility=strip.ActualWidth>=(workflowSamples?521:600)?Visibility.Visible:Visibility.Collapsed;
            };
            strip.SizeChanged+=delegate{fit();};
            Action<bool,bool> present=(baseOnly,animate)=>{
                divider.Hide();
                pair.Select(baseOnly?0:2);
                if(workflowSamples)
                {
                    surface.Child=baseOnly?under:paper;
                    if(animate&&!baseOnly)paper.Replay();
                }
                else
                {
                    surface.Child=art;
                    art.ShowStage(baseOnly,animate,lens);
                }
            };
            Action<bool> select=samples=>{
                workflowSamples=samples;
                changeTip(samples);
                modes.Select(samples?1:0);
                focus.Visibility=samples?Visibility.Collapsed:Visibility.Visible;
                AutomationProperties.SetName(replay,samples?"重播笔迹 · R":"重播这一步 · R");
                replay.ToolTip=AutomationProperties.GetName(replay);
                surface.Background=lens.Background=samples?Brushes.White:art.BackgroundInk;
                present(false,false);
                lens.Reset();
                fit();
            };
            scene.Click+=delegate{select(false);};
            sample.Click+=delegate{select(true);};
            before.Click+=delegate{present(true,false);};
            divider.Exit=delegate{
                present(false,false);
                if(workflowSamples)paper.ShowComplete();
            };
            after.Click+=delegate{divider.Exit();};
            split.Click+=delegate{
                bool open=divider.IsVisible;
                divider.Exit();
                if(open)return;
                pair.Select(1);
                if(workflowSamples)
                    divider.Show(under,surface.Background,study.Sample.Width/study.Sample.Height);
                else
                {
                    previous.Source=art.Plate(true,false);
                    divider.Show(previous,surface.Background,previous.Source.Width/previous.Source.Height);
                }
            };
            replayWorkflow=delegate{present(false,true);};
            replay.Click+=delegate{replayWorkflow();};
            select(workflowSamples);
            art.Loaded+=delegate{if(MotionEnabled&&art.IsVisible&&!art.Before&&!divider.IsVisible)art.ShowStage(false,true);};
            var card=new DockPanel();
            DockPanel.SetDock(strip,Dock.Bottom);card.Children.Add(strip);card.Children.Add(workflowSample);
            return new Border{Child=card,BorderBrush=Frame,BorderThickness=new Thickness(1),Padding=new Thickness(4,4,4,0),
                Background=Surface,CornerRadius=new CornerRadius(8)};
        }

        private void WorkflowNotice(string message)
        {
            workflowStatus.Text=message;
            workflowStatus.Visibility=Visibility.Visible;
        }

        private void RefreshWorkflow()
        {
            if(workflowLibrary!=GallerySource())MatchWorkflowBrush(BrushStudy.All[DrawingSteps[WorkflowPosition].Study]);
        }

        private async void MatchWorkflowBrush(BrushStudy study)
        {
            int request=++workflowRequest;
            var profile=workflowLibrary=GallerySource();
            workflowStatus.Visibility=Visibility.Collapsed;
            if(profile==null)
            {
                workflowAction.Child=ProfileButton("选择画笔库",118,true,ShowProfileSettings);
                return;
            }
            workflowAction.Child=ProfileButton("正在匹配",118,false,delegate{});
            workflowAction.Child.IsEnabled=false;
            SaiTool[] matches;
            try { matches=await Task.Run(()=>StudyMatches(profile,study)); }
            catch(Exception)
            {
                if(workflowRequest!=request)return;
                workflowAction.Child=ProfileButton("重新匹配",118,false,delegate{MatchWorkflowBrush(study);});
                WorkflowNotice("暂时无法读取画笔，请核对所选画笔库。");
                return;
            }
            if(workflowRequest!=request)return;
            if(profile!=GallerySource()){RefreshWorkflow();return;}
            if(matches.Length==0)
            {
                workflowAction.Child=ProfileButton("导入这支笔",118,true,delegate{OpenWorkflowStudy(study,true);});
                workflowAction.Child.SetValue(ToolTipProperty,"当前库缺少这支笔。先查看导入预览，确认后再添加。");
                return;
            }
            if(matches.Length>1)
            {
                WorkflowNotice("有多支笔使用同一配方，请在「我的画笔」中选择。");
                workflowAction.Child=ProfileButton("我的画笔",118,true,delegate{
                    if(PrepareWorkflowGallery())ShowGallery(galleryProfile!=null);
                });
                return;
            }
            var pen=matches[0];
            if(pen.Size!=MeasuredBrush.Recipes[study.Index].Diameter/10.0)
                WorkflowNotice("将保留你在 SAI2 中设置的 "+pen.Size.ToString("0.#")+" px 笔径。");
            var use=ProfileButton("在 SAI2 中使用",118,true,delegate{UseWorkflowBrush(profile,pen);});
            use.ToolTip=pen.Group+"  /  "+pen.Name;
            workflowAction.Child=use;
        }

        private async void UseWorkflowBrush(SaiProfile profile,SaiTool pen)
        {
            if(profile!=GallerySource()){RefreshWorkflow();return;}
            if(samplingBrush||BrushSwitch.Busy){WorkflowNotice("正在采集或切换，请稍后再试。");return;}
            int request=workflowRequest;
            string error=await BrushSwitch.UseAsync(profile,pen);
            if(request!=workflowRequest||currentPage!="workflow")return;
            if(error.Length>0){WorkflowNotice(error);return;}
            WorkflowNotice("已选中 "+pen.Name+"  ·  "+pen.Size.ToString("0.#")+" px");
            if(galleryProfile==profile)MarkObservedBrush(pen);
            if(!Program.IsPreview&&IsVisible&&!IsActive&&HideRequested!=null)HideRequested();
        }

        private bool PrepareWorkflowGallery()
        {
            Navigate("brushes");
            if(currentPage!="brushes")return false;
            if(maintenancePage!=null)CloseMaintenance();
            if(maintenancePage!=null)return false;
            if(brushDetail is ChengmoPanel&&((ChengmoPanel)brushDetail).Writing)return false;
            if(CompareOpen)CloseBrushCompare();
            if(choosingPens)ToggleChoosing();
            if(customDetail!=null)CloseCustomDetail();
            if(brushDetail!=null)CloseBrushStudy();
            if(galleryProfile!=GallerySource())RefreshCustomGallery();
            return true;
        }

        private void OpenWorkflowStudy(BrushStudy study,bool import)
        {
            if(!import&&selectedStudy==study&&brushDetail!=null&&!showCustom&&!CompareOpen&&maintenancePage==null)
            {
                Navigate("brushes");
                return;
            }
            if(!PrepareWorkflowGallery())return;
            ShowGallery(false);
            if(brushGroup!=0){brushGroup=0;PopulateBrushCards(true);}
            SelectPack(BrushPack.ForStudy(study.Index));
            if(import)ReviewSingleImport(study);
            else OpenBrushStudy(study);
        }

        private void OpenStudyWorkflow(BrushStudy study)
        {
            bool practice=BrushPack.ForStudy(study.Index)==BrushPack.Classic;
            int index=Array.FindIndex(practice?PracticeSteps:PortraitSteps,s=>s.Study==study.Index);
            if(index<0)return;
            bool first=workflowPacks==null;
            bool changed=practice!=preferences.WorkflowPractice;
            preferences.WorkflowPractice=practice;
            WorkflowPosition=index;
            workflowSamples=false;
            Navigate("workflow");
            if(currentPage!="workflow")return;
            preferences.Save();
            if(!first)
            {
                if(changed)PopulateWorkflow();
                ShowWorkflowStep();
            }
            workflowChoices[index].BringIntoView();
        }

        private bool HandleWorkflowKey(Key key,ModifierKeys modifiers)
        {
            if(modifiers!=ModifierKeys.None)return false;
            if(workflowDivider!=null&&workflowDivider.IsVisible)
            {
                if(key==Key.Escape){workflowDivider.Exit();return true;}
                if(workflowDivider.IsKeyboardFocused&&key!=Key.R)return false;
            }
            switch(key)
            {
                case Key.Left: case Key.PageUp: MoveWorkflow(WorkflowPosition-1);return true;
                case Key.Right: case Key.PageDown: MoveWorkflow(WorkflowPosition+1);return true;
                case Key.Home: MoveWorkflow(0);return true;
                case Key.End: MoveWorkflow(DrawingSteps.Length-1);return true;
                case Key.R: replayWorkflow();return true;
                default: return false;
            }
        }
    }
}
