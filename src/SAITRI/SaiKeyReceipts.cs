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
    // A native assignment is confirmed by rereading the profile. A pending
    // key can also work temporarily, but only after Windows accepted it on
    // the SAI2 canvas. A saved mapping alone is not a successful registration.
    internal sealed class SaiKeyReceipt
    {
        internal const int Applied=0,Temporary=1,Pending=2,Conflict=3;
        internal static readonly string[] Titles={"已生效","临时生效","待写入","有冲突"};
        internal static readonly string[] Icons={"sync","live-key","clock","key-exchange"};
        internal int State;
        internal string Status,Detail;
        internal static Dictionary<SaiKeyBinding,SaiKeyReceipt> Read(SaiProfile profile)
        {
            var result=new Dictionary<SaiKeyBinding,SaiKeyReceipt>();
            if(profile==null)return result;
            var entries=SaiKeySync.Entries.ToList();
            if(entries.Count==0)return result;
            var all=SaiKeyTarget.List(profile).ToLookup(t=>t.Id);
            var usable=new HashSet<SaiKeyBinding>(SaiKeySync.Active(profile));
            string group=SaiKeySync.Waiting==null?null:SaiKeySync.Waiting.Problem(profile,false);
            foreach(var item in entries)
            {
                var row=new SaiKeyReceipt();
                result[item]=row;
                bool native=item.Mode==KeyMode.Applied;
                string issue=ProfileSync.SyncError??SaiKeySync.Error;
                if(native)
                {
                    if(!all[item.Id].Any(t=>t.Matches(item)&&t.Key==item.After))
                        issue="原工具或键位已变更。请核对当前配置，旧记录不会覆盖它。";
                }
                else
                {
                    issue=issue??SaiKeySync.Failure(item.Id)??SaiLiveKeys.Issue(item)??group;
                    if(issue==null&&SaiKeySync.Waiting==null&&!usable.Contains(item))
                        issue=item.Problem(profile,entries);
                    if(issue==null&&item.Active&&!usable.Contains(item))issue="当前映射没有启用，请核对配置。";
                }
                if(issue!=null)
                {
                    row.State=Conflict;row.Detail=issue;
                }
                else if(native)
                {
                    row.State=Applied;row.Detail="已写入并核对。原键为 "+SaiKeyBinding.Label(item.Before)+"。";
                }
                else if(usable.Contains(item)&&SaiLiveKeys.WasRegistered(item))
                {
                    row.State=Temporary;
                    row.Detail=item.Pending?"仅在 SAI2 画布临时生效。退出 SAI2 后自动写入。":
                        "仅在 SATRI 运行、SAI2 画布有焦点时生效，原键保持不变。";
                }
                else if(item.Pending)
                {
                    row.State=Pending;
                    row.Detail=item.After==0?"退出 SAI2 后清除原键，现在仍可用。":
                        item.RestorePeers.Length>0?"退出 SAI2 后恢复原先共用的键位。":
                        "退出 SAI2 后自动写入。回到画布可尝试临时使用。";
                }
                else
                {
                    row.State=Temporary;row.Status="待画布启用";
                    row.Detail="映射已保存，回到 SAI2 画布后会尝试启用。原键保持不变。";
                }
                row.Status=row.Status??Titles[row.State];
            }
            return result;
        }
    }

    internal sealed partial class StudioWindow
    {
        private sealed partial class SaiKeySheet
        {
            private int logFilter=-1;
            private DockPanel receiptPanel;

            private static Brush StatusInk(int state)
            {
                return state==SaiKeyReceipt.Conflict?Danger:state==SaiKeyReceipt.Pending?CatalogFill:
                    state==SaiKeyReceipt.Temporary?Accent:Ink;
            }

            private static FrameworkElement StateLabel(int state,string label)
            {
                var ink=StatusInk(state);
                var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                row.Children.Add(GuideIcons.Get(SaiKeyReceipt.Icons[state],ink,16));
                var name=Label(label,12,ink,FontWeights.Medium);
                name.Margin=new Thickness(5,0,0,0);
                name.VerticalAlignment=VerticalAlignment.Center;
                row.Children.Add(name);
                return row;
            }

            private void ShowReceipt(bool blocked,bool preview)
            {
                receiptPanel.Children.Clear();
                var current=list.Receipt(existing);
                if(!blocked&&(current==null||preview))
                {
                    receiptPanel.Visibility=Visibility.Collapsed;
                    return;
                }
                int state=blocked?SaiKeyReceipt.Conflict:current.State;
                string text=blocked?SaiKeyReceipt.Titles[state]:current.Status;
                receiptPanel.Children.Add(StateLabel(state,text));
                receiptPanel.ToolTip=blocked?message.Text:current.Detail;
                AutomationProperties.SetName(receiptPanel,text);
                receiptPanel.Visibility=Visibility.Visible;
            }

            private void Filters(StackPanel panel,List<SaiKeyBinding> rows)
            {
                if(rows.Count==0)return;
                var group=new UniformGrid{Columns=4,Margin=new Thickness(-3,10,-3,0)};
                for(int i=0;i<4;i++)
                {
                    int state=i;
                    var inState=rows.Select(e=>list.Receipt(e)).Where(r=>r!=null&&r.State==state).ToList();
                    bool selected=logFilter==state;
                    string title=SaiKeyReceipt.Titles[i];
                    string shown=state==SaiKeyReceipt.Temporary&&inState.Any(r=>r.Status!=title)?"画布映射":title;
                    var b=MakeButton("筛选"+title,StateLabel(i,shown+"  "+inState.Count),
                        selected?AccentSoft:Surface,Hover,selected?Halo:Frame,double.NaN,35);
                    b.Margin=new Thickness(3,0,3,0);
                    b.ToolTip=selected?"再次点击显示全部":shown+" · "+inState.Count+" 项";
                    AutomationProperties.SetItemStatus(b,selected?"已选择":"");
                    b.Click+=delegate{logFilter=logFilter==state?-1:state;RefreshSection();};
                    group.Children.Add(b);
                }
                panel.Children.Add(group);
                if(logFilter>=0&&!rows.Any(e=>list.Receipt(e)!=null&&list.Receipt(e).State==logFilter))
                {
                    var empty=Note("这项筛选下没有记录，再次点选即可显示全部。",Muted,13);
                    empty.Margin=new Thickness(1,17,0,0);
                    panel.Children.Add(empty);
                }
            }
        }
    }
}
