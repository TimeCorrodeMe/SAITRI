using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class GuideWindow
    {
        private static readonly Brush keyFace=ThemeBrush("#F5F9FA","#24354D");
        private static readonly Brush keyRim=ThemeBrush("#BBCFD2","#425771");

        private static Border QuickKey(string title)
        {
            var text=Label(title,title.Length==1?15:12.5,Accent,FontWeights.SemiBold);
            text.FontFamily=QuickKeyFont;
            text.VerticalAlignment=VerticalAlignment.Center;
            text.HorizontalAlignment=HorizontalAlignment.Center;
            text.TextTrimming=TextTrimming.CharacterEllipsis;
            return new Border{Child=text,MinWidth=31,MaxWidth=132,Height=31,
                Padding=new Thickness(6,0,6,0),CornerRadius=new CornerRadius(6),
                BorderThickness=new Thickness(1,1,1,2.5),RenderTransform=new TranslateTransform()};
        }

        // Split only recognized modifiers. A literal '+' or 'NumPad+' is a
        // complete final key. Keep unfamiliar user-defined labels verbatim.
        private static StackPanel QuickChord(string value)
        {
            var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,
                ToolTip=value};
            AutomationProperties.SetName(group,value);
            string last=value;
            int chord;
            if(value.Length>1&&ShortcutUsage.TryParseChord(value,out chord))
            {
                while(group.Children.Count<6)
                {
                    var part=Regex.Match(last,@"^(Ctrl|Control|Ctl|Alt|Shift|Win|Windows)(?:\s*[+＋]\s*|\s+)(.+)$",
                        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                    if(!part.Success)break;
                    group.Children.Add(QuickKey(part.Groups[1].Value));
                    var plus=Label("+",12,Muted,FontWeights.Normal);
                    plus.Width=13;
                    plus.TextAlignment=TextAlignment.Center;
                    plus.VerticalAlignment=VerticalAlignment.Center;
                    group.Children.Add(plus);
                    last=part.Groups[2].Value;
                }
            }
            group.Children.Add(QuickKey(last));
            if(group.Children.Count>1)
            {
                group.Measure(new Size(Double.PositiveInfinity,31));
                if(group.DesiredSize.Width>132)
                {
                    group.Children.Clear();
                    group.Children.Add(QuickKey(value.Replace(" + ","+")));
                }
            }
            group.Margin=new Thickness(8,0,0,0);
            return group;
        }

        private void KeyState(StackPanel group,bool active,bool hover)
        {
            int index=0;
            foreach(var part in group.Children)
            {
                var cap=part as Border;
                if(cap==null)continue;
                cap.Background=active?Primary:keyFace;
                cap.BorderBrush=active?FocusRing:keyRim;
                ((TextBlock)cap.Child).Foreground=active?OnPrimary:Accent;
                EaseGuide(cap.RenderTransform,TranslateTransform.YProperty,hover?-2:0,hover?115:145,index++*23);
            }
        }
    }
}
