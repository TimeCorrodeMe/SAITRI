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
        private sealed partial class SaiKeySheet
        {
            private StackPanel conflictBox;
            private Button exchange;
            private SaiKeyPlan swap;

            private static bool IsGrouped(SaiKeyBinding item)
            {
                if (item == null) return false;
                var waiting = SaiKeySync.Waiting;
                if (waiting != null) return waiting.Moves.Contains(item) || waiting.Live.Contains(item);
                var previous = SaiKeySync.Previous;
                return previous != null && item.Mode == KeyMode.Applied && previous.Moves.Any(item.SameSlot);
            }

            private List<SaiKeyTarget> Occupants(int key)
            {
                var all = SaiKeyTarget.List(profile).ToList();
                var owners = all.Where(t=>t.Key == key && (selected == null || t.Id != selected.Id)).ToList();
                foreach (var item in SaiKeySync.Entries.Where(e=>e.Active && (e.After == key || (e.Id==0 && e.Before==key))))
                {
                    if (item == existing) continue;
                    var match = item.Id == 0 ? SaiKeyTarget.Command(item.Name,item.Before) :
                        all.FirstOrDefault(t=>t.Matches(item));
                    if (match != null && !owners.Any(t=>t.Matches(item))) owners.Add(match);
                }
                return owners;
            }

            private void Jump(SaiKeyTarget target)
            {
                SetSection(0);
                building = true;
                filter.Clear();
                building = false;
                commandMode = target.Id == 0;
                selected = target;
                existing = null;
                Rebuild();
                var match = targets.FirstOrDefault(t=>t.Id==target.Id && t.Name==target.Name &&
                    (t.Id!=0 || t.Key==target.Key));
                if (match != null)
                {
                    list.SelectedItem = match;
                    list.ScrollIntoView(match);
                    Select(match);
                    list.Focus();
                }
            }

            // With the recorder idle, an occupied key is also a shortcut to
            // the other tool. Keep the first key in the proposed exchange.
            private void PickKey(int chord)
            {
                if (!commandMode && selected != null && !recording && proposed < 0 && chord != original)
                {
                    var owners = Occupants(chord);
                    if (owners.Count == 1)
                    {
                        var first = selected;
                        bool offer = owners[0].Key == chord && SaiKeySync.OfferSwap(first,owners[0]) != null;
                        Jump(owners[0]);
                        if (offer) ChooseKey(first.Key);
                        return;
                    }
                }
                ChooseKey(chord);
            }

            private void ShowConflict(bool unchanged,string failure,bool busy)
            {
                swap = null;
                exchange.Visibility = Visibility.Collapsed;
                accept.Visibility = Visibility.Visible;
                if (conflictBox == null) return;
                conflictBox.Children.Clear();
                conflictBox.Visibility = Visibility.Collapsed;
                if (unchanged && IsGrouped(existing) && SaiKeySync.Waiting != null && failure == null)
                {
                    message.Foreground = Muted;
                    message.Text = "「" + SaiKeySync.Waiting.Name + "」已排队，退出 SAI2 后一起写入。";
                    accept.IsEnabled = false;
                    ((TextBlock)((StackPanel)accept.Content).Children[0]).Text = "等待同步";
                    AutomationProperties.SetName(accept,"等待同步");
                }
                if (profile == null || unchanged || recording || proposed <= 0 || proposed == original || busy) return;
                if(OrbitBook.For(false).Conflict(proposed)!=null)
                {
                    var jump=ActionButton("前往环形选笔","orbit",140,false,delegate{
                        owner.CloseSaiKeys();owner.Navigate("orbit");
                    });
                    jump.HorizontalAlignment=HorizontalAlignment.Left;
                    jump.Margin=new Thickness(0,5,0,0);
                    conflictBox.Children.Add(jump);
                    conflictBox.Visibility=Visibility.Visible;
                    return;
                }
                var owners = Occupants(proposed);
                if (owners.Count == 0) return;
                if (owners.Count == 1 && !commandMode && owners[0].Key == proposed)
                    swap = SaiKeySync.OfferSwap(selected,owners[0]);
                if (swap != null)
                {
                    message.Foreground = Accent;
                    message.Text = SaiKeyBinding.Label(proposed) + " 已用于「" + owners[0].Name +
                        "」，交换后它将使用 " + SaiKeyBinding.Label(original) + "。";
                    exchange.ToolTip = selected.Name + "  " + SaiKeyBinding.Label(original) + "   ⇄   " +
                        SaiKeyBinding.Label(proposed) + "  " + owners[0].Name;
                    accept.Visibility = Visibility.Collapsed;
                    exchange.Visibility = Visibility.Visible;
                    exchange.IsEnabled = true;
                }
                else if (owners.Count > 1)
                {
                    message.Text = SaiKeyBinding.Label(proposed) + " 由 " + owners.Count + " 项共用，请逐项核对。";
                }
                var row = new WrapPanel { Margin = new Thickness(0,6,0,0) };
                foreach (var entry in owners)
                {
                    var name = Label(entry.Name,12,Accent,FontWeights.Medium);
                    name.MaxWidth = 130;
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    var content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8,0,8,0) };
                    content.Children.Add(name);
                    content.Children.Add(new Border { Child=GuideIcons.Get("next",Accent,14),Margin=new Thickness(5,0,0,0) });
                    var jump = MakeButton("定位 " + entry.Name,content,AccentSoft,Hover,Transparent,double.NaN,29);
                    jump.ToolTip = "定位到 " + entry.Group + " · " + entry.Name;
                    jump.Margin = new Thickness(0,0,6,3);
                    jump.Click += delegate { Jump(entry); };
                    row.Children.Add(jump);
                }
                conflictBox.Children.Add(row);
                conflictBox.Visibility = Visibility.Visible;
            }

            private void Exchange()
            {
                if (swap == null || recording || SaiKeySync.Writing || swap.Moves.Count < 2) return;
                try
                {
                    var plan = swap;
                    proposed = -1;
                    SaiKeySync.ApplyPlan(plan);
                    if (profile != null) CatalogEntrance(actionRow,3,145);
                }
                catch (Exception ex) { ShowError(ex); }
            }
        }
    }
}
