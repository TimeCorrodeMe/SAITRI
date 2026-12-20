using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Button chengmoImport;
        private TextBlock chengmoCount;
        private BrushPack activePack=BrushPack.Default;
        private readonly Dictionary<BrushPack,Button> packButtons=new Dictionary<BrushPack,Button>();
        private TextBlock packDescription;
        private GalleryChoices packChoices;
        private PackIllustration packArt;
        private SaiProfile countedLibrary;
        private BrushPack countedSelection;
        private ChengmoImport countedPack;

        // The selector and import action describe the entire pack. Filters below
        // affect only gallery cards, comparisons and the previous/next buttons.
        private Border PackToolbar()
        {
            var row=new DockPanel{Margin=new Thickness(6,5,12,5)};
            var import=ChengmoEntry();
            DockPanel.SetDock(import,Dock.Right);
            row.Children.Add(import);

            packChoices=new GalleryChoices(144,50);
            foreach(var pack in BrushPack.All)
            {
                var choice=packChoices.Add(pack.Name,pack==BrushPack.Default?"pack-portrait":"pack-practice",pack.Description);
                AutomationProperties.SetName(choice,"选择套装 "+pack.Name);
                choice.ToolTip=pack.Description+"  ·  "+pack.Order.Length+" 支";
                choice.Click+=delegate{SelectPack(pack);};
                packButtons.Add(pack,choice);
            }
            AutomationProperties.SetName(packChoices,"笔刷套装");
            row.Children.Add(packChoices);
            packArt=new PackIllustration();
            row.Children.Add(packArt);
            AutoPack.Changed+=RefreshAutoPackStatus;
            Closed+=delegate { AutoPack.Changed-=RefreshAutoPackStatus; };
            UpdatePackLabel();
            return new Border{Child=row,Margin=new Thickness(0,13,17,0),CornerRadius=new CornerRadius(12),
                Background=Subtle,BorderBrush=Frame,BorderThickness=new Thickness(1)};
        }

        private void UpdatePackLabel()
        {
            packChoices.Select(Array.IndexOf(BrushPack.All,activePack));
            packArt.Select(activePack);
            RefreshAutoPackStatus();
        }

        private void RefreshAutoPackStatus()
        {
            if(packDescription==null)return;
            bool supported=activePack==BrushPack.Default&&galleryProfile!=null;
            bool enabled=supported&&AutoPack.Enabled(galleryProfile);
            string state=enabled?"自动更新已开启":"自动更新已关闭";
            packDescription.Visibility=supported?Visibility.Visible:Visibility.Collapsed;
            packDescription.Text=state;
            packDescription.ToolTip=supported?state+"，在「整套导入 SAI2」中更改。"+
                (enabled?"\n"+AutoPack.Status:""):activePack.Description;
            chengmoImport.ToolTip="检查「"+activePack.Name+"」全部 "+activePack.Order.Length+" 支，只补齐缺少的画笔和素材"+
                (supported?"，或设置自动更新":"");
            var panel=brushDetail as ChengmoPanel;
            if(panel!=null&&panel.RefreshUpdates!=null)panel.RefreshUpdates();
        }

        private void SelectPack(BrushPack pack)
        {
            if(pack==activePack)return;
            if(choosingPens)ToggleChoosing();
            activePack=pack;
            UpdatePackLabel();
            RefreshChengmoCount();
            PopulateBrushCards(true);
        }

        private string StudyKeys(BrushStudy study)
        {
            if(galleryProfile==null)return study.Keys;
            return countedPack!=null&&galleryProfile==countedLibrary&&countedSelection==activePack
                ?countedPack.Shortcut(study.Index):"";
        }

        private StackPanel ChengmoEntry()
        {
            chengmoCount=Label("",12.5,Accent,FontWeights.Medium);
            chengmoCount.VerticalAlignment=VerticalAlignment.Center;
            chengmoCount.MinWidth=86;
            chengmoCount.TextAlignment=TextAlignment.Right;
            packDescription=Label("",11.5,Muted,FontWeights.Normal);
            packDescription.Margin=new Thickness(0,3,0,0);
            packDescription.TextAlignment=TextAlignment.Right;
            var status=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={chengmoCount,packDescription}};
            chengmoImport=ProfileButton("整套导入 SAI2",139,true,ReviewPackImport);
            chengmoImport.Content=BrushCommandLabel("import","整套导入 SAI2",OnPrimary);
            chengmoImport.Height=35;
            chengmoImport.Margin=new Thickness(15,0,0,0);
            chengmoImport.IsVisibleChanged+=delegate { RefreshChengmoCount(); };
            return new StackPanel { Orientation=Orientation.Horizontal, Children={status,chengmoImport} };
        }

        private void ReviewPackImport()
        {
            OpenImportReview(null);
        }

        private void ReviewSingleImport(BrushStudy study)
        {
            OpenImportReview(study);
        }

        private void OpenImportReview(BrushStudy study)
        {
            if(choosingPens)ToggleChoosing();
            if(brushDetail!=null)brushPage.Children.Remove(brushDetail);
            selectedStudy=null;trialPaper=null;studyKey=null;
            returnCard=chengmoImport;
            brushList.Visibility=Visibility.Collapsed;
            var panel=new ChengmoPanel(this,activePack,study);
            brushDetail=panel;
            brushPage.Children.Add(panel);
            panel.Review();
            AnimateBody(1);
        }

        // Reuse the gallery's profile snapshot for the badge. Re-read the chosen
        // folder on opening the review, especially after the user exits SAI2.
        private async void RefreshChengmoCount()
        {
            RefreshAutoPackStatus();
            var source=galleryProfile;
            var pack=activePack;
            if(!chengmoImport.IsVisible||(countedLibrary==source&&countedSelection==pack))return;
            countedLibrary=source;
            countedSelection=pack;
            countedPack=null;
            RefreshBrushKeys();
            chengmoCount.Text="";
            if(source==null)return;
            try
            {
                var plan=await Task.Run(()=>ChengmoImport.PreparePack(source,pack));
                if(countedLibrary==source&&countedSelection==pack)
                {
                    countedPack=plan;
                    RefreshBrushKeys();
                    chengmoCount.Text=plan.Missing==0?"已齐全 · "+plan.Total+" 支":"已有 "+plan.Present+" / "+plan.Total;
                }
            }
            catch(Exception)
            {
                // The review shows the actual error and a retry action.
                if(countedLibrary==source&&countedSelection==pack)countedSelection=null;
            }
        }

        private sealed class ChengmoPanel : DockPanel
        {
            private readonly StudioWindow studio;
            private readonly BrushPack pack;
            private readonly bool showUpdates;
            internal Action RefreshUpdates { get; private set; }
            private readonly HashSet<int> selection;
            private readonly Button back;
            private readonly StackPanel summary=new StackPanel();
            private readonly StackPanel notices=new StackPanel{Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center};
            private readonly StackPanel actions=new StackPanel{Orientation=Orientation.Horizontal,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            internal bool Writing { get; private set; }

            internal ChengmoPanel(StudioWindow owner,BrushPack selected,BrushStudy study)
            {
                studio=owner;
                pack=selected;
                showUpdates=study==null&&pack==BrushPack.Default;
                selection=new HashSet<int>(study==null?pack.Order:new[]{study.Index});
                Margin=new Thickness(36,22,36,24);
                MaxWidth=912;
                VerticalAlignment=VerticalAlignment.Top;
                AutomationProperties.SetName(this,pack.Name+"导入预览");
                var header=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,13)};
                back=BrushAction("返回内置笔刷","back",null);
                back.Click+=delegate { studio.CloseBrushStudy(); };
                header.Children.Add(back);
                var title=Label("导入"+pack.Name,24,Ink,FontWeights.SemiBold);
                title.Margin=new Thickness(10,0,0,0);
                header.Children.Add(title);
                SetDock(header,Dock.Top);
                Children.Add(header);
                SetDock(actions,Dock.Right);
                var footer=new DockPanel{Margin=new Thickness(0,14,0,0),Children={actions,notices}};
                SetDock(footer,Dock.Bottom);
                Children.Add(footer);
                var box=new Border { CornerRadius=new CornerRadius(7),Padding=new Thickness(20,16,20,10),
                    Background=Subtle,BorderBrush=Frame,BorderThickness=new Thickness(1),Child=summary,
                    VerticalAlignment=VerticalAlignment.Top };
                Children.Add(new ScrollViewer{Content=box,Focusable=false,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            }

            private void Note(string text,Brush color,double size=13)
            {
                var label=Label(text,size,color,size>=16?FontWeights.SemiBold:FontWeights.Normal);
                label.Margin=new Thickness(0,0,0,9);
                label.TextWrapping=TextWrapping.Wrap;
                summary.Children.Add(label);
            }

            private void Status(string title)
            {
                RefreshUpdates=null;
                summary.Children.Clear();
                actions.Children.Clear();
                notices.Children.Clear();
                Note(title,Ink,17);
            }

            private void ActionButton(string text,Action action)
            {
                var button=ProfileButton(text,Math.Max(94,30+text.Length*13),true,action);
                button.Height=33;
                button.Margin=new Thickness(9,0,0,0);
                actions.Children.Add(button);
            }

            private void Retry(string reason)
            {
                Status("尚未导入");
                Note(reason,Danger);
                ActionButton("重新检查",Review);
            }

            private bool CanReview(SaiProfile source)
            {
                if(ProfileSync.Busy||SaiKeySync.Writing)Retry("正在刷新 SAI2 配置，请稍后重新检查。");
                else if(source!=studio.galleryProfile||source!=studio.GallerySource())
                    Retry("画笔库已切换或更新，请重新检查当前配置后再确认。");
                else return true;
                return false;
            }

            internal async void Review()
            {
                var source=studio.galleryProfile;
                if(!CanReview(source))return;
                if(source==null)
                {
                    Status("先选择 SAI2 画笔库");
                    Note("在设置中选择要使用的 SAI2 配置，再回到「内置笔刷」导入「"+pack.Name+"」。",Muted);
                    ActionButton("选择配置",delegate { studio.CloseBrushStudy();studio.ShowProfileSettings(); });
                    return;
                }
                Status("正在检查画笔和素材…");
                try
                {
                    var plan=await Task.Run(()=>ChengmoImport.PreparePack(SaiProfile.Load(source.SettingsPath),pack));
                    if(studio.brushDetail!=this||!CanReview(source))return;
                    Status(plan.Missing==0?"已齐全 · "+plan.Total+" 支，无需重复导入":
                        "已有 "+plan.Present+" 支 · 可添加 "+plan.Missing+" 支");
                    Note("SAI2 配置　"+source.SettingsPath,Muted,12.5);
                    if(plan.Resized>0)Note("其中 "+plan.Resized+" 支只调整过笔径，保留当前尺寸。",Muted);
                    if(showUpdates)UpdateOption(source,plan.Present>0);
                    if(plan.Missing==0)
                    {
                        ActionButton("返回"+pack.Name,studio.CloseBrushStudy);
                        return;
                    }
                    Choose(source,plan);
                }
                catch(Exception error){ Retry(error.GetBaseException().Message); }
            }

            private void UpdateOption(SaiProfile source,bool available)
            {
                var row=new DockPanel{Margin=new Thickness(0,2,0,13)};
                var title=Label("",13,Ink,FontWeights.Medium);
                var hint=Label("",12.5,Muted,FontWeights.Normal);
                hint.TextWrapping=TextWrapping.Wrap;
                hint.Margin=new Thickness(0,3,0,0);
                var toggle=ProfileButton("",72,false,delegate{
                    if(!CanReview(source))return;
                    if(AutoPack.Set(source,!AutoPack.Enabled(source)))
                        studio.RefreshAutoPackStatus();
                    else
                    {
                        hint.Foreground=Danger;
                        hint.Text=AutoPack.Status;
                    }
                });
                AutomationProperties.SetName(toggle,pack.Name+"自动更新");
                toggle.Margin=new Thickness(12,0,0,0);
                SetDock(toggle,Dock.Right);
                row.Children.Add(toggle);
                row.Children.Add(new StackPanel{Children={title,hint}});
                summary.Children.Add(row);
                RefreshUpdates=delegate{
                    bool enabled=AutoPack.Enabled(source);
                    string state=enabled?"已开启":"已关闭";
                    title.Text="自动更新 · "+state;
                    title.Foreground=enabled?Accent:Ink;
                    hint.Foreground=Muted;
                    hint.Text=enabled?AutoPack.Status:available?
                        "退出 SAI2 后，只更新当前配置中已匹配的本套画笔。":"先导入本套中的任意一支，再开启自动更新。";
                    toggle.IsEnabled=!AutoPack.Busy&&(enabled||available);
                    toggle.Opacity=toggle.IsEnabled?1:.5;
                    ((TextBlock)toggle.Content).Text=enabled?"关闭":"开启";
                    AutomationProperties.SetItemStatus(toggle,state);
                    AutomationProperties.SetHelpText(toggle,hint.Text);
                };
                RefreshUpdates();
            }

            // One still per candidate. Never start a gallery clock in a review,
            // and never tint the image to indicate the selection.
            private sealed class ImportChoice
            {
                internal readonly Button Button;
                private readonly Border tick;
                private readonly TextBlock name;
                private bool? selected;

                internal ImportChoice(BrushStudy study)
                {
                    string origin=study.HasPathTrial?"SAI2 实测":"本地模拟";
                    var preview=PreviewFrame(new BrushPaper(study,true,false),4);
                    preview.Width=82;preview.Height=42;
                    preview.Margin=new Thickness(0,0,11,0);
                    DockPanel.SetDock(preview,Dock.Left);
                    tick=new Border{Width=20,Height=20,BorderThickness=new Thickness(1),
                        CornerRadius=new CornerRadius(5),VerticalAlignment=VerticalAlignment.Center,
                        Margin=new Thickness(5,0,0,0),Child=GuideIcons.Get("pick-ink",OnPrimary,16)};
                    DockPanel.SetDock(tick,Dock.Right);
                    name=Label(study.Name,13.5,Ink,FontWeights.Medium);
                    var detail=Label(study.Size+"  ·  "+origin,11.5,Muted,FontWeights.Normal);
                    detail.Margin=new Thickness(0,3,0,0);
                    var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={name,detail}};
                    var body=new DockPanel{IsHitTestVisible=false,Children={preview,tick,labels}};
                    Button=MakeButton("选择导入 "+study.Name,body,Surface,Hover,Frame,Double.NaN,60);
                    Button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    Button.Padding=new Thickness(8,0,11,0);Button.Margin=new Thickness(0,0,8,8);
                    Button.ToolTip=study.Name+"  ·  "+study.Size+"  ·  "+study.Character;
                    AutomationProperties.SetHelpText(Button,origin+"。"+study.Character);
                }

                internal void Select(bool on)
                {
                    if(selected==on)return;
                    bool animate=selected!=null;
                    selected=on;
                    AutomationProperties.SetItemStatus(Button,on?"已选择":"");
                    Tint(Button,Control.BackgroundProperty,on?AccentSoft:Surface);
                    Tint(Button,Control.BorderBrushProperty,on?OutlineBrush:Frame);
                    Tint(name,TextBlock.ForegroundProperty,on?Accent:Ink);
                    tick.Background=on?Primary:Transparent;
                    tick.BorderBrush=on?Primary:OutlineBrush;
                    tick.Child.Visibility=on?Visibility.Visible:Visibility.Hidden;
                    if(animate&&on)Rise(tick.Child,3,.35);
                }
            }

            private void Choose(SaiProfile source,ChengmoImport plan)
            {
                var missing=pack.Order.Select(i=>BrushStudy.All[i]).Where(plan.NeedsImport).ToArray();
                var options=new Dictionary<BrushStudy,ImportChoice>();
                var warning=Label("",13,Accent,FontWeights.Normal);
                warning.TextWrapping=TextWrapping.Wrap;
                var count=Label("",13,Ink,FontWeights.Medium);
                count.VerticalAlignment=VerticalAlignment.Center;
                var line=new DockPanel {Margin=new Thickness(0,0,0,9)};
                Action update=null;
                foreach(bool select in new[]{false,true})
                {
                    var toggle=ProfileButton(select?"全选":"清空",60,false,delegate{
                        selection.Clear();
                        if(select)selection.UnionWith(missing.Select(s=>s.Index));
                        update();
                    });
                    toggle.Margin=new Thickness(6,0,0,0);
                    SetDock(toggle,Dock.Right);line.Children.Add(toggle);
                }
                line.Children.Add(count);summary.Children.Add(line);
                foreach(var group in missing.GroupBy(s=>pack.IsSpecial(s.Index)))
                {
                    Note(plan.TargetGroupName(group.Key),Ink,14);
                    var row=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,0,-8,4)};
                    row.SizeChanged+=delegate {
                        int columns=Math.Max(1,Math.Min(3,(int)(row.ActualWidth/256)));
                        if(row.Columns!=columns)row.Columns=columns;
                    };
                    foreach(var study in group)
                    {
                        var choice=new ImportChoice(study);
                        choice.Button.Click+=delegate{if(!selection.Add(study.Index))selection.Remove(study.Index);update();};
                        options.Add(study,choice);row.Children.Add(choice.Button);
                    }
                    summary.Children.Add(row);
                }
                var selectedName=Label("",13,Accent,FontWeights.SemiBold);
                selectedName.Margin=new Thickness(0,0,0,3);
                notices.Children.Add(selectedName);
                notices.Children.Add(warning);
                bool running=ChengmoImport.IsSaiRunning;
                var note=Label(running?"请先保存画布并退出 SAI2，再重新检查。":
                    "导入前自动备份。已有笔和快捷键保留，新笔不绑定按键。",12.5,running?Accent:Muted,FontWeights.Normal);
                note.TextWrapping=TextWrapping.Wrap;
                notices.Children.Add(note);
                var cancel=ProfileButton("取消",70,false,studio.CloseBrushStudy);
                actions.Children.Add(cancel);
                if(running)ActionButton("重新检查",Review);
                else ActionButton("确认导入",()=>Apply(source,plan.SelectMissing(selection.ToArray())));
                var confirm=(Button)actions.Children[1];
                confirm.Width=138;
                update=delegate {
                    var selected=plan.SelectMissing(selection.ToArray());
                    count.Text="已选 "+selected.Missing+" / "+plan.Missing+" 支";
                    var chosen=missing.Where(s=>selection.Contains(s.Index)).Select(s=>s.Name).ToArray();
                    selectedName.Text=chosen.Length==0?"请选择要导入的画笔":
                        chosen.Length<=2?"已选  "+String.Join("、",chosen):"已选 "+chosen.Length+" 支";
                    selectedName.ToolTip=chosen.Length>2?String.Join("、",chosen):null;
                    foreach(var option in options)option.Value.Select(selection.Contains(option.Key.Index));
                    warning.Text=selected.Conflicts>0?"有 "+selected.Conflicts+" 支同名画笔的参数不同，将保留原笔，另加标准版。":"";
                    warning.Visibility=warning.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                    if(running)return;
                    confirm.IsEnabled=selected.Missing>0;
                    string caption="确认导入 "+selected.Missing+" 支";
                    ((TextBlock)confirm.Content).Text=caption;
                    AutomationProperties.SetName(confirm,caption);
                };
                update();
            }

            private async void Apply(SaiProfile source,ChengmoImport plan)
            {
                if(!CanReview(source))return;
                Writing=true;
                back.IsEnabled=false;
                Status("正在备份并导入画笔…");
                try
                {
                    await Task.Run(()=>plan.Apply());
                    if(pack==BrushPack.Default&&AutoPack.Enabled(source))
                        AutoPack.Set(source,true);
                    studio.countedLibrary=null;
                    Status("已导入 "+plan.Missing+" 支 · "+pack.Name+"共 "+plan.Total+" 支");
                    Note("下次打开 SAI2 即可使用。原有画笔和快捷键已保留。",Ink);
                    Note("备份位置　"+plan.BackupPath,Muted,12.5);
                    if(ProfileSync.Linked)ProfileSync.Poll(true);
                    else
                    {
                        var latest=await Task.Run(()=>SaiProfile.Load(source.SettingsPath));
                        int index=ProfileSync.Candidates.IndexOf(source);
                        if(index>=0)
                        {
                            ProfileSync.Candidates[index]=latest;
                            studio.RefreshCustomGallery();
                            studio.RefreshProfileNotice();
                        }
                    }
                    if(showUpdates&&!AutoPack.Enabled(source))
                        actions.Children.Add(ProfileButton("自动更新设置",108,false,Review));
                    ActionButton("返回"+pack.Name,studio.CloseBrushStudy);
                }
                catch(Exception error)
                {
                    if(String.IsNullOrEmpty(plan.BackupPath))Retry(error.GetBaseException().Message);
                    else
                    {
                        Note("画笔已导入，刷新画笔库遇到问题。请在设置中重新检测。",Danger);
                        ActionButton("返回"+pack.Name,studio.CloseBrushStudy);
                    }
                }
                finally {Writing=false;back.IsEnabled=true;}
            }
        }
    }
}
