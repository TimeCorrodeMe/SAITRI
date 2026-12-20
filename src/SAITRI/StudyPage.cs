using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private bool studyHalfSpeed;

        private DockPanel StudyPlayback(BrushPaper pad,StudyTimeline timeline)
        {
            var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            var play=BrushCommandLabel("play","播放",Accent);
            var pause=BrushCommandLabel("pause","暂停",Accent);
            var transport=MakeButton("播放",play,AccentSoft,Hover,Transparent,78,32);
            transport.Click+=delegate{pad.Transport();};
            DockPanel.SetDock(transport,Dock.Left);row.Children.Add(transport);

            var speedBody=BrushCommandLabel("ink-tempo","1×",Accent);
            var speedLabel=(TextBlock)speedBody.Children[1];
            var speed=MakeButton("",speedBody,Subtle,Hover,Frame,72,31);
            Action rate=delegate{
                pad.HalfSpeed=studyHalfSpeed;
                speedLabel.Text=pad.HalfSpeed?"0.5×":"1×";
                speed.ToolTip=pad.HalfSpeed?"恢复原速":"半速回放";
                AutomationProperties.SetName(speed,(string)speed.ToolTip);
            };
            speed.Click+=delegate{studyHalfSpeed=!studyHalfSpeed;rate();};
            rate();
            DockPanel.SetDock(speed,Dock.Right);row.Children.Add(speed);
            var value=Label("",12.5,Muted,FontWeights.Medium);
            value.Width=53;value.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);
            row.Children.Add(timeline);
            string action=null;
            int previous=-2;
            Action refresh=delegate{
                bool active=pad.Playing;
                string next=active?"暂停回放":pad.ShowingDemo&&pad.Progress<1?"继续回放":"播放笔迹";
                if(action!=next)
                {
                    action=next;
                    transport.Content=active?pause:play;
                    transport.ToolTip=action;
                    AutomationProperties.SetName(transport,action);
                }
                int percent=pad.ShowingDemo?(int)Math.Round(pad.Progress*100):-1;
                if(percent==previous)return;
                previous=percent;
                value.Text=percent<0?"试画":percent+"%";
            };
            pad.PlaybackChanged+=delegate{refresh();};
            pad.Changed+=refresh;
            refresh();
            return row;
        }

        private static StackPanel StudyReference(BrushStudy study,SampleLens lens,BrushPaper sample)
        {
            var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            if(study.Paper!=null)
            {
                var pair=new GalleryChoices(69,28);
                var before=pair.Add("落笔前");var after=pair.Add("落笔后");
                AutomationProperties.SetName(before,"查看落笔前的底色");
                AutomationProperties.SetName(after,"查看落笔后的样张");
                before.Click+=delegate{pair.Select(0);sample.ShowBase(true);};
                after.Click+=delegate{pair.Select(1);sample.ShowBase(false);};
                pair.Select(1);
                tools.Children.Add(pair.FrameControl());
                lens.Tools.Margin=new Thickness(14,0,0,0);
            }
            tools.Children.Add(lens.Tools);
            return tools;
        }

        private Button StudyImport(BrushStudy study)
        {
            if(galleryProfile==null||!DrawingApps.IsSai)return null;
            bool missing=countedLibrary==galleryProfile&&countedSelection==activePack&&
                countedPack!=null&&countedPack.NeedsImport(study);
            Button use=null;
            use=missing?ProfileButton("导入这支笔",126,true,()=>ReviewSingleImport(study)):
                ProfileButton("在 SAI2 中使用",126,true,()=>UseStudy(study,use));
            use.ToolTip=missing?"只选中「"+study.Name+"」，核对后再导入。":
                "优先选择参数和素材一致的画笔。同名画笔仅调整过笔径时，保留当前尺寸。";
            use.Margin=new Thickness(16,0,0,0);
            return use;
        }

        private void BuildStudySheet(StackPanel content,BrushStudy study)
        {
            var pad=trialPaper=new BrushPaper(study,false,true);
            var sample=new BrushPaper(study,true,false);
            var lens=new SampleLens(PreviewFrame(sample,6));
            AutomationProperties.SetName(pad,"模拟试笔区 "+study.Name);
            var head=new DockPanel{Margin=new Thickness(0,15,0,12)};
            var tools=new StackPanel{Orientation=Orientation.Horizontal};
            var replay=BrushAction("重播笔迹","replay","重播");
            var undo=BrushAction("撤销试笔","undo","撤销");
            var clear=BrushAction("清空试笔","eraser","清空");
            undo.ToolTip="撤销上次试笔  Ctrl + Z";
            tools.Children.Add(replay);tools.Children.Add(undo);tools.Children.Add(clear);
            DockPanel.SetDock(tools,Dock.Right);
            head.Children.Add(tools);
            var modes=new GalleryChoices(110,31);
            var animate=modes.Add("回放试画","ink-play");
            var inspect=modes.Add("样张对照","ink-still");
            var frame=modes.FrameControl();
            frame.HorizontalAlignment=HorizontalAlignment.Left;
            DockPanel.SetDock(frame,Dock.Left);head.Children.Add(frame);
            var sourceBadge=BrushCommandLabel(study.HasPathTrial?"sample-host":"sample-local","本地模拟",Accent);
            var source=(TextBlock)sourceBadge.Children[1];
            sourceBadge.Margin=new Thickness(13,0,0,0);
            head.Children.Add(sourceBadge);
            content.Children.Add(head);

            // Keep a trial alive behind the reference. Neither zoom nor switching
            // the before/after plate changes the interactive buffer or undo stack.
            var scene=new Grid{Children={pad,lens}};
            var board=PreviewFrame(scene,8);
            board.MinHeight=194;board.MaxHeight=365;
            board.SizeChanged+=delegate {
                double h=Math.Round(board.ActualWidth/2.81);
                if(h>2&&board.Height!=h)board.Height=h;
            };
            content.Children.Add(new Border{BorderBrush=Frame,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(9),Child=board});

            var line=new StudyTimeline(pad);
            var playback=StudyPlayback(pad,line);
            var reference=StudyReference(study,lens,sample);
            var footer=new Grid{Height=40,Margin=new Thickness(0,8,0,0),Children={playback,reference}};
            content.Children.Add(footer);
            var help=Label("",12,Muted,FontWeights.Normal);
            help.Margin=new Thickness(0,5,0,0);help.TextWrapping=TextWrapping.Wrap;
            content.Children.Add(help);
            bool examining=false,resume=false;
            Action refresh=delegate{
                undo.IsEnabled=pad.CanUndo;clear.IsEnabled=pad.CanClear;
                bool observed=study.HasPathTrial&&(examining||pad.ShowingDemo);
                string next=observed?"SAI2 实测":examining||pad.ShowingDemo?"本地模拟":"本地试画";
                if(source.Text!=next)
                {
                    source.Text=next;
                    var glyph=(FrameworkElement)GuideIcons.Get(observed?"sample-host":"sample-local",Accent,16);
                    sourceBadge.Children.RemoveAt(0);sourceBadge.Children.Insert(0,glyph);
                }
                help.Text=examining?"Ctrl + 滚轮缩放，放大后可拖动。双击放大或还原，切回试画可继续画。":
                    !pad.ShowingDemo?"试画只保留在当前画纸。播放后可用 Ctrl + Z 找回笔迹。":
                    study.HasPathTrial?"回放使用 SAI2 实测图。直接落笔即可在本地试画，不会写入 SAI2。":
                    "回放和试画使用同一配方在本地模拟。实际效果以 SAI2 画布为准。";
            };
            Action<bool> select=still=>{
                if(still!=examining)
                {
                    if(still){resume=pad.Playing;pad.Hold();}
                    else if(resume)pad.Transport();
                }
                examining=still;
                modes.Select(still?1:0);
                lens.Visibility=reference.Visibility=still?Visibility.Visible:Visibility.Collapsed;
                tools.Visibility=playback.Visibility=still?Visibility.Collapsed:Visibility.Visible;
                pad.Opacity=still?0:1;pad.IsHitTestVisible=pad.Focusable=!still;
                refresh();
            };
            animate.Click+=delegate{select(false);};
            inspect.Click+=delegate{select(true);};
            pad.Changed+=refresh;
            replay.Click+=delegate{pad.Replay();};
            undo.Click+=delegate{pad.Undo();};
            clear.Click+=delegate{pad.ClearTrial();};
            select(actualBrushMode);
            StudyNotes(content,study,pad,lens,sample,line);
        }

        private void StudyNotes(StackPanel content,BrushStudy study,BrushPaper pad,SampleLens lens,
            BrushPaper sample,StudyTimeline line)
        {
            var notes=new StackPanel();
            var top=new DockPanel();
            var use=StudyImport(study);
            if(use!=null){DockPanel.SetDock(use,Dock.Right);top.Children.Add(use);}
            var title=Label(study.Character,15,Ink,FontWeights.SemiBold);
            title.TextWrapping=TextWrapping.Wrap;title.VerticalAlignment=VerticalAlignment.Center;
            var mark=(FrameworkElement)GuideIcons.Get("study-tip",pollen,21);
            mark.Margin=new Thickness(0,0,8,0);mark.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(mark,Dock.Left);top.Children.Add(mark);
            top.Children.Add(title);notes.Children.Add(top);
            var guide=Label(study.Tip,13.5,Muted,FontWeights.Normal);
            guide.Margin=new Thickness(0,7,0,15);guide.TextWrapping=TextWrapping.Wrap;
            notes.Children.Add(guide);
            var row=new DockPanel();
            string input=study.Size+"  ·  "+(study.HasPathTrial?study.Trial.Input:"模拟压感");
            var details=Label(input+"  ·  "+study.Recipe,12.5,Accent,FontWeights.Medium);
            details.VerticalAlignment=VerticalAlignment.Center;details.TextWrapping=TextWrapping.Wrap;
            if(study.HasChart)
            {
                var pair=new GalleryChoices(74,28);
                var path=pair.Add(study.TrialLabel);
                var chart=pair.Add("原样张");
                AutomationProperties.SetName(path,"查看"+study.TrialLabel+"实测");
                AutomationProperties.SetName(chart,"查看原样张");
                Action<bool> switchChart=useChart=>{
                    pair.Select(useChart?1:0);
                    details.Text=(useChart?"试笔尺寸 "+study.Size+"  ·  鼠标":input)+"  ·  "+study.Recipe;
                    lens.Reset();sample.UseChart(useChart);pad.UseChart(useChart);
                    if(lens.Visibility==Visibility.Visible)pad.Hold();
                    line.RefreshPlan();
                };
                chart.Click+=delegate{switchChart(true);};
                path.Click+=delegate{switchChart(false);};
                pair.Select(0);
                var toggle=pair.FrameControl();
                DockPanel.SetDock(toggle,Dock.Right);row.Children.Add(toggle);
            }
            else if(BrushPack.ForStudy(study.Index)!=BrushPack.Legacy)
            {
                var steps=BrushControl("查看对应的绘画步骤","book","绘画步骤",100,delegate{OpenStudyWorkflow(study);});
                steps.Margin=new Thickness(12,0,0,0);
                DockPanel.SetDock(steps,Dock.Right);row.Children.Add(steps);
            }
            row.Children.Add(details);notes.Children.Add(row);
            var layout=new DockPanel();
            var emblem=new StudyEmblem(study.Index);
            DockPanel.SetDock(emblem,Dock.Left);
            layout.Children.Add(emblem);layout.Children.Add(notes);
            content.Children.Add(new Border{Background=Subtle,BorderBrush=Frame,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(10),Margin=new Thickness(0,16,0,0),Padding=new Thickness(16,12,16,16),Child=layout});
        }
    }
}
