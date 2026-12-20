using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // A local picker only. Choosing a key never sends input to the host.
        private sealed class SaiKeyPad : StackPanel
        {
            private readonly Dictionary<int,Button> faces = new Dictionary<int,Button>();
            private readonly Dictionary<int,List<string>> owners = new Dictionary<int,List<string>>();
            private readonly Action<int> choose;
            private int flags, current, candidate;
            private const int Ctrl = 1<<16, Alt = 1<<17, Shift = 1<<18;

            internal SaiKeyPad(Action<int> choose)
            {
                this.choose = choose;
                Margin = new Thickness(0,13,0,0);
                var caption = new DockPanel { Margin = new Thickness(0,0,0,6) };
                var legend = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(legend,Dock.Right);
                caption.Children.Add(legend);
                Legend(legend,Accent,"当前");
                Legend(legend,CatalogFill,"已知占用");
                legend.ToolTip = "按工具、分组、手册及已保存映射标记，未收录的 SAI2 命令仍可能占用按键。";
                var captionText = Label("点选键位",12.5,Muted,FontWeights.Medium);
                captionText.ToolTip = "点击已占用的键可定位工具。先点录入可直接指定新键。";
                caption.Children.Add(captionText);
                Children.Add(caption);
                var pad = new StackPanel { Width = 440 };
                var box = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = pad };
                Children.Add(box);
                Row(pad,Enumerable.Range(0x70,11).ToArray(),40);
                Row(pad,"1234567890".Select(c=>(int)c).ToArray(),40);
                Row(pad,"QWERTYUIOP".Select(c=>(int)c).ToArray(),40);
                Row(pad,"ASDFGHJKL".Select(c=>(int)c).ToArray(),40);
                Row(pad,"ZXCVBNM".Select(c=>(int)c).Concat(new[]{0xbc,0xbe,0xbf}).ToArray(),40);
                var last = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                last.Children.Add(Face(Ctrl,"Ctrl",66));
                last.Children.Add(Face(Shift,"Shift",74));
                last.Children.Add(Face(Alt,"Alt",58));
                foreach (int code in new[]{ 0xdb,0xdd,0xbd,0xbb }) last.Children.Add(Face(code,SaiProfile.KeyName(code),40));
                pad.Children.Add(last);
            }

            private static void Legend(Panel panel,Brush color,string name)
            {
                panel.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(3),
                    Width = 6, Height = 6, Margin = new Thickness(11,0,5,0) });
                panel.Children.Add(Label(name,11.5,Muted,FontWeights.Normal));
            }

            private void Row(Panel parent,int[] keys,double width)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                foreach (int code in keys) row.Children.Add(Face(code,SaiProfile.KeyName(code),width));
                parent.Children.Add(row);
            }

            private Button Face(int code,string name,double width)
            {
                var panel = new Grid();
                panel.Children.Add(Label(name,code >= 0x70 && code <= 0x7b ? 11.5 : 13,Ink,FontWeights.SemiBold));
                panel.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
                    Width = 9, Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(0,0,0,-4) });
                var button = MakeButton("选键 " + name,panel,Surface,Hover,Frame,width-4,29);
                button.Margin = new Thickness(2);
                button.Focusable = false;
                button.IsTabStop = false;
                button.Click += delegate {
                    if (code >= Ctrl)
                    {
                        flags ^= code;
                        if (candidate > 0) choose(flags | (candidate & 255));
                        else Draw();
                    }
                    else choose(flags | code);
                };
                faces.Add(code,button);
                return button;
            }

            private void AddOwner(int key,string name)
            {
                if (key <= 0) return;
                List<string> names;
                if (!owners.TryGetValue(key,out names)) owners[key] = names = new List<string>();
                if (!names.Contains(name)) names.Add(name);
            }

            internal void LoadKeys(IEnumerable<SaiKeyTarget> tools)
            {
                owners.Clear();
                foreach (var tool in tools) AddOwner(tool.Key,tool.Name);
                foreach (var row in GuideData.Search("")) AddOwner(row.Chord,row.Title);
                foreach (var item in SaiKeySync.Entries.Where(e => e.Active))
                {
                    AddOwner(item.After,item.Name);
                    if (item.Id == 0) AddOwner(item.Before,item.Name);
                }
            }

            internal void ShowKeys(int oldKey,int nextKey)
            {
                current = oldKey;
                candidate = nextKey;
                flags = nextKey > 0 ? (nextKey & ~255) : 0;
                Draw();
            }

            private void Draw()
            {
                foreach (var pair in faces)
                {
                    var b = pair.Value;
                    var children = ((Grid)b.Content).Children;
                    var text = (TextBlock)children[0];
                    var bar = (Border)children[1];
                    bool modifier = pair.Key >= Ctrl;
                    int key = flags | pair.Key;
                    bool selected = modifier ? (flags & pair.Key) != 0 : candidate == key;
                    bool original = !modifier && current == key;
                    List<string> names;
                    owners.TryGetValue(key,out names);
                    b.Background = selected ? Primary : original ? AccentSoft : Surface;
                    b.BorderBrush = selected ? Primary : original ? Halo : Frame;
                    text.Foreground = selected ? OnPrimary : original ? Accent : Ink;
                    bar.Background = modifier || names == null || selected ? Transparent : original ? Accent : CatalogFill;
                    string hint = modifier ? "切换 " + text.Text : SaiKeyBinding.Label(key) +
                        (names == null ? "" : " · " + String.Join(" / ",names.Take(4)));
                    b.ToolTip = hint;
                    AutomationProperties.SetItemStatus(b,hint);
                }
            }
        }
    }
}
