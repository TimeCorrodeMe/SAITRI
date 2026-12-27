using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class SaiKeySheet
        {
            private readonly Grid manager = new Grid { Visibility=Visibility.Collapsed };
            private readonly StackPanel sectionLinks = new StackPanel { Orientation=Orientation.Horizontal, Visibility=Visibility.Collapsed };
            private Button schemesLink,recordsLink,returnLink;
            private string chosenScheme,confirm;
            private TextBox schemeField;
            private int section;
            private string typed = "";

            private void BuildSections(DockPanel header)
            {
                returnLink = ActionButton("返回键位","back",94,false,()=>SetSection(0));
                returnLink.Visibility = Visibility.Collapsed;
                schemesLink = ActionButton("键位方案","scheme-keys",98,false,()=>SetSection(1));
                recordsLink = ActionButton("同步记录","clock",98,false,()=>SetSection(2));
                foreach (var button in new[]{returnLink,schemesLink,recordsLink})
                {
                    button.Margin = new Thickness(0,1,7,1);
                    sectionLinks.Children.Add(button);
                }
                DockPanel.SetDock(sectionLinks,Dock.Right);
                header.Children.Add(sectionLinks);
            }

            private void SetSection(int page)
            {
                if (profile == null) page = 0;
                EndRecording();
                section = page;
                logFilter=-1;
                confirm = null;
                body.Visibility = section == 0 ? Visibility.Visible : Visibility.Collapsed;
                manager.Visibility = section == 0 ? Visibility.Collapsed : Visibility.Visible;
                sectionLinks.Visibility = profile == null ? Visibility.Collapsed : Visibility.Visible;
                returnLink.Visibility = section == 0 ? Visibility.Collapsed : Visibility.Visible;
                TabStyle(schemesLink,section == 1);
                TabStyle(recordsLink,section == 2);
                manager.Children.Clear();
                if (section == 0)
                {
                    if (profile != null) { UpdateSummary(); Validate(); }
                    CatalogEntrance(body,4,150);
                }
                else
                {
                    RefreshSection();
                    CatalogEntrance(manager,7,180);
                }
            }

            private static ScrollViewer Scroll(FrameworkElement view)
            {
                return new ScrollViewer { Content = view, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Focusable=false };
            }

            private static Border SheetCard(UIElement content,Brush background,Thickness padding)
            {
                return new Border { Child=content,Background=background,BorderBrush=Frame,BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(9),Padding=padding };
            }

            private void Message(string text,bool error)
            {
                summary.Foreground=error ? Danger : Accent;
                summary.Text=text;
                summary.ToolTip=text;
            }

            private void EditPlan(Action change,string success)
            {
                try
                {
                    change();
                    confirm = null;
                    RefreshSection();
                    if (!String.IsNullOrEmpty(success)) Message(success,false);
                }
                catch (Exception ex) { Message(ex.GetBaseException().Message,true); }
            }

            private void RefreshSection()
            {
                if (section == 0 || profile == null) return;
                manager.Children.Clear();
                manager.ColumnDefinitions.Clear();
                try
                {
                    if (section == 1) ShowSchemes(); else ShowLog();
                }
                catch (Exception ex)
                {
                    var hint = Note("读取失败，原记录已保留。\n" + ex.GetBaseException().Message,Danger,14);
                    hint.Margin = new Thickness(20);
                    Grid.SetColumnSpan(hint,2);
                    manager.Children.Add(hint);
                }
            }

            private static string SchemeIcon(string name)
            {
                if(name.Contains("线稿")||name.Contains("勾线"))return "scheme-line";
                if(name.Contains("上色")||name.Contains("色彩"))return "scheme-color";
                if(name.Contains("插画"))return "scheme-paint";
                return "scheme-keys";
            }

            private bool IsCurrent(SaiKeyScheme s,Dictionary<int,SaiKeyTarget> targets,Dictionary<int,int> pending)
            {
                int matched=0;
                foreach(var row in s.Native)
                {
                    SaiKeyTarget t;
                    if(!targets.TryGetValue(row.Id,out t)||t.Name!=row.Name||t.Kind!=row.Kind)
                    {
                        if(row.Key==0)continue;
                        return false;
                    }
                    int expected;
                    if(pending.TryGetValue(row.Id,out expected))matched++;
                    else expected=t.Key;
                    if(expected!=row.Key)return false;
                }
                if(matched!=pending.Count)return false;
                var live=SaiKeySync.Entries.Where(e=>e.Mode==KeyMode.Live).ToList();
                return s.Live.Count==live.Count&&s.Live.All(k=>live.Any(a=>SaiKeyPlan.SameAlias(a,k)));
            }

            private void SwitchScheme(SaiKeyScheme s,bool quick)
            {
                chosenScheme=s.Name;
                confirm=null;
                if(quick&&SaiKeySync.PendingCount>0)
                {
                    RefreshSection();
                    Message("有待同步的键位。请核对右侧变更后点「应用方案」。",false);
                    return;
                }
                try
                {
                    var plan=s.Prepare(profile);
                    SaiKeySync.ApplyPlan(plan);
                    SetSection(2);
                }
                catch(Exception e)
                {
                    RefreshSection();
                    Message(e.GetBaseException().Message,true);
                }
            }

            private void ShowSchemes()
            {
                var all = SaiKeySync.LoadSchemes();
                var view = all.FirstOrDefault(s=>s.Name==chosenScheme) ?? all.FirstOrDefault();
                chosenScheme = view == null ? null : view.Name;
                manager.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(38,GridUnitType.Star)});
                manager.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(62,GridUnitType.Star)});
                var left = new DockPanel { Margin=new Thickness(0,0,14,0) };
                var create = new StackPanel { Margin=new Thickness(0,0,0,8) };
                DockPanel.SetDock(create,Dock.Top);
                left.Children.Add(create);
                create.Children.Add(Label("保存当前键位",13,Ink,FontWeights.SemiBold));
                var name = new DockPanel { Margin=new Thickness(0,8,0,6) };
                schemeField = CatalogTextBox("方案名称",typed);
                schemeField.MaxLength = 28;
                var save = ActionButton("保存方案","save",72,true,SaveNew);
                ((TextBlock)((StackPanel)save.Content).Children[1]).Text="保存";
                save.IsEnabled = !SaiKeySync.Writing && !ProfileSync.Busy;
                save.Margin = new Thickness(6,0,0,0);
                DockPanel.SetDock(save,Dock.Right);
                name.Children.Add(save);
                var placeholder = Label("方案名称",12.5,Muted,FontWeights.Normal);
                placeholder.Margin = new Thickness(9,0,0,0);
                placeholder.VerticalAlignment = VerticalAlignment.Center;
                placeholder.IsHitTestVisible = false;
                var slot = new Grid();
                slot.Children.Add(placeholder);
                slot.Children.Add(schemeField);
                var field = SheetCard(slot,Paper,new Thickness(0));
                field.CornerRadius = new CornerRadius(6);
                FieldMotion(field,schemeField);
                name.Children.Add(field);
                create.Children.Add(name);
                placeholder.Visibility = typed.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                schemeField.TextChanged += delegate {
                    typed = schemeField.Text;
                    placeholder.Visibility = typed.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                };
                schemeField.PreviewKeyDown += delegate(object sender,KeyEventArgs e) {
                    if (e.Key == Key.Enter && save.IsEnabled) { e.Handled=true; SaveNew(); }
                };
                var choices = new WrapPanel();
                foreach (string sample in new[]{"插画","线稿","上色"})
                {
                    if (all.Any(s=>s.Name==sample)) continue;
                    var pick = MakeButton("填入"+sample,Label(sample,11.5,Accent,FontWeights.Medium),Subtle,Hover,Transparent,48,25);
                    pick.Click += delegate { schemeField.Text=sample; schemeField.Focus(); schemeField.SelectAll(); };
                    pick.ToolTip = "用「"+sample+"」作为新方案的名称";
                    pick.Margin = new Thickness(0,0,5,0);
                    choices.Children.Add(pick);
                }
                create.Children.Add(choices);
                var count = Label("已保存  " + all.Count,12,Muted,FontWeights.Medium);
                count.Margin = new Thickness(0,12,0,2);
                create.Children.Add(count);
                var items = new StackPanel();
                var targets = SaiKeyTarget.List(profile).ToDictionary(t=>t.Id);
                var pending = SaiKeySync.Entries.Where(e=>e.Pending).ToDictionary(e=>e.Id,e=>e.After);
                foreach (var s in all)
                {
                    bool current = s == view;
                    bool active = IsCurrent(s,targets,pending);
                    var tile = new Grid {Margin=new Thickness(0,0,4,4)};
                    var wrap = new DockPanel { Margin=new Thickness(10,5,65,5) };
                    wrap.Children.Add(new Border { Background=current ? Surface : AccentSoft,CornerRadius=new CornerRadius(7),
                        Child=GuideIcons.Get(SchemeIcon(s.Name),Accent,19),Width=32,Height=32,Margin=new Thickness(0,0,10,0) });
                    var labels = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                    var title = Label(s.Name,13.5,current ? Accent : Ink,FontWeights.SemiBold);
                    title.TextTrimming = TextTrimming.CharacterEllipsis;
                    labels.Children.Add(title);
                    labels.Children.Add(Label(s.Assigned+" 个键位",11.5,Muted,FontWeights.Normal));
                    wrap.Children.Add(labels);
                    var choose = MakeButton("查看方案 "+s.Name,wrap,current?AccentSoft:Transparent,Hover,
                        current?Halo:Transparent,double.NaN,58);
                    choose.ToolTip = s.Name + " · 点击预览变更";
                    choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    choose.Click += delegate { chosenScheme=s.Name; confirm=null; UpdateSummary(); RefreshSection(); };
                    tile.Children.Add(choose);
                    if(active)
                    {
                        string status=pending.Count>0?"待同步":"已匹配";
                        AutomationProperties.SetItemStatus(choose,status);
                        var tag=Label(status,12,Accent,FontWeights.Medium);
                        tag.Margin=new Thickness(0,0,14,0);
                        tag.VerticalAlignment=VerticalAlignment.Center;
                        tag.HorizontalAlignment=HorizontalAlignment.Right;
                        tag.IsHitTestVisible=false;
                        tile.Children.Add(tag);
                    }
                    else
                    {
                        var action=MakeButton("切换到 "+s.Name,Label("切换",12,Accent,FontWeights.Medium),
                            current?Surface:Subtle,Hover,Frame,49,28);
                        action.HorizontalAlignment=HorizontalAlignment.Right;
                        action.VerticalAlignment=VerticalAlignment.Center;
                        action.Margin=new Thickness(0,0,9,0);
                        action.ToolTip=pending.Count==0?"切换到「"+s.Name+"」 · 可在同步记录中恢复":"有待同步项，先核对变更";
                        action.IsEnabled= !SaiKeySync.Writing&&!ProfileSync.Busy;
                        action.Click+=delegate{SwitchScheme(s,true);};
                        tile.Children.Add(action);
                    }
                    items.Children.Add(tile);
                }
                if (all.Count == 0) items.Children.Add(Note("可按绘画阶段分别保存，再从这里切换。",Muted));
                left.Children.Add(Scroll(items));
                manager.Children.Add(left);
                var preview = SheetCard(SchemePreview(view),Paper,new Thickness(16,14,14,14));
                Grid.SetColumn(preview,1);
                manager.Children.Add(preview);
                CatalogEntrance(preview,4,155);
            }

            private void SaveNew()
            {
                EditPlan(delegate {
                    var saved = SaiKeySync.SaveScheme(typed,false);
                    chosenScheme = saved.Name;
                    typed = "";
                },"已保存当前键位。");
            }

            private UIElement SchemePreview(SaiKeyScheme scheme)
            {
                if (scheme == null)
                {
                    var lead = new StackPanel { MaxWidth=370,VerticalAlignment=VerticalAlignment.Center };
                    var bar = new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
                        Margin=new Thickness(0,0,0,20) };
                    foreach (var t in SaiKeyTarget.List(profile).Where(k=>k.Id>0 && k.Key>0 && k.Key<=255).Take(3))
                    {
                        var key = Label(SaiKeyBinding.Label(t.Key),19,Accent,FontWeights.SemiBold);
                        key.VerticalAlignment=VerticalAlignment.Center;
                        key.HorizontalAlignment=HorizontalAlignment.Center;
                        key.TextTrimming=TextTrimming.CharacterEllipsis;
                        var tile = SheetCard(key,AccentSoft,new Thickness(4));
                        tile.Width=tile.Height=54;
                        tile.Margin = new Thickness(4,0,4,0);
                        tile.ToolTip=t.Name;
                        bar.Children.Add(tile);
                    }
                    lead.Children.Add(bar);
                    var welcome = Label("保存你的第一套键位",17,Ink,FontWeights.SemiBold);
                    welcome.HorizontalAlignment=HorizontalAlignment.Center;
                    lead.Children.Add(welcome);
                    var text=Note("先把当前设置存为「插画」。调整工具键后，再另存为「线稿」或「上色」。方案只用于当前关联的 SAI2 配置。",Muted,13);
                    text.TextAlignment=TextAlignment.Center;
                    text.Margin=new Thickness(10,12,10,0);
                    lead.Children.Add(text);
                    return Scroll(lead);
                }

                var panel = new DockPanel();
                var top = new StackPanel { Margin = new Thickness(0,0,0,8) };
                var heading = new DockPanel();
                var actions = new StackPanel { Orientation=Orientation.Horizontal };
                DockPanel.SetDock(actions,Dock.Right);
                heading.Children.Add(actions);
                foreach (var action in new[]{"更新方案","删除方案"})
                {
                    bool delete = action=="删除方案";
                    var b = MakeButton(action,GuideIcons.Get(delete?"delete":"edit",delete?Danger:Muted,17),
                        Transparent,Hover,Transparent,32,32);
                    b.ToolTip = delete ? "删除该方案，保留当前键位" : "用当前键位更新这套方案";
                    b.Click += delegate { confirm=action; RefreshSection(); };
                    actions.Children.Add(b);
                }
                var title = Label(scheme.Name,18,Ink,FontWeights.SemiBold);
                title.TextTrimming=TextTrimming.CharacterEllipsis;
                title.VerticalAlignment=VerticalAlignment.Center;
                title.ToolTip=scheme.Name;
                heading.Children.Add(title);
                top.Children.Add(heading);
                var body = new StackPanel { Margin=new Thickness(0,0,6,0) };
                var foot = new StackPanel { Margin=new Thickness(0,8,0,0) };
                var row = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                DockPanel.SetDock(top,Dock.Top);
                panel.Children.Add(top);
                DockPanel.SetDock(foot,Dock.Bottom);
                panel.Children.Add(foot);
                panel.Children.Add(Scroll(body));
                SaiKeyPlan plan = null;
                string issue = null;
                try { plan = scheme.Prepare(profile); issue=SaiKeySync.CheckPlan(plan); }
                catch (Exception ex) { issue=ex.GetBaseException().Message; }
                var native = plan==null ? new List<SaiKeyBinding>() : NativePreview(plan);
                int changes = native.Count;
                int aliases = plan==null ? 0 : plan.LiveChanges(SaiKeySync.Entries);
                bool matches = plan!=null && changes==0 && aliases==0;
                bool queued=matches&&SaiKeySync.PendingCount>0;
                top.Children.Add(Note(issue != null ? "请先核对方案" : queued ? "与待同步的设置一致，退出 SAI2 后写入" : matches ? "与当前键位一致" :
                    changes==0 ? aliases+" 个映射变更" : changes+" 个工具或分组变更"+(aliases>0?"  ·  "+aliases+" 个映射变更":""),Muted));
                if (issue!=null) body.Children.Add(Note(issue,Danger,13));
                else if (!matches)
                {
                    foreach (var move in native) body.Children.Add(ChangeRow(move.Name,move.Before,move.After));
                    foreach (var live in plan.Live)
                        if (!SaiKeySync.Entries.Any(a=>a.Mode==KeyMode.Live && SaiKeyPlan.SameAlias(live,a)))
                            body.Children.Add(ChangeRow("映射 · "+live.Name,live.Before,live.After));
                    foreach (var old in SaiKeySync.Entries.Where(m=>m.Mode==KeyMode.Live && !plan.Live.Any(m.SameSlot)))
                        body.Children.Add(ChangeRow("移除映射 · "+old.Name,old.After,0));
                }
                else
                {
                    foreach(var t in scheme.Native.Where(t=>t.Key>0)) body.Children.Add(ChangeRow(t.Name,-1,t.Key));
                    foreach(var live in scheme.Live) body.Children.Add(ChangeRow("映射 · "+live.Name,live.Before,live.After));
                }
                if (confirm!=null)
                {
                    bool delete = confirm=="删除方案";
                    foot.Children.Add(Note(delete ? "删除这套方案？当前工具键保持不变。" : "用当前全部键位覆盖这套方案？",delete?Danger:Ink));
                    var cancel=ActionButton("返回",null,66,false,()=>{confirm=null; RefreshSection();});
                    cancel.Margin=new Thickness(0,0,6,0);
                    row.Children.Add(cancel);
                    var apply=ActionButton(delete?"确认删除":"确认更新",null,94,true,()=>EditPlan(delegate{
                        if(delete) SaiKeySync.DeleteScheme(scheme.Name);
                        else SaiKeySync.SaveScheme(scheme.Name,true);
                    },delete?"已删除方案，当前键位保持不变。":"已按当前键位更新方案。"));
                    if (delete) { apply.Background=AppRed; ((TextBlock)((StackPanel)apply.Content).Children[0]).Foreground=Brushes.White; }
                    row.Children.Add(apply);
                }
                else
                {
                    if (!matches && issue==null)
                        foot.Children.Add(Note(SaiKeySync.PendingCount>0 ? "切换将替换当前待同步项，可在同步记录中取消整组。" :
                            changes>0 ? "单键在 SAI2 退出后写入。切换后可从同步记录恢复。" : "切换后，画布映射立即生效。",Muted));
                    var apply = ActionButton(queued?"待同步":matches?"当前方案":"应用方案",queued?"clock":matches?"scheme-keys":"key-exchange",117,true,()=>SwitchScheme(scheme,false));
                    apply.IsEnabled = issue==null && !matches;
                    row.Children.Add(apply);
                }
                row.Margin=new Thickness(0,8,0,0);
                foot.Children.Add(row);
                return panel;
            }

            internal static List<SaiKeyBinding> NativePreview(SaiKeyPlan plan)
            {
                var drafts = SaiKeySync.Entries.Where(e=>e.Pending).ToDictionary(e=>e.Id);
                var result = new List<SaiKeyBinding>();
                foreach (var move in plan.Moves)
                {
                    SaiKeyBinding draft;
                    int from = drafts.TryGetValue(move.Id,out draft) ? draft.After : move.Before;
                    drafts.Remove(move.Id);
                    if (from!=move.After) result.Add(new SaiKeyBinding { Name=move.Name,Before=from,After=move.After });
                }
                foreach(var old in drafts.Values)
                    result.Add(new SaiKeyBinding { Name=old.Name,Before=old.After,After=old.Before });
                return result;
            }

            internal static FrameworkElement ChangeRow(string title,int before,int after,Button action=null,SaiKeyReceipt receipt=null)
            {
                var strip = new DockPanel { Margin=new Thickness(0,5,0,5) };
                if (action != null)
                {
                    action.Margin = new Thickness(10,0,0,0);
                    DockPanel.SetDock(action,Dock.Right);
                    strip.Children.Add(action);
                }
                var keys = new StackPanel { Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center };
                bool wide = before>255 || after>255;
                if (before >= 0)
                {
                    keys.Children.Add(KeyToken(before,Muted,wide));
                    keys.Children.Add(new Border { Child=GuideIcons.Get("next",Quiet,14),Margin=new Thickness(6,0,6,0) });
                }
                keys.Children.Add(KeyToken(after,Accent,wide));
                DockPanel.SetDock(keys,Dock.Right);
                strip.Children.Add(keys);
                if(receipt!=null)
                {
                    var badge=StateLabel(receipt.State,receipt.Status);
                    badge.Margin=new Thickness(0,0,12,0);
                    badge.ToolTip=receipt.Detail;
                    DockPanel.SetDock(badge,Dock.Right);
                    strip.Children.Add(badge);
                }
                var name=Label(title,13,Ink,FontWeights.Medium);
                name.VerticalAlignment=VerticalAlignment.Center;
                name.TextTrimming=TextTrimming.CharacterEllipsis;
                name.ToolTip=title;
                name.Margin=new Thickness(0,0,9,0);
                strip.Children.Add(name);
                return new Border { Child=strip, BorderBrush=Frame,BorderThickness=new Thickness(0,0,0,1),MinHeight=43 };
            }

            private static Border KeyToken(int key,Brush color,bool wide)
            {
                string value = key==0 ? "—" : SaiKeyBinding.Label(key);
                var text=Label(value.Replace(" + ","+"),12.5,color,FontWeights.SemiBold);
                text.HorizontalAlignment=HorizontalAlignment.Center;
                text.VerticalAlignment=VerticalAlignment.Center;
                text.TextTrimming=TextTrimming.CharacterEllipsis;
                return new Border { Background=Subtle, BorderBrush=Frame, BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(5),MinWidth=32,MaxWidth=wide?105:80,Height=28,
                    Padding=new Thickness(6,0,6,1),Child=text,ToolTip=key==0?"未设置":value };
            }

            private void ShowLog()
            {
                var listPanel = new StackPanel { Margin = new Thickness(0,0,9,0) };
                var waiting = SaiKeySync.Waiting;
                var previous = SaiKeySync.Previous;
                bool busy = SaiKeySync.Writing || ProfileSync.Busy;
                var entries = SaiKeySync.Entries.ToList();
                var pending = entries.Where(m=>m.Pending).ToList();
                var all = SaiKeyTarget.List(profile).ToList();
                list.Receipts=SaiKeyReceipt.Read(profile);
                var applied=entries.Where(m=>m.Mode==KeyMode.Applied&&!pending.Any(m.SameSlot)).ToList();
                var live = entries.Where(m=>m.Mode==KeyMode.Live).ToList();
                var bar = new DockPanel();
                if (waiting != null || (previous != null && pending.Count == 0))
                {
                    var action = ActionButton(waiting!=null?"取消整组":"恢复整组","undo",110,false,()=>EditPlan(delegate{
                        if (waiting!=null) SaiKeySync.CancelPlan();
                        else SaiKeySync.ApplyPlan(previous);
                    },null));
                    action.IsEnabled = !busy && SaiKeySync.Error==null;
                    action.ToolTip = waiting!=null ? "撤销本次整组排队，保留此前的设置" : "恢复到上一次切换或交换前的键位";
                    DockPanel.SetDock(action,Dock.Right);
                    bar.Children.Add(action);
                }
                var icon = new Border { Child=GuideIcons.Get(pending.Count>0?"clock":"sync",Accent,23),Width=42,Height=42,
                    Background=Surface,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,12,0) };
                bar.Children.Add(icon);
                var text = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,8,0) };
                string heading = waiting != null ? waiting.Name : pending.Count>0 ? "等待同步" :
                    previous!=null ? previous.Name+" · 已应用" : "同步记录";
                var title = Label(heading,16,Ink,FontWeights.SemiBold);
                title.TextTrimming=TextTrimming.CharacterEllipsis;
                title.ToolTip=heading;
                text.Children.Add(title);
                text.Children.Add(Note(pending.Count+" 项待同步   ·   "+applied.Count+" 项已写入   ·   "+live.Count+" 项画布映射",Muted));
                bar.Children.Add(text);
                listPanel.Children.Add(SheetCard(bar,AccentSoft,new Thickness(13,12,13,12)));
                Filters(listPanel,pending.Concat(live).Concat(applied).ToList());
                if (entries.Count==0 && previous==null)
                {
                    var empty=Note("还没有修改记录。返回键位设置，选中工具后录入新键。",Muted,14);
                    empty.HorizontalAlignment=HorizontalAlignment.Center;
                    empty.Margin=new Thickness(10,52,10,0);
                    listPanel.Children.Add(empty);
                }
                if (pending.Count>0)
                {
                    var info = Note(SaiKeySync.Writing?"正在备份并核对原键，请稍候。":
                        "退出 SAI2 后自动备份并写入。同步前请保持 SATRI 在 SAI2 工作区运行。",Muted);
                    info.Margin = new Thickness(0,10,0,0);
                    listPanel.Children.Add(info);
                }
                foreach(var group in new[]{pending,live,applied})
                {
                    var shown=group.Where(m=>logFilter<0||list.Receipt(m).State==logFilter).ToList();
                    if(shown.Count==0)continue;
                    var head=Label(group==pending?"待同步":group==live?"画布映射":"已写入",13,Accent,FontWeights.SemiBold);
                    head.Margin=new Thickness(0,19,0,5);
                    listPanel.Children.Add(head);
                    foreach(var e in shown)
                    {
                        var receipt=list.Receipt(e);
                        var t = e.Id==0 ? SaiKeyTarget.Command(e.Name,e.Before) : all.FirstOrDefault(x=>x.Matches(e));
                        bool cancel = e.Pending && waiting==null;
                        bool restore = receipt.State==SaiKeyReceipt.Applied&&group==applied && !IsGrouped(e) && waiting==null && !live.Any(e.SameSlot);
                        var button = ActionButton(cancel?"取消":restore?"恢复":"定位",null,64,false,()=>EditPlan(delegate {
                            if (cancel) SaiKeySync.Cancel(e);
                            else if (restore) SaiKeySync.Set(SaiKeyBinding.Create(t,e.Before));
                            else if (t!=null) Jump(t);
                        },null));
                        button.IsEnabled = !busy && (t!=null || cancel);
                        button.ToolTip = (cancel?"取消待同步 · ":restore?"恢复原键 · ":"定位 · ")+e.Name;
                        AutomationProperties.SetName(button,(string)button.ToolTip);
                        listPanel.Children.Add(ChangeRow(e.Name,e.Before,e.After,button,receipt));
                        if(receipt.State==SaiKeyReceipt.Conflict)listPanel.Children.Add(Note(receipt.Detail,Danger));
                    }
                }
                manager.Children.Add(Scroll(listPanel));
            }
        }
    }
}
