using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // Session-only controls. None of these write the selected brush or draft.
        private sealed class BenchControls : Grid
        {
            private readonly Slider size,response;
            private readonly Border pigment,ground;
            private readonly Action changed;
            private readonly StudioWindow owner;
            private bool setting;
            private int ink=-1,paper=-1;
            private string scene="";

            internal BenchControls(StudioWindow host,Action update)
            {
                owner=host;changed=update;
                Margin=new Thickness(6,9,6,0);
                ColumnDefinitions.Add(new ColumnDefinition());
                ColumnDefinitions.Add(new ColumnDefinition());
                ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                size=Control(0,"笔径",0,180,1,0,v=>v==0?"各自笔径":v+" px");
                size.ToolTip="拖到最左端保留每支笔的笔径，向右拖可统一笔径。";
                response=Control(1,"压感",.4,2.2,.05,1,v=>v==1?"线性":(v<1?"偏轻 ":"偏重 ")+v.ToString("0.00"));
                response.ToolTip="偏轻更容易画出粗线，偏重需要更用力。只改变输入压力，恒压鼠标不受影响。";
                var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                pigment=Chip(row,"笔色",false);
                ground=Chip(row,"底纸",true);
                var reset=MakeButton("重置试笔参数",Label("重置",12.5,Muted,FontWeights.Medium),
                    Transparent,Hover,Transparent,48,31);
                reset.ToolTip="恢复各自笔径、线性压感与场景配色";
                reset.Click+=delegate{
                    setting=true;
                    size.Value=0;response.Value=1;ink=paper=-1;
                    setting=false;
                    Refresh();changed();
                };
                row.Children.Add(reset);
                SetColumn(row,2);
                Children.Add(row);
                Refresh();
            }

            private Slider Control(int column,string label,double min,double max,double tick,double initial,Func<double,string> format)
            {
                var row=new StackPanel{Margin=new Thickness(0,0,18,0)};
                var head=new DockPanel();
                var value=Label(format(initial),12,Accent,FontWeights.Medium);
                DockPanel.SetDock(value,Dock.Right);
                head.Children.Add(value);
                head.Children.Add(Label(label,12,Muted,FontWeights.Medium));
                row.Children.Add(head);
                var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=tick,SmallChange=tick,LargeChange=5*tick,
                    Value=initial,IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,Height=22};
                var track=new FrameworkElementFactory(typeof(LabTrack),"PART_Track");
                var area=new FrameworkElementFactory(typeof(Grid));
                area.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
                area.AppendChild(track);
                slider.Template=new ControlTemplate(typeof(Slider)){VisualTree=area};
                AutomationProperties.SetName(slider,"试笔"+label);
                slider.ValueChanged+=delegate{
                    value.Text=format(Math.Round(slider.Value,2));
                    if(!setting)changed();
                };
                row.Children.Add(slider);
                SetColumn(row,column);Children.Add(row);
                return slider;
            }

            private Border Chip(Panel row,string label,bool isPaper)
            {
                var chip=new Border{Height=16,Width=16,CornerRadius=new CornerRadius(4),BorderBrush=Frame,
                    BorderThickness=new Thickness(1),Margin=new Thickness(0,0,6,0)};
                var body=new StackPanel{Orientation=Orientation.Horizontal};
                body.Children.Add(chip);
                body.Children.Add(Label(label,12.5,Ink,FontWeights.Medium));
                var b=MakeButton("选择试笔"+label,body,Surface,Hover,Frame,70,31);
                b.Margin=new Thickness(0,0,6,0);
                b.ToolTip="点选"+label+"，右键恢复场景默认值";
                b.Click+=delegate{
                    int rgb=isPaper?PaperColor:InkColor;
                    using(var pick=new System.Windows.Forms.ColorDialog{FullOpen=true,
                        Color=System.Drawing.Color.FromArgb(rgb|unchecked((int)0xff000000))})
                    {
                        if(pick.ShowDialog(new OwnerHandle(owner))!=System.Windows.Forms.DialogResult.OK)return;
                        rgb=pick.Color.ToArgb()&0xffffff;
                    }
                    if(isPaper)paper=rgb;else ink=rgb;
                    Refresh();changed();
                };
                b.PreviewMouseRightButtonUp+=(s,e)=>{
                    if(isPaper)paper=-1;else ink=-1;
                    Refresh();changed();e.Handled=true;
                };
                row.Children.Add(b);
                return chip;
            }

            private int InkColor { get { return ink>=0?ink:BenchScene.DefaultInk(scene); } }
            private int PaperColor { get { return paper>=0?paper:scene=="肤色"?0xffdfc8:
                scene=="衣褶"?0xf0f2fa:scene=="眼线"?0xffede6:0xfafafb; } }

            private void Refresh()
            {
                pigment.Background=ColorBrush(InkColor);
                ground.Background=ColorBrush(PaperColor);
            }

            internal BenchScene Select(BrushPath preset,string data)
            {
                scene=preset==null?"":preset.Name;
                Refresh();
                return new BenchScene(preset,data,(int)size.Value,Math.Round(response.Value,2),InkColor,paper);
            }
        }

        private static ScrollViewer BenchDifferences(List<Comparison> items)
        {
            var body=new StackPanel{Margin=new Thickness(16,13,18,12)};
            var name=Label(String.Join("    ·    ",items.Select(i=>i.Name)),14,Ink,FontWeights.SemiBold);
            name.TextWrapping=TextWrapping.Wrap;
            body.Children.Add(name);
            var note=Label("按上方顺序列出原始参数，试笔台的临时调整不会改动画笔。",12,Muted,FontWeights.Normal);
            note.Margin=new Thickness(0,6,0,10);
            note.TextWrapping=TextWrapping.Wrap;
            body.Children.Add(note);
            IEnumerable<string> lines;
            if(items[0].Tool!=null)lines=BrushDuplicates.Differences(items.Select(i=>i.Tool).ToList());
            else
            {
                var native=items.Select(i=>MeasuredBrush.Recipes[i.Study.Index]).ToList();
                var rows=new List<string>();
                Action<string,IEnumerable<string>> add=(key,values)=>{
                    var list=values.ToArray();
                    if(list.Distinct().Count()>1)rows.Add(key+"　"+String.Join("　·　",list));
                };
                add("笔径",items.Select(i=>i.Study.Size));
                add("最小直径",native.Select(n=>n.Value("minsize")+"%"));
                add("浓度",native.Select(n=>n.Value("curdens")+"%"));
                add("最低浓度",native.Select(n=>n.Value("dnprsf")==0?"固定":n.Value("mindens")+"%"));
                add("硬度",native.Select(n=>n.Value("hardness").ToString()));
                add("混色",native.Select(n=>n.Kind=="water"||n.Kind=="brush"?n.Value("blend").ToString():"—"));
                add("配方",items.Select(i=>i.Study.Recipe));
                lines=rows;
            }
            foreach(var row in lines.DefaultIfEmpty("没有发现参数差异。"))
            {
                var text=Label(row,13,Ink,FontWeights.Normal);
                text.TextWrapping=TextWrapping.Wrap;
                body.Children.Add(new Border{BorderBrush=Frame,BorderThickness=new Thickness(0,1,0,0),
                    Child=text,Padding=new Thickness(0,9,0,9)});
            }
            return new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Surface,Margin=new Thickness(6,10,6,6)};
        }
    }
}
