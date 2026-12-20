using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private List<SaiTool> orderedBrushes;
        private HashSet<int> activeBrushIds, duplicateBrushes;
        private Dictionary<int,string[]> brushTags;
        private readonly Dictionary<int,string> tagKeys=new Dictionary<int,string>();
        private bool searchQueued;

        private void IndexBrushes()
        {
            searchQueued=false;
            movingBrush=null;
            ClearInsertion();
            tagKeys.Clear();
            if(galleryProfile==null)
            {
                orderedBrushes=null; activeBrushIds=null; duplicateBrushes=null; brushTags=null;
                return;
            }
            orderedBrushes=BrushShelf.Arranged(galleryProfile);
            activeBrushIds=new HashSet<int>(orderedBrushes.Select(t=>t.Id));
            brushTags=BrushShelf.TagIndex(galleryProfile);
            foreach(int id in brushTags.Keys)IndexTags(id);
            duplicateBrushes=null;
        }

        private void IndexTags(int id)
        {
            string[] tags;
            if(!brushTags.TryGetValue(id,out tags)){tagKeys.Remove(id);return;}
            tagKeys[id]=GuideData.Normalize("#"+String.Join(" #",tags))+" ";
        }

        private string PersonalCaption(SaiTool tool)
        {
            string[] tags;
            string title=tool.Group+"  ·  "+ToolSize(tool);
            return brushTags.TryGetValue(tool.Id,out tags)?"#"+String.Join("  #",tags)+"  ·  "+title:title;
        }

        // Collapse a burst of IME text changes into a single gallery update.
        private void QueueBrushSearch()
        {
            if(orderedBrushes.Count<256){PopulateCustomCards();return;}
            if(searchQueued)return;
            searchQueued=true;
            var field=customSearch;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                if(searchQueued&&field==customSearch)PopulateCustomCards();
            }));
        }

        private void ToggleDuplicateFilter()
        {
            SelectShelf(ShelfFilter.Duplicates,null);
            LoadDuplicateFilter();
        }

        private async void LoadDuplicateFilter()
        {
            if(shelfFilter!=ShelfFilter.Duplicates||duplicateBrushes!=null)return;
            var profile=galleryProfile;
            var repeated=await Task.Run(()=>BrushDuplicates.Find(profile));
            if(profile!=galleryProfile||duplicateBrushes!=null)return;
            duplicateBrushes=repeated;
            if(shelfFilter==ShelfFilter.Duplicates)UpdateBrushResults(true);
        }

        private static Border OrganizePanel(StackPanel content)
        {
            return new Border{Width=308,Padding=new Thickness(14),Child=content,CornerRadius=new CornerRadius(7),
                BorderBrush=OutlineBrush,BorderThickness=new Thickness(1),Background=Surface};
        }

        private static TextBlock OrganizerHint(string text)
        {
            var hint=Label(text,12,Muted,FontWeights.Normal);
            hint.TextWrapping=TextWrapping.Wrap;
            hint.Margin=new Thickness(2,6,2,9);
            return hint;
        }

        private static Button OrganizerAction(string title,string icon,Action run)
        {
            var button=MakeButton(title,BrushCommandLabel(icon,title,Ink),Transparent,Hover,Transparent,double.NaN,32);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Padding=new Thickness(7,0,7,0);
            button.Click+=delegate{run();};
            return button;
        }

        private IEnumerable<string> TagNames()
        {
            return brushTags.Where(pair=>activeBrushIds.Contains(pair.Key)).SelectMany(pair=>pair.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name=>name,StringComparer.CurrentCultureIgnoreCase);
        }

        private static FrameworkElement TagsPanel(TextBox input,IEnumerable<string> tags,bool filter)
        {
            var bar=new WrapPanel();
            foreach(var tag in tags)
            {
                var caption=LabText("#"+tag,12.5,Accent);
                var chip=MakeButton((filter?"筛选标签 ":"切换标签 ")+tag,caption,Transparent,Hover,Frame,double.NaN,27);
                chip.Padding=new Thickness(8,0,8,0);
                chip.Margin=new Thickness(0,0,5,5);
                chip.MaxWidth=244;
                chip.ToolTip=tag;
                Func<IEnumerable<string>> parts=()=>input.Text.Split(new[]{' ', '，', ',', '、', '　'},StringSplitOptions.RemoveEmptyEntries);
                var token=filter?"#"+tag:tag;
                Func<string,bool> same=word=>String.Equals(word.TrimStart('#','＃'),tag,StringComparison.OrdinalIgnoreCase)&&
                    (!filter||word.StartsWith("#")||word.StartsWith("＃"));
                Action refresh=delegate{
                    bool on=parts().Any(same);
                    BrushChoice(chip,on);
                    caption.Foreground=on?Accent:Muted;
                    AutomationProperties.SetItemStatus(chip,on?"已选择":"");
                };
                chip.Click+=delegate{
                    var terms=parts().ToList();
                    if(terms.Any(same))terms.RemoveAll(t=>same(t));
                    else terms.Add(token);
                    input.Text=String.Join(" ",terms);
                    input.CaretIndex=input.Text.Length;
                };
                // Detach as soon as the popup is dismissed. The search box lives
                // on the page for the entire session, the chips only in a popup.
                TextChangedEventHandler update=delegate{refresh();};
                chip.Loaded+=delegate{input.TextChanged+=update;refresh();};
                chip.Unloaded+=delegate{input.TextChanged-=update;};
                bar.Children.Add(chip);
            }
            return new ScrollViewer{Content=bar,MaxHeight=124,Focusable=false,Margin=new Thickness(2,4,0,5),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        }

        private FrameworkElement Organizer(Action close)
        {
            var profile=galleryProfile;
            var box=new StackPanel();
            box.Children.Add(LabText("标签筛选",15,Ink));
            var tags=TagNames().ToList();
            if(tags.Count==0)box.Children.Add(OrganizerHint("右键画笔，选「编辑标签」添加常用分类。"));
            else
            {
                box.Children.Add(OrganizerHint("可同时选择多个标签，再次点击即可移除。"));
                box.Children.Add(TagsPanel(customSearch,tags,true));
            }
            var repeat=OrganizerAction(shelfFilter==ShelfFilter.Duplicates?"取消重复筛选":"筛选重复画笔","compare",delegate{
                close();ToggleDuplicateFilter();
            });
            repeat.ToolTip="显示绘制参数相同或仅笔径不同的画笔，忽略同一支笔的链接。";
            box.Children.Add(repeat);
            var reset=OrganizerAction("恢复画笔库原顺序","undo",delegate{
                if(!BrushShelf.ResetLayout(profile)){BrushMessage(BrushShelf.Error);return;}
                orderedBrushes=BrushShelf.Arranged(profile);
                close();PopulateCustomCards();
            });
            reset.IsEnabled=BrushShelf.HasLayout(profile);
            reset.Opacity=reset.IsEnabled?1:.55;
            box.Children.Add(reset);
            box.Children.Add(OrganizerHint("拖动卡片调整顺序。收藏和画笔集可单独排序，最近使用按时间排列。仅影响 SAITRI。"));
            box.Children.Add(new Border{Height=1,Background=Frame,Margin=new Thickness(1,1,1,6)});
            box.Children.Add(OrganizerAction("备份与恢复","restore",delegate{close();OpenBrushMaintenance(profile,null);}));
            return OrganizePanel(box);
        }

        private FrameworkElement EditTags(SaiTool tool,Action close)
        {
            var profile=galleryProfile;
            var box=new StackPanel();
            string[] tags;
            brushTags.TryGetValue(tool.Id,out tags);
            var field=AddEntryField(box,"编辑标签  ·  "+tool.Name,"画笔标签",tags==null?"":String.Join(" ",tags));
            var hint=OrganizerHint("用空格或逗号分隔，清空后保存可移除全部标签。");
            box.Children.Add(hint);
            box.Children.Add(TagsPanel(field,TagNames(),false));
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            Action save=delegate{
                if(profile!=galleryProfile){close();return;}
                if(!BrushShelf.SetTags(profile,tool,field.Text)){hint.Text=BrushShelf.Error;hint.Foreground=Danger;return;}
                close();
                brushTags=BrushShelf.TagIndex(profile);
                IndexTags(tool.Id);
                foreach(var card in customButtons.Where(pair=>pair.Key.Id==tool.Id))
                    ((BrushCardLayout)card.Value.Content).Describe(PersonalCaption(card.Key));
                if(customSearch.Text.Length>0)UpdateBrushResults(true);
            };
            field.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter){e.Handled=true;save();}
            };
            row.Children.Add(ProfileButton("取消",62,false,close));
            var confirm=ProfileButton("保存标签",88,true,save);
            confirm.Margin=new Thickness(8,0,0,0);
            row.Children.Add(confirm);
            box.Children.Add(row);
            return OrganizePanel(box);
        }
    }
}
