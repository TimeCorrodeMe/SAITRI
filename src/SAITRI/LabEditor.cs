using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private StrokePad labPad;
        private InkRecipe labPen,labBase;
        private TextBox labName;
        private TextBlock labStatus,labNotice;
        private Button labBefore,labUndo,labPlay,labKeep,labTip,labTexture;
        private readonly List<Button> labModes=new List<Button>();
        private readonly Dictionary<int,Button> labSwatches=new Dictionary<int,Button>();
        private readonly List<Action> labParameterViews=new List<Action>();
        private WrapPanel labHistory;
        private Border labColor;
        private int labPreset=-1;
        private bool labLoading,labDirty,labOriginal;
        private bool? showingOriginal;
        private readonly DispatcherTimer draftDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1250)};
        private readonly DispatcherTimer penDelay=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(25)};

        private static Border LabFrame(UIElement content, int pad)
        {
            return new Border{Background=Surface,CornerRadius=new CornerRadius(6),BorderBrush=Frame,BorderThickness=new Thickness(1),
                Child=content,Padding=new Thickness(pad)};
        }
        private static TextBlock LabText(string value,double font,Brush color)
        {
            var t=Label(value,font,color,font>=15?FontWeights.SemiBold:FontWeights.Medium);
            t.VerticalAlignment=VerticalAlignment.Center;
            t.TextTrimming=TextTrimming.CharacterEllipsis;
            return t;
        }

        private FrameworkElement BuildLab()
        {
            var root=new Grid{MaxWidth=1190,Margin=new Thickness(36,23,36,20)};
            root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition());
            var header=new DockPanel{Margin=new Thickness(0,0,0,19)};
            var save=ProfileButton("保存画笔",98,true,SaveLocalPen);
            save.Content=BrushCommandLabel("save","保存画笔",OnPrimary);
            save.Height=34;save.ToolTip="保存为此软件的本地画笔  Ctrl + S";
            DockPanel.SetDock(save,Dock.Right);header.Children.Add(save);
            var output=BrushControl("导出试笔图","export","导出",78,ExportPad);
            output.Margin=new Thickness(8,0,10,0);output.Height=34;
            DockPanel.SetDock(output,Dock.Right);header.Children.Add(output);
            var reset=BrushControl("重置画笔参数","undo","重置",77,delegate {SetLabRecipe(labBase.Copy(),false);});
            reset.Height=34;DockPanel.SetDock(reset,Dock.Right);header.Children.Add(reset);
            var head=new StackPanel{Orientation=Orientation.Horizontal};
            head.Children.Add(LabText("画笔编辑器",26,Ink));
            head.Children.Add(CountTag(Label("本地模拟",12,Accent,FontWeights.Normal)));
            header.Children.Add(head);root.Children.Add(header);
            var main=new Grid();
            main.ColumnDefinitions.Add(new ColumnDefinition());
            var paramWidth=new ColumnDefinition{Width=new GridLength(252)};
            main.ColumnDefinitions.Add(paramWidth);
            main.SizeChanged+=delegate{paramWidth.Width=new GridLength(main.ActualWidth<750?218:256);};
            AddAt(root,main,1);
            labLoading=true;
            labPen=new InkRecipe();
            labBase=labPen.Copy();
            labPad=new StrokePad();
            labName=CatalogTextBox("本地画笔名称","柔锋线笔");labName.MaxLength=48;
            var left=new StackPanel{Margin=new Thickness(0,0,17,5)};
            left.Children.Add(LabCanvas());
            left.Children.Add(LabRecordings());
            var scroll=new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
            main.Children.Add(scroll);
            var parameters=LabFrame(new ScrollViewer{Content=LabParameters(),Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},0);
            Grid.SetColumn(parameters,1);main.Children.Add(parameters);
            draftDelay.Tick+=DraftTick;penDelay.Tick+=ApplyPenTick;
            labName.TextChanged+=delegate{MarkDraft();};
            labPad.Changed+=PadChanged;
            try
            {
                if(File.Exists(LabStorage.Draft))
                {
                    var draft=LabStorage.Read(LabStorage.Draft);
                    if(draft.Recipe==null)throw new InvalidDataException();
                    labName.Text=draft.Name;
                    labPen=draft.Recipe;labBase=labPen.Copy();
                    labPad.Restore(draft.Data);
                }
                else {labPad.Pattern(0);labPreset=0;}
            }
            catch(Exception e)
            {
                if(!LabStorage.Recoverable(e))throw;
                LabTell("上次的草稿无法载入。",true);labPad.Pattern(0);
            }
            SetLabRecipe(labPen,true);
            labLoading=false;
            RefreshLabPad();ShowPaths();
            return root;
        }

        private FrameworkElement LabCanvas()
        {
            var section=new StackPanel();
            var bar=new DockPanel{Margin=new Thickness(0,0,0,12)};
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            labUndo=BrushAction("撤销试笔操作","undo",null);
            labUndo.Click+=delegate{labPad.Undo();};
            var clear=BrushAction("清空画布","delete",null);
            clear.Click+=delegate{labPad.Clear();};
            labPlay=BrushAction("重播运笔","replay",null);
            labPlay.Click+=delegate{ApplyLabPen();labPad.Replay();};
            actions.Children.Add(labPlay);actions.Children.Add(labUndo);actions.Children.Add(clear);
            DockPanel.SetDock(actions,Dock.Right);bar.Children.Add(actions);
            var choices=new WrapPanel();
            foreach(var preset in BrushPath.Presets)
            {
                int index=labModes.Count;
                string name=preset.Name;
                var b=MakeButton("试笔"+name,LabText(name,12.5,Muted),Transparent,Hover,Transparent,50,30);
                b.Click+=delegate{
                    ApplyLabPen();labPad.Pattern(index);labPreset=index;RefreshLabPad();
                };
                b.ToolTip=preset.Hint;
                choices.Children.Add(b);labModes.Add(b);
            }
            bar.Children.Add(choices);section.Children.Add(bar);
            var paper=new Border{Background=Brushes.White,BorderBrush=OutlineBrush,BorderThickness=new Thickness(1),
                Child=labPad,CornerRadius=new CornerRadius(4),ClipToBounds=true};
            paper.SizeChanged+=delegate{
                if(paper.ActualWidth>0)paper.Height=Math.Round((paper.ActualWidth-2)*416/960)+2;
                paper.Clip=new RectangleGeometry(new Rect(paper.RenderSize),4,4);
            };
            section.Children.Add(paper);
            var statusBar=new DockPanel{Margin=new Thickness(1,10,0,0)};
            labBefore=BrushControl("切换原版对照","compare","看原版",86,delegate{labOriginal=!labOriginal;ApplyLabPen();});
            labBefore.ToolTip="在相同轨迹上对照刚载入的参数和当前修改。";
            DockPanel.SetDock(labBefore,Dock.Right);statusBar.Children.Add(labBefore);
            labStatus=LabText("",12,Muted);labStatus.TextWrapping=TextWrapping.Wrap;
            statusBar.Children.Add(labStatus);
            section.Children.Add(statusBar);
            return LabFrame(section,14);
        }

        private FrameworkElement LabRecordings()
        {
            var view=new StackPanel{Margin=new Thickness(0,18,0,0)};
            var top=new DockPanel();
            labKeep=ProfileButton("保存运笔",88,false,SaveGesture);
            labKeep.ToolTip="保存本次各笔的轨迹、时间和压力，可跨软件重播";
            DockPanel.SetDock(labKeep,Dock.Right);top.Children.Add(labKeep);
            top.Children.Add(LabText("我的运笔",16,Ink));
            view.Children.Add(top);
            labHistory=new WrapPanel{Margin=new Thickness(0,10,0,0)};
            view.Children.Add(labHistory);
            labNotice=LabText("",12,Accent);labNotice.Margin=new Thickness(0,10,0,4);
            labNotice.TextWrapping=TextWrapping.Wrap;
            view.Children.Add(labNotice);
            return view;
        }

        private StackPanel LabParameters()
        {
            var box=new StackPanel{Margin=new Thickness(15,13,15,15)};
            var header=new DockPanel();
            var open=MakeButton("打开素材库",LabText("素材库",12.5,Accent),Transparent,Hover,Transparent,56,27);
            open.Click+=delegate{Navigate("materials");};
            DockPanel.SetDock(open,Dock.Right);header.Children.Add(open);
            header.Children.Add(LabText("画笔参数",15,Ink));box.Children.Add(header);
            var nameField=new Border{Child=labName,CornerRadius=new CornerRadius(4),Background=Subtle,
                BorderThickness=new Thickness(1),BorderBrush=Transparent,Margin=new Thickness(0,8,0,10)};
            FieldMotion(nameField,labName);
            box.Children.Add(nameField);
            var colors=new DockPanel();
            labColor=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(4),Child=GuideIcons.Get("edit",Brushes.White,16)};
            var choose=MakeButton("选择试笔颜色",labColor,Surface,Hover,OutlineBrush,30,30);
            choose.Click+=delegate{
                using(var pick=new System.Windows.Forms.ColorDialog{FullOpen=true,
                    Color=System.Drawing.Color.FromArgb(labPen.Color|unchecked((int)0xff000000))})
                    if(pick.ShowDialog(new OwnerHandle(this))==System.Windows.Forms.DialogResult.OK)SetInkColor(pick.Color.ToArgb()&0xffffff);
            };
            DockPanel.SetDock(choose,Dock.Right);colors.Children.Add(choose);
            var swatches=new UniformGrid{Rows=1,Columns=5,MaxWidth=145,HorizontalAlignment=HorizontalAlignment.Left};
            foreach(int rgb in new[]{0x242636,0x465CD0,0x347E72,0xAD5076,0xCE633F})
            {
                var tile=new Border{Width=19,Height=19,CornerRadius=new CornerRadius(10),Background=ColorBrush(rgb)};
                var ring=new Border{Child=tile,CornerRadius=new CornerRadius(12),Padding=new Thickness(1),
                    BorderThickness=new Thickness(1),BorderBrush=Transparent};
                var b=MakeButton("选色 #"+rgb.ToString("X6"),ring,Transparent,Hover,Transparent,double.NaN,30);
                b.Padding=new Thickness(0);b.MinWidth=24;
                labSwatches.Add(rgb,b);
                b.Click+=delegate{SetInkColor(rgb);};swatches.Children.Add(b);
            }
            colors.Children.Add(swatches);box.Children.Add(colors);
            Parameter(box,"笔径",1,300,1," px",()=>labPen.Size,n=>labPen.Size=n);
            Parameter(box,"最小直径",0,100,1,"%",()=>labPen.Minimum,n=>labPen.Minimum=n);
            Parameter(box,"浓度",0,100,1,"%",()=>labPen.Density,n=>labPen.Density=n);
            Parameter(box,"硬度",0,100,1,"%",()=>labPen.Hardness,n=>labPen.Hardness=n);
            Parameter(box,"混色",0,100,1,"%",()=>labPen.Blend,n=>labPen.Blend=n);
            Parameter(box,"笔尖间距",1,200,1,"%",()=>labPen.Spacing,n=>labPen.Spacing=n);
            Parameter(box,"压感曲线",.3,3,.05,"×",()=>labPen.Pressure,n=>labPen.Pressure=n);
            var materials=new Grid{Margin=new Thickness(0,12,0,2)};
            materials.ColumnDefinitions.Add(new ColumnDefinition());materials.ColumnDefinitions.Add(new ColumnDefinition());
            labTip=MaterialPick("选择笔尖",false);labTexture=MaterialPick("选择纹理",true);
            labTip.Margin=new Thickness(0,0,4,0);labTexture.Margin=new Thickness(4,0,0,0);
            Grid.SetColumn(labTexture,1);materials.Children.Add(labTip);materials.Children.Add(labTexture);
            box.Children.Add(materials);
            Parameter(box,"纹理强度",0,100,1,"%",()=>labPen.Grain,n=>labPen.Grain=n);
            var hint=LabText("仅保存本地副本，原画笔不变。",11.5,Muted);
            hint.Margin=new Thickness(0,10,0,0);hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
            return box;
        }

        private static Brush ColorBrush(int rgb)
        {return new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));}

        private void SetInkColor(int value)
        {
            labPen.Color=value;RefreshInkColor();labOriginal=false;ApplyLabPen();MarkDraft();
        }
        private void RefreshInkColor()
        {
            // Keep every color sample exact. Only the selection ring transitions.
            labColor.Background=ColorBrush(labPen.Color);
            foreach(var item in labSwatches)
            {
                bool selected=item.Key==labPen.Color;
                Tint((Border)item.Value.Content,Border.BorderBrushProperty,selected?Accent:Transparent);
                AutomationProperties.SetItemStatus(item.Value,selected?"已选择":"");
            }
        }
        private Button MaterialPick(string title,bool texture)
        {
            var b=MakeButton(title,null,Subtle,Hover,Frame,double.NaN,36);
            b.Click+=delegate{PickMaterial(texture);};
            b.ToolTip=title+" · 右键可移除";
            var menu=ThemedMenu();
            var remove=new MenuItem{Header=texture?"移除纹理":"恢复圆形笔尖"};
            remove.Click+=delegate{
                var pen=labPen.Copy();
                if(texture){pen.Texture=null;pen.Grain=0;}else pen.Tip=null;
                SetLabRecipe(pen,false);
            };
            menu.Items.Add(remove);
            b.ContextMenu=menu;
            return b;
        }
        private static void MaterialCaption(Button button,string title,BitmapSource image)
        {
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            if(image!=null)row.Children.Add(new Border{Child=new Image{Source=image,Width=22,Height=22},
                Background=Brushes.White,Margin=new Thickness(0,0,5,0),CornerRadius=new CornerRadius(4)});
            row.Children.Add(LabText(title,12.5,Ink));button.Content=row;
        }
        private sealed class LabTrack : Track
        {
            private static RepeatButton Segment(Brush color,ICommand command)
            {
                var line=new FrameworkElementFactory(typeof(Border));
                line.SetValue(Border.BackgroundProperty,color);
                line.SetValue(Border.CornerRadiusProperty,new CornerRadius(2));
                line.SetValue(FrameworkElement.HeightProperty,4.0);
                line.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
                return new RepeatButton{Focusable=false,Command=command,
                    Template=new ControlTemplate(typeof(RepeatButton)){VisualTree=line}};
            }
            public LabTrack()
            {
                DecreaseRepeatButton=Segment(Accent,Slider.DecreaseLarge);
                IncreaseRepeatButton=Segment(Frame,Slider.IncreaseLarge);
                var area=new FrameworkElementFactory(typeof(Grid));
                area.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
                var circle=new FrameworkElementFactory(typeof(Border),"Knob");
                circle.SetValue(UIElement.IsHitTestVisibleProperty,false);
                circle.SetValue(FrameworkElement.WidthProperty,14.0);
                circle.SetValue(FrameworkElement.HeightProperty,14.0);
                circle.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
                circle.SetValue(Border.BackgroundProperty,Surface);
                circle.SetValue(Border.BorderBrushProperty,Accent);
                circle.SetValue(Border.BorderThicknessProperty,new Thickness(3));
                area.AppendChild(circle);
                Thumb=new Thumb{Width=14,Focusable=false,Cursor=Cursors.Hand,
                    Template=new ControlTemplate(typeof(Thumb)){VisualTree=area}};
                Thumb.MouseEnter+=delegate{UpdateKnob();};
                Thumb.MouseLeave+=delegate{UpdateKnob();};
                Thumb.DragStarted+=delegate{UpdateKnob();};
                Thumb.DragCompleted+=delegate{UpdateKnob();};
            }

            private void UpdateKnob()
            {
                // Only move the painted circle. Drag capture and slider coordinates
                // belong to the unchanged thumb, including for tablet input.
                var knob=Thumb.Template.FindName("Knob",Thumb) as Border;
                if(knob==null)return;
                bool held=Thumb.IsDragging,hot=Thumb.IsMouseOver;
                Tint(knob,Border.BackgroundProperty,held?Accent:hot?AccentSoft:Surface,100);
                var scale=knob.RenderTransform as ScaleTransform;
                if(scale==null)
                {
                    knob.RenderTransformOrigin=new Point(.5,.5);
                    knob.RenderTransform=scale=new ScaleTransform();
                }
                double from=scale.ScaleX,target=held?1.22:hot?1.12:1;
                scale.ScaleX=scale.ScaleY=target;
                if(MotionEnabled&&knob.IsVisible)
                {
                    Ease(scale,ScaleTransform.ScaleXProperty,from,target,held?90:155);
                    Ease(scale,ScaleTransform.ScaleYProperty,from,target,held?90:155);
                }
                else
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                }
            }
        }
        private void Parameter(Panel parent,string label,double min,double max,double tick,string unit,Func<double> read,Action<double> write)
        {
            var line=new DockPanel{Margin=new Thickness(0,10,0,0)};
            var value=LabText("",12.5,Accent);
            DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);line.Children.Add(LabText(label,12.5,Ink));
            parent.Children.Add(line);
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=tick,SmallChange=tick,LargeChange=tick*5,
                IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,Height=22,Foreground=Accent,Background=Subtle};
            var track=new FrameworkElementFactory(typeof(LabTrack),"PART_Track");
            var area=new FrameworkElementFactory(typeof(Grid));
            area.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            area.AppendChild(track);
            slider.Template=new ControlTemplate(typeof(Slider)){VisualTree=area};
            AutomationProperties.SetName(slider,label);
            slider.ValueChanged+=delegate{
                value.Text=slider.Value.ToString("0.##",CultureInfo.InvariantCulture)+unit;
                if(labLoading)return;
                write(slider.Value);labOriginal=false;
                if(!penDelay.IsEnabled)penDelay.Start();
                MarkDraft();
            };
            labParameterViews.Add(delegate{
                slider.Value=read();value.Text=read().ToString("0.##",CultureInfo.InvariantCulture)+unit;
            });
            parent.Children.Add(slider);
        }

        private void ApplyPenTick(object sender,EventArgs e){ApplyLabPen();}
        private void ApplyLabPen()
        {
            penDelay.Stop();
            if(labPad==null)return;
            labPad.Recipe=labOriginal?labBase:labPen;
            if(showingOriginal==labOriginal)return;
            showingOriginal=labOriginal;
            labBefore.Content=BrushCommandLabel("compare",labOriginal?"看修改":"看原版",labOriginal?Accent:Ink);
            Tint(labBefore,Control.BackgroundProperty,labOriginal?AccentSoft:Surface);
            AutomationProperties.SetItemStatus(labBefore,labOriginal?"原版":"修改版");
        }
        private void SetLabRecipe(InkRecipe value,bool asBase)
        {
            bool restore=labLoading;labLoading=true;labOriginal=false;labPen=value.Copy();
            if(asBase)labBase=labPen.Copy();
            foreach(var update in labParameterViews)update();
            RefreshInkColor();
            MaterialCaption(labTip,"笔尖",labPen.Tip);MaterialCaption(labTexture,"纹理",labPen.Texture);
            ApplyLabPen();labLoading=restore;MarkDraft();
        }
        private void PadChanged(){labPreset=-1;RefreshLabPad();MarkDraft();}
        private void RefreshLabPad()
        {
            labStatus.Text=labPad.Status;
            labUndo.IsEnabled=labPad.CanUndo;labKeep.IsEnabled=labPlay.IsEnabled=labPad.HasInk;
            for(int i=0;i<labModes.Count;i++)BrushTab(labModes[i],i==labPreset);
        }
        private void MarkDraft()
        {
            if(labLoading||labPad==null)return;
            labDirty=true;draftDelay.Stop();draftDelay.Start();
        }
        private void DraftTick(object sender,EventArgs e){SaveDraft();}
        internal bool SaveDraft()
        {
            draftDelay.Stop();
            if(!labDirty||labPad==null)return true;
            try
            {
                LabStorage.Store(LabStorage.Draft,labName.Text,labPen,labPad.Serialize());
                labDirty=false;return true;
            }
            catch(Exception e){LabTell("未保存草稿。"+e.GetBaseException().Message,true);return false;}
        }
        private void DiscardLabView()
        {
            penDelay.Stop();draftDelay.Stop();
            draftDelay.Tick-=DraftTick;penDelay.Tick-=ApplyPenTick;
            if(labPad!=null)labPad.Changed-=PadChanged;
            sections["lab"].View=null;labPad=null;labDirty=labLoading=labOriginal=false;labPreset=-1;
            labParameterViews.Clear();labModes.Clear();labSwatches.Clear();showingOriginal=null;
        }
        private void LabTell(string text,bool error=false)
        {
            labNotice.Foreground=error?Danger:Accent;
            labNotice.Text=text;Appear(labNotice,150,.65);
        }
        private void SaveLocalPen()
        {
            if(String.IsNullOrWhiteSpace(labName.Text)){labName.Focus();LabTell("请填写画笔名称。",true);return;}
            try
            {
                LabStorage.Store(LabStorage.NewFile(LabStorage.Pens),labName.Text,labPen,"");
                ResetMaterialLibrary(LocalPensTab);
                labBase=labPen.Copy();labOriginal=false;ApplyLabPen();
                if(SaveDraft())LabTell("已保存至「素材库 · 本地画笔」，保留之前的版本。");
                else labNotice.Text="本地画笔已保存。"+labNotice.Text;
            }
            catch(Exception e){LabTell("保存失败。"+e.GetBaseException().Message,true);}
        }
        private void ExportPad()
        {
            var save=new SaveFileDialog{Title="导出试笔图",Filter="PNG 图片|*.png",FileName="试笔图.png",OverwritePrompt=true};
            if(save.ShowDialog(this)!=true)return;
            try{ApplyLabPen();BrushExchange.SavePng(save.FileName,labPad.Snapshot());LabTell("已导出完整试笔图。");}
            catch(Exception e){LabTell(e.GetBaseException().Message,true);}
        }
        private void SaveGesture()
        {
            if(!labPad.HasInk)return;
            try
            {
                string title=labName.Text.Trim();
                if(title.Length>12)title=title.Substring(0,12);
                LabStorage.SavePath((title.Length==0?"运笔":title)+" · "+DateTime.Now.ToString("HH:mm:ss"),labPad.Serialize());
                ShowPaths();LabTell("运笔已保存。打开其他画笔，点下方轨迹即可重播。");
            }
            catch(Exception e){LabTell(e.GetBaseException().Message,true);}
        }
        private void ShowPaths()
        {
            labHistory.Children.Clear();
            var paths=LabStorage.Paths();
            if(paths.Count==0)
            {
                var hint=LabText("在上方直接画一笔，再点「保存运笔」。可用同一笔迹比较不同画笔。",12.5,Muted);
                hint.TextWrapping=TextWrapping.Wrap;hint.MaxWidth=340;
                labHistory.Children.Add(new Border{Background=Subtle,CornerRadius=new CornerRadius(4),Padding=new Thickness(12),Child=hint});
            }
            foreach(var item in paths)
            {
                var line=new DockPanel();
                var preview=new Image{Width=58,Height=29,Stretch=Stretch.Uniform};
                line.Children.Add(new Border{Background=Brushes.White,Width=62,Child=preview,Margin=new Thickness(0,0,8,0)});
                var title=LabText(item.Name,12,Ink);title.MaxWidth=105;line.Children.Add(title);
                var use=MakeButton("载入运笔 "+item.Name,line,Surface,Hover,Frame,185,44);
                use.Margin=new Thickness(0,0,7,7);use.ToolTip=item.Name+" · 右键删除";
                use.Click+=delegate{labPad.Restore(item.Data);if(MotionEnabled)labPad.Replay();};
                var menu=ThemedMenu();var remove=new MenuItem{Header="删除此运笔"};
                remove.Click+=delegate{
                    if(MessageBox.Show(this,"删除运笔「"+item.Name+"」？","SAITRI",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                    try{File.Delete(item.FileName);ShowPaths();}catch(Exception e){LabTell(e.Message,true);}
                };
                menu.Items.Add(remove);use.ContextMenu=menu;
                labHistory.Children.Add(use);
                PathThumbnail(preview,item);
            }
        }
        private static async void PathThumbnail(Image image,LabItem item)
        {
            try{image.Source=await Task.Run(()=>StrokePad.Preview(new InkRecipe{Size=26},item.Data));}
            catch(Exception){image.ToolTip="轨迹缩略图不可用";}
        }
        private bool HandleLabKey(Key key,ModifierKeys mods)
        {
            if(key==Key.S&&mods==ModifierKeys.Control){SaveLocalPen();return true;}
            if(labName.IsKeyboardFocusWithin)return false;
            if(key==Key.Z&&mods==ModifierKeys.Control){labPad.Undo();return true;}
            if(key==Key.Space&&mods==ModifierKeys.None&&labPad.IsKeyboardFocused){labPad.Replay();return true;}
            return false;
        }
        private void OpenLab(string name,InkRecipe recipe)
        {
            Navigate("lab");
            // A failed autosave leaves the previous draft in this cached view.
            if(!SaveDraft())return;
            labName.Text=name;
            SetLabRecipe(recipe,true);
            if(!labPad.HasInk)labPad.Pattern(0);
            LabTell("已载入「"+name+"」的本地副本。");
        }
        private async void OpenSaiLab(SaiTool tool,BrushStudy study)
        {
            var profile=galleryProfile;
            try
            {
                var ink=await Task.Run(()=>LabStorage.FromSai(profile,tool,study));
                if(currentPage=="brushes"&&DrawingApps.IsSai&&profile==galleryProfile)
                    OpenLab(tool!=null?tool.Name:study.Name,ink);
            }
            catch(Exception e){BrushMessage(e.GetBaseException().Message);}
        }
    }
}
