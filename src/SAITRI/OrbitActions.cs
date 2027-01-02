using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            private void NamePlan(bool create)
            {
                BackTo(ShowHome,create?"新建工作方案":"重命名工作方案");
                var name=AddEntryField(options,"方案名称","工作方案名称",create?"":Plan.Name);
                name.MaxLength=32;
                Block(create?"从当前布局开始。调整画笔来源、固定位置和关联键位后保存。":"修改名称会保留位置和键位关联。");
                Action accept=delegate{
                    string value=name.Text.Trim();
                    if(value.Length==0||value.Any(Char.IsControl)){Tell("请填写方案名称。",true);return;}
                    if(draft.Plans.Any(p=>(create||p!=Plan)&&String.Equals(p.Name,value,StringComparison.OrdinalIgnoreCase)))
                    {Tell("已有同名工作方案。",true);return;}
                    if(create)
                    {
                        draft.Plans.Add(Plan.Copy());
                        draft.Active=draft.Plans.Count-1;
                    }
                    Plan.Name=value;ShowHome();Edit(true);
                };
                var button=ActionButton(create?"创建方案":"确认名称","save",112,accept,true);
                button.HorizontalAlignment=HorizontalAlignment.Right;
                options.Children.Add(button);
                name.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;accept();}};
                name.Focus();name.SelectAll();
            }

            private void RemovePlan()
            {
                if(draft.Plans.Count<2)return;
                BackTo(ShowHome,"删除工作方案");
                Block("删除「"+Plan.Name+"」？保存后生效。原画笔集、键位方案和已写入的按键都会保留。");
                options.Children.Add(ActionButton("确认删除","delete",112,delegate{
                    draft.Plans.RemoveAt(draft.Active);
                    draft.Active=Math.Max(0,draft.Active-1);
                    ShowHome();Edit(true);
                }));
            }

            private void EndSamples()
            {
                if(thumbnails==null)return;
                thumbnails.Cancel();thumbnails=null;
            }

            private async Task Preview(OrbitBrush pen,Border mark,CancellationToken stop)
            {
                try
                {
                    var sample=await samples.Get(catalog,pen,stop);
                    if(stop.IsCancellationRequested)return;
                    mark.ToolTip=sample.Source;
                    if(sample.Mask==null)
                    {
                        mark.Child=GuideIcons.Get(pen.Eraser?"one-eraser":"brush",Quiet,17);
                        return;
                    }
                    var mask=new ImageBrush(sample.Mask){Stretch=Stretch.Uniform};
                    mask.Freeze();
                    RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);
                    mark.Child=new Border{Background=Ink,OpacityMask=mask,Margin=new Thickness(4,5,4,5)};
                }
                catch(OperationCanceledException){}
            }

            private async void CompleteSamples(CancellationTokenSource job,List<Task> tasks)
            {
                try{await Task.WhenAll(tasks);}
                finally
                {
                    if(thumbnails==job)thumbnails=null;
                    job.Dispose();
                }
            }

            private void ShowPins(int at)
            {
                ChooseBrush(at,false);
            }

            private void ChooseBrush(int at,bool loan)
            {
                if(catalog==null)return;
                BackTo(loan?(Action)ShowLoans:ShowHome,(loan?"借用一笔":"固定到首页")+"  ·  "+(at+1)+" 号位");
                slot=at;wheel.Mark(at);
                int page=wheel.Page;
                var current=wheel.Item(at);
                if(current!=null&&current.Id!=null)
                {
                    bool once=page==0&&Plan.Temporary(at,current);
                    Block(current.Name+"    "+current.Group);
                    if(!current.Eraser&&!loan&&!once)
                    {
                        string label=page==0?"固定当前画笔":"将这支笔固定到首页";
                        options.Children.Add(ActionButton(label,"orbit-pin",double.NaN,()=>Pin(current,false,false)));
                    }
                    if(!current.Eraser||!once)
                        options.Children.Add(ActionButton(once?"改为普通选笔":"临时用这支笔","one-stroke",double.NaN,
                            ()=>Pin(current,!once,loan),true));
                }
                if(Plan.Pins[at]!=null)
                    options.Children.Add(ActionButton("取消固定","undo",double.NaN,()=>Pin(null,false,loan)));
                var search=AddEntryField(options,"输入笔名或分组查找",loan?"查找要借用的画笔":"查找要固定的画笔","");
                if(loan)Tell("点选一支笔或橡皮擦，固定到首页并开启临时用一笔。");
                else if(catalog.Erasers.Count>0)Tell("橡皮擦只临时使用一笔，抬笔后自动返回。");
                var list=new StackPanel();
                options.Children.Add(list);
                int skip=0;
                Action show=null;
                show=delegate{
                    EndSamples();
                    var job=thumbnails=new CancellationTokenSource();
                    var tasks=new List<Task>();
                    list.Children.Clear();
                    string query=search.Text.Trim();
                    var found=catalog.Erasers.Concat(catalog.All).Where(b=>query==""||(b.Name??"").IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||
                        (b.Group??"").IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).Skip(skip).Take(25).ToList();
                    foreach(var item in found.Take(24))
                    {
                        var pen=item;
                        int pos=pen.Id==null?-1:Array.IndexOf(Plan.Pins,pen.Id,0,Plan.Count);
                        var line=new DockPanel{Margin=new Thickness(7,0,7,0)};
                        if(pos>=0)
                        {
                            var pinned=Text((pos+1)+" 号",12,Accent);
                            DockPanel.SetDock(pinned,Dock.Right);line.Children.Add(pinned);
                        }
                        if(pen.Eraser||Plan.Temporary(pos,pen))
                        {
                            var tag=Text("一笔",11.5,Accent,true);
                            tag.Margin=new Thickness(4,0,5,0);
                            DockPanel.SetDock(tag,Dock.Right);line.Children.Add(tag);
                        }
                        var mark=new Border{Width=59,Height=34,Margin=new Thickness(0,0,11,0),CornerRadius=new CornerRadius(7),
                            Background=Subtle,VerticalAlignment=VerticalAlignment.Center};
                        DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
                        tasks.Add(Preview(pen,mark,job.Token));
                        var name=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                        name.Children.Add(Text(pen.Name,13,Ink,true));
                        name.Children.Add(Text(String.IsNullOrEmpty(pen.Group)?"未分组":pen.Group,11.5,Muted));
                        line.Children.Add(name);
                        var b=MakeButton((loan||pen.Eraser?"借用 ":"固定 ")+pen.Name,line,Transparent,Hover,Transparent,double.NaN,46);
                        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                        b.IsEnabled=pen.Id!=null;
                        b.ToolTip=pen.Id==null?"同名画笔无法唯一识别":pen.Name+" · "+pen.Group;
                        if(pen.Eraser) b.ToolTip=pen.Name+" · 仅临时用一笔";
                        b.Click+=delegate{Pin(pen,loan||pen.Eraser,loan);};
                        list.Children.Add(b);
                    }
                    CompleteSamples(job,tasks);
                    if(found.Count==0)list.Children.Add(Text("没有找到匹配的画笔",12,Muted));
                    var more=Row();
                    if(skip>0)more.Children.Add(ActionButton("上一页","chevron-left",97,()=>{skip-=24;show();scroll.ScrollToHome();}));
                    if(found.Count>24)more.Children.Add(ActionButton("下一页","chevron-right",97,()=>{skip+=24;show();scroll.ScrollToHome();}));
                    list.Children.Add(more);
                };
                search.TextChanged+=delegate{skip=0;show();};show();
            }

            private void Swap(int from,int to)
            {
                var a=wheel.Item(from);var b=wheel.Item(to);
                if(a==null||a.Id==null||b!=null&&b.Id==null)
                {Tell("同名画笔无法唯一识别，请先在宿主中区分笔名。",true);return;}
                if(b==null&&Plan.Pins[to]!=null)
                {Tell("这个位置保留给暂时缺失的画笔，请先取消固定。",true);return;}
                bool borrowA=Plan.Temporary(from,a),borrowB=Plan.Temporary(to,b);
                Plan.Assign(to,a.Id);
                if(b!=null)Plan.Assign(from,b.Id);
                Plan.Once[to]=borrowA;Plan.Once[from]=borrowB;
                bool keepLoans=loanList;
                ShowHome();Edit();if(keepLoans)ShowLoans();wheel.Indicate(to);
                Tell(catalog.Demo?"已在示例中调整位置。":b==null?"已固定画笔，保存后生效。":"两支笔已互换并固定，保存后生效。");
            }

            private void Pin(OrbitBrush pen,bool once,bool returnToLoan)
            {
                if(slot<0)return;
                Plan.Assign(slot,pen==null?null:pen.Id);
                Plan.Once[slot]=pen!=null&&(once||pen.Eraser);
                ShowHome();Edit(true);
                if(returnToLoan)ShowLoans();
            }

            private FrameworkElement KeyControl(bool open)
            {
                int value=open?trigger:previous;
                string action=open?"呼出选笔环":"上一支";
                var caption=Text(value==0?"点击录入":ShortcutUsage.DisplayKeys(value),12.5,Accent,true);
                caption.MaxWidth=136;
                var b=MakeButton("录入"+action,caption,AccentSoft,Hover,Frame,145,31);
                b.ToolTip=caption.Text+" · 按 Esc 取消录入";
                b.Click+=delegate{
                    StopRecording();
                    recorder=b;recordingLabel=caption;savedLabel=caption.Text;caption.Text="请按键…";
                    record=chord=>{
                        int next=open?chord:trigger,other=open?previous:chord;
                        if(!OrbitBook.ValidKeys(next,other)||ps&&next==OrbitBook.SaiDefault)
                        {
                            Tell(next!=0&&next==other?"两个操作不能使用同一组按键。":
                                "选笔环请用组合键、F1 至 F11 或 F13 至 F24。",true);return;
                        }
                        if(!OrbitBook.ValidSide(sideKey,next,other,holdMs))
                        {Tell("这个键已用于笔侧键，请换一组按键。",true);return;}
                        string error=Occupied(next,other);
                        if(error!=null){Tell(error,true);return;}
                        trigger=next;previous=other;
                        ShowHome();Edit();
                    };
                    Tell("按下新快捷键。按 Esc 取消录入。");
                    b.Focus();
                };
                var clear=ActionButton("清除"+action,"close",27,delegate{
                    if(open){trigger=0;if(sideKey==OrbitBook.Follow)sideKey=0;}
                    else previous=0;
                    ShowHome();Edit();
                },false,true);
                clear.IsEnabled=value!=0;
                return Row(b,clear);
            }

            private string Occupied(int open,int other)
            {
                var taken=GuideData.Search("").FirstOrDefault(e=>e.Chord!=0&&(e.Chord==open||e.Chord==other||e.Chord==sideKey));
                return taken==null?null:ShortcutUsage.DisplayKeys(taken.Chord)+" 已用于「"+taken.Title+"」。";
            }

            internal void StopRecording()
            {
                if(recorder==null)return;
                recordingLabel.Text=savedLabel;
                recorder=null;record=null;recordingLabel=null;
            }

            internal bool Handle(Key key,ModifierKeys mods)
            {
                if(record!=null)
                {
                    if(key==Key.Escape){StopRecording();Tell("已取消录入。");return true;}
                    if(key==Key.LeftCtrl||key==Key.RightCtrl||key==Key.LeftShift||key==Key.RightShift||
                        key==Key.LeftAlt||key==Key.RightAlt||key==Key.LWin||key==Key.RWin)return true;
                    if((mods&ModifierKeys.Windows)!=0)return true;
                    int code=KeyInterop.VirtualKeyFromKey(key);
                    if(code>0)record(code|((mods&ModifierKeys.Control)!=0?0x10000:0)|
                        ((mods&ModifierKeys.Alt)!=0?0x20000:0)|((mods&ModifierKeys.Shift)!=0?0x40000:0));
                    return true;
                }
                if(tuning!=null)return HandleTuningKey(key,mods);
                if(HandleTrialKey(key,mods))return true;
                if(key==Key.Escape)
                {
                    if(wheel.CancelEdit())return true;
                    if(guide!=null){ClosePenGuide();return true;}
                    if(menu!=null&&menu.IsOpen){CloseMenu();return true;}
                    if(back!=null){back();return true;}
                }
                if(key==Key.F5){LoadAgain();return true;}
                if(key==Key.S&&mods==ModifierKeys.Control){if(save.IsEnabled)Apply();return true;}
                if(!(Keyboard.FocusedElement is TextBox)&&mods==ModifierKeys.None)
                {
                    if(key==Key.PageDown||key==Key.PageUp){wheel.Turn(key==Key.PageDown?1:-1);return true;}
                    if(key>=Key.D1&&key<=Key.D8&&catalog!=null&&key-Key.D1<Plan.Count)
                    {ShowPins(key-Key.D1);return true;}
                }
                return false;
            }

            private void ChooseScheme(Button target)
            {
                const string none="仅切换画笔";
                try
                {
                    if(!ProfileSync.Linked||ProfileSync.Current!=catalog.Profile)
                    {
                        if(Plan.Keys.Length!=0){Plan.Keys="";ShowHome();Edit();return;}
                        Tell("请先在「快捷键」中关联当前 SAI2 配置。");return;
                    }
                    var labels=new[]{none}.Concat(SaiKeySync.LoadSchemes().Select(s=>"键位 · "+s.Name)).ToArray();
                    if(labels.Length==1&&Plan.Keys==""){Tell("先到「快捷键 → SAI2 键位」保存一套键位。");return;}
                    Menu(target,labels,Plan.Keys==""?none:"键位 · "+Plan.Keys,value=>{
                        Plan.Keys=value==none?"":value.Substring("键位 · ".Length);
                        ShowHome();Edit();
                    });
                }
                catch(Exception ex){Tell(ex.GetBaseException().Message,true);}
            }

            private void Apply()
            {
                if(tuning!=null){Tell("请先采用建议或返回。");return;}
                EndTrial();StopRecording();CloseMenu();
                if(catalog==null||catalog.Demo||read!=null)return;
                if(!ps&&BrushPicker.Library()!=catalog.Profile){Tell("画笔库已更换，请先刷新。",true);return;}
                if(!wheel.HasBrushes&&(trigger!=0||sideKey>0)){Tell("请先添加一支画笔，或选择其他画笔来源。",true);return;}
                string error=Occupied(trigger,previous);
                if(error!=null){Tell(error,true);return;}
                if(Plan.Keys==""){Commit(null);return;}
                try
                {
                    if(ps||!ProfileSync.Linked||catalog.Profile!=ProfileSync.Current)
                    {Tell("请先核对关联的 SAI2 配置。",true);return;}
                    var scheme=SaiKeySync.LoadSchemes().FirstOrDefault(s=>s.Name==Plan.Keys);
                    if(scheme==null){Tell("关联的键位方案已移除，请重新选择。",true);return;}
                    var plan=scheme.Prepare(catalog.Profile);
                    error=SaiKeySync.CheckForLayout(plan,trigger,previous,sideKey);
                    if(error!=null){Tell(error,true);return;}
                    var changes=SaiKeySheet.NativePreview(plan);
                    if(changes.Count==0&&plan.LiveChanges(SaiKeySync.Entries)==0){Commit(null);return;}
                    BackTo(ShowHome,"核对键位变更");
                    save.IsEnabled=false;
                    Block("应用「"+Plan.Name+"」时同时切换到「"+Plan.Keys+"」。");
                    foreach(var m in changes)options.Children.Add(SaiKeySheet.ChangeRow(m.Name,m.Before,m.After));
                    foreach(var m in plan.Live.Where(m=>!SaiKeySync.Entries.Any(e=>e.Mode==KeyMode.Live&&SaiKeyPlan.SameAlias(e,m))))
                        options.Children.Add(SaiKeySheet.ChangeRow("映射 · "+m.Name,m.Before,m.After));
                    foreach(var m in SaiKeySync.Entries.Where(m=>m.Mode==KeyMode.Live&&!plan.Live.Any(m.SameSlot)))
                        options.Children.Add(SaiKeySheet.ChangeRow("移除映射 · "+m.Name,m.After,0));
                    if(SaiKeySync.PendingCount>0)Block("确认后会替换尚未写入的键位。",true);
                    Block("单键在 SAI2 关闭时写入，可从同步记录恢复。");
                    var before=Plan;
                    options.Children.Add(ActionButton("确认切换","key-exchange",double.NaN,delegate{
                        if(Plan!=before||catalog.Profile!=ProfileSync.Current){Tell("配置已改变，请重新核对。",true);return;}
                        Commit(plan);
                    },true));
                    Tell("请在右侧确认要切换的键位。");
                }
                catch(Exception ex){Tell(ex.GetBaseException().Message,true);}
            }

            private void Commit(SaiKeyPlan change)
            {
                var old=book.Draft(catalog.Scope);
                int oldTrigger=book.Open,oldBack=book.Previous,oldSide=book.Side,oldHold=book.HoldMs;
                if(!book.SaveControls(draft,trigger,previous,sideKey,holdMs)){Tell(book.Error,true);return;}
                if(change!=null)
                {
                    try{SaiKeySync.ApplyPlan(change);}
                    catch(Exception ex)
                    {
                        bool reverted=book.SaveControls(old,oldTrigger,oldBack,oldSide,oldHold);
                        Tell(ex.GetBaseException().Message+(reverted?"":" 选笔设置已保存，键位未应用。"),true);return;
                    }
                }
                dirty=false;ShowHome();Draw(true);
                Tell("已应用「"+Plan.Name+"」"+(Plan.Keys.Length>0&&SaiKeySync.PendingCount>0?"，键位待同步。":"。"));
            }
        }
    }
}
