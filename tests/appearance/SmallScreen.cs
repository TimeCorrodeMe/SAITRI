using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// Arrange the actual workspace root in DIPs. No monitor, window handle or installed
// drawing software is required to exercise layout across a monitor change.
static class SmallScreen
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Window studio;
    static FrameworkElement shell;

    static T Field<T>(string name)
    {
        return (T)studio.GetType().GetField(name,Instance).GetValue(studio);
    }

    static void Check(bool condition,string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static Rect VisibleButton(Button button)
    {
        var bounds = button.TransformToAncestor(shell).TransformBounds(new Rect(button.RenderSize));
        var visible = bounds;
        for (Visual v=button; v!=shell; v=(Visual)VisualTreeHelper.GetParent(v))
        {
            var clip = VisualTreeHelper.GetClip(v);
            if (clip!=null) visible.Intersect(v.TransformToAncestor(shell).TransformBounds(clip.Bounds));
        }
        visible.Intersect(new Rect(shell.RenderSize));
        Check(bounds.Width>20 && bounds.Height>20 && visible.Width>=bounds.Width-1 &&
            visible.Height>=bounds.Height-1, "Brush toolbar button clipped at " + shell.RenderSize);
        return bounds;
    }

    static void Arrange(double w,double h)
    {
        studio.GetType().GetMethod("FitWorkArea",Instance).Invoke(studio,new object[]{w,h});
        Check(studio.MinWidth==Math.Min(920,w) && studio.MinHeight==Math.Min(660,h),
            "Window limits did not follow the available screen.");
        shell.Measure(new Size(w,h));
        shell.Arrange(new Rect(0,0,w,h));
        shell.UpdateLayout();
    }

    static void Fit(double w,double h,bool compact)
    {
        Arrange(w,h);
        Check((Field<ColumnDefinition>("rail").ActualWidth<100)==compact, "Wrong rail at " + w);
        var tabs = Field<IList>("filterButtons");
        var last = VisibleButton((Button)tabs[tabs.Count-1]);
        Check(last.Right<=VisibleButton(Field<Button>("replayBrushes")).Left,
            "Replay covers the final brush group at " + w);
        var import=VisibleButton(Field<Button>("chengmoImport"));
        var fresh=VisibleButton(PackButton("角色插画"));
        var classic=VisibleButton(PackButton("基础练习"));
        Check(fresh.Right<=classic.Left+1&&classic.Right<import.Left&&classic.Bottom<=last.Top,
            "Pack controls overlap at "+w);
        var art=Field<Grid>("packArt");
        Check(art.Children.Count==6&&art.Children.Cast<Image>().All(layer=>layer.Source!=null)&&
            (!art.IsHitTestVisible)&&(art.ActualWidth>100||art.Opacity==0),"Pack art hit or crowded a small toolbar");
        if (w>=920 || compact && w>=760)
            Check(Field<Grid>("body").LayoutTransform.Value.IsIdentity, "Unnecessary page scaling at " + w);
    }

    static void Toggle()
    {
        var button=Field<Button>("collapseButton");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
    }

    static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is Button)yield return (Button)child;
            else foreach(var button in Buttons(child))yield return button;
        }
    }

    static void Click(Button button)
    {
        Check(button.IsEnabled,"Disabled " + AutomationProperties.GetName(button));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
    }

    static Button PackButton(string title)
    {
        return Field<IDictionary>("packButtons").Values.Cast<Button>()
            .Single(b=>AutomationProperties.GetName(b)=="选择套装 "+title);
    }

    static void Workflow()
    {
        var navigate=studio.GetType().GetMethod("Navigate",Instance);
        navigate.Invoke(studio,new object[]{"workflow"});
        Arrange(760,520);
        var options=Field<IList>("workflowChoices").Cast<Button>().ToArray();
        Check(options.Length==12,"Missing workflow steps");
        foreach(var choice in options)
        {
            VisibleButton(choice);
            Click(choice);
            Arrange(760,520);
            var detail=Field<ScrollViewer>("workflowDetail");
            VisibleButton(Buttons(detail).Single(b=>AutomationProperties.GetName(b)=="画笔详情"));
            Check(AutomationProperties.GetItemStatus(choice)=="已选择","Workflow step not selected");
            var before=Buttons(detail).Single(b=>AutomationProperties.GetName(b)=="查看落笔前的底色");
            Click(before);
            Check(AutomationProperties.GetItemStatus(before)=="已选择","Original paper unavailable");
        }
        Check(!Field<Button>("workflowNext").IsEnabled&&File.ReadAllText("窗口设置.ini").Contains("workflowStep=11"),
            "Workflow position lost");
        var packs=Buttons(Field<Grid>("workflowPacks")).ToArray();
        Check(packs.Length==2,"Expected two illustration workflows");
        foreach(var b in packs)VisibleButton(b);
        Click(packs[1]);Arrange(760,520);
        var practice=Field<IList>("workflowChoices").Cast<Button>().ToArray();
        Check(practice.Length==7,"Missing floral lesson steps");
        foreach(var choice in practice)
        {
            VisibleButton(choice);
            Click(choice);Arrange(760,520);
            var toolbar=Buttons(Field<ScrollViewer>("workflowDetail")).ToArray();
            foreach(string name in new[]{"画笔详情","分层示意","本地模拟","放大当前步骤的局部","滑动对照落笔前后","查看落笔后的效果","重播这一步 · R"})
                VisibleButton(toolbar.Single(b=>AutomationProperties.GetName(b)==name));
        }
        Click(packs[0]);Arrange(760,520);
        Check(!Field<Button>("workflowNext").IsEnabled,"Practice replaced the portrait bookmark");
        var key=studio.GetType().GetMethod("HandleWorkflowKey",Instance);
        key.Invoke(studio,new object[]{Key.Home,ModifierKeys.None});
        Click(Field<Button>("workflowNext"));
        Arrange(1180,800);
        var button=Buttons(Field<ScrollViewer>("workflowDetail")).Single(b=>AutomationProperties.GetName(b)=="画笔详情");
        Click(button);
        Arrange(760,520);
        var study=Field<object>("selectedStudy");
        Check((string)study.GetType().GetField("Name",Instance).GetValue(study)=="轮廓勾线",
            "Workflow deep link opened a different brush");
        studio.GetType().GetMethod("CloseBrushStudy",Instance).Invoke(studio,null);
        Console.WriteLine("PASS Workflow steps, paper preview, persisted position and gallery deep link");
    }

    static void SwitchPacks()
    {
        var fresh=PackButton("角色插画");
        var classic=PackButton("基础练习");
        var filters=Field<IList>("filterButtons");
        var modes=Field<IList>("modeButtons");
        var cards=Field<WrapPanel>("brushCards").Children;
        Check(AutomationProperties.GetItemStatus(fresh)=="已选择"&&cards.Count==12,"Wrong default brush pack");
        Click((Button)filters[1]);
        Check(cards.Count==9,"Missing everyday brushes");
        Click((Button)filters[2]);
        Check(cards.Count==3,"Wrong number of specialty brushes");
        var freshStudies=Field<IList>("visibleStudies");
        Click((Button)modes[1]);
        Click(Field<Button>("studyChoose"));
        Click((Button)cards[0]);
        Check(Field<IList>("chosenPens").Count==1,"Could not select a comparison brush");
        Click(classic);
        var layers=Field<Grid>("packArt").Children.Cast<Image>().ToArray();
        Check(layers.Take(3).All(layer=>layer.Opacity==0)&&layers.Skip(3).All(layer=>layer.Opacity==1),
            "Hidden window did not immediately select the three practice layers");
        Check(!Field<bool>("choosingPens")&&Field<IList>("chosenPens").Count==0,"Selection leaked into another pack");
        Check(cards.Count==2&&Field<bool>("actualBrushMode")&&Field<TextBlock>("brushCount").Text=="2 支",
            "Changing pack lost the static view or group filter");
        Check(AutomationProperties.GetName((Button)modes[1])=="静态样张"&&
            cards.Cast<Button>().All(b=>AutomationProperties.GetHelpText(b).Contains("本地模拟")),
            "Unmeasured practice cards need a simulation label");
        Click((Button)cards[0]);
        Check(Field<object>("selectedStudy")!=null,"Practice details did not open");
        studio.GetType().GetMethod("CloseBrushStudy",Instance).Invoke(studio,null);
        Check(AutomationProperties.GetItemStatus(classic)=="已选择"&&
            Field<IList>("visibleStudies").Cast<object>().All(study=>!freshStudies.Contains(study)),
            "Classic cards still point at new brushes");
        Click(fresh);
        Check(layers.Take(3).All(layer=>layer.Opacity==1)&&layers.Skip(3).All(layer=>layer.Opacity==0),
            "Selecting portrait left the previous artwork on the page");
        Click((Button)cards[0]);
        var key=studio.GetType().GetMethod("HandleBrushKeys",Instance);
        key.Invoke(studio,new object[]{Key.Left,ModifierKeys.None});
        Check(Field<object>("selectedStudy")==freshStudies[2],"Details escaped the active pack or group");
        key.Invoke(studio,new object[]{Key.Escape,ModifierKeys.None});
        Click((Button)modes[0]);
        Click((Button)filters[0]);
        Check(cards.Count==12,"Did not return to the full set");
    }

    static void PathLayout(Button[] choices)
    {
        foreach(var size in new[]{new Size(760,520),new Size(1180,800)})
        {
            Arrange(size.Width,size.Height);
            var bounds=choices.Select(VisibleButton).ToArray();
            for(int i=0;i<bounds.Length;i++)
                for(int j=0;j<i;j++)
                {
                    var overlap=Rect.Intersect(bounds[i],bounds[j]);
                    Check(overlap.Width<=1||overlap.Height<=1,"Overlapping path options at "+size);
                }
        }
    }

    static Button ReviewAction(FrameworkElement review,string name,int count)
    {
        Check(AutomationProperties.GetName(review)==name+"导入预览","Wrong pack in import preview");
        DateTime limit=DateTime.UtcNow.AddSeconds(5);
        Button action=null;
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            Arrange(760,520);
            action=Buttons(review).FirstOrDefault(b=>AutomationProperties.GetName(b)=="确认导入 "+count+" 支"||
                AutomationProperties.GetName(b)=="重新检查");
            if(action==null)Thread.Sleep(10);
        }while(action==null&&DateTime.UtcNow<limit);
        Check(action!=null,"No full-set review action for "+name);
        VisibleButton(action);
        var summary=(Panel)review.GetType().GetField("summary",Instance).GetValue(review);
        var labels=summary.Children.OfType<TextBlock>().Select(t=>t.Text).ToArray();
        Check(labels.Any(t=>t.Contains("可添加 "+count+" 支"))&&labels.Any(t=>t.StartsWith(name+"·常用"))&&
            labels.Any(t=>t.StartsWith(name+"·特殊")),"Wrong groups in preview for "+name);
        var notices=(FrameworkElement)review.GetType().GetField("notices",Instance).GetValue(review);
        Check(notices.ActualHeight>0&&notices.TranslatePoint(new Point(0,notices.ActualHeight),review).Y<=review.ActualHeight+1,
            "Import notices slipped below the confirmation area");
        var options=Buttons(review).Where(b=>AutomationProperties.GetName(b).StartsWith("选择导入 ")).ToArray();
        Check(options.Length==count,"Incomplete import list");
        foreach(var button in options)
        {
            var body=(DockPanel)button.Content;
            var paper=((Border)body.Children[0]).Child;
            var study=paper.GetType().GetField("study",Instance).GetValue(paper);
            Check((bool)paper.GetType().GetField("original",Instance).GetValue(paper)&&
                AutomationProperties.GetName(button)=="选择导入 "+study.GetType().GetField("Name",Instance).GetValue(study),
                "Thumbnail is not the selected brush's still");
            Check(AutomationProperties.GetHelpText(button).Contains(count==7?"本地模拟":"SAI2 实测"),"Mislabeled preview");
            Check(((FrameworkElement)body.Children[2]).ActualWidth>=98,"No room for thumbnail legend");
        }
        return action;
    }

    static void ReviewSingle(int count,string expected)
    {
        var review=Field<FrameworkElement>("brushDetail");
        var until=DateTime.UtcNow.AddSeconds(5);
        Button[] options;
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            Arrange(760,520);
            options=Buttons(review).Where(b=>AutomationProperties.GetName(b).StartsWith("选择导入 ")).ToArray();
            if(options.Length==0)Thread.Sleep(10);
        }while(options.Length==0&&DateTime.UtcNow<until);
        Check(options.Length==count&&AutomationProperties.GetName(options.Single(b=>AutomationProperties.GetItemStatus(b)=="已选择"))=="选择导入 "+expected,
            "Single brush entry selected the wrong pack or pen, expected "+expected);
        Click(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="返回内置笔刷"));
    }

    static void ImportReview(Assembly assembly)
    {
        var open=Field<Button>("chengmoImport");
        Check(AutomationProperties.GetName(open)=="整套导入 SAI2","Missing pack action");
        Click(open);
        Arrange(760,520);
        var review=Field<FrameworkElement>("brushDetail");
        VisibleButton(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="选择配置"));
        var key=studio.GetType().GetMethod("HandleBrushKeys",Instance);
        Check((bool)key.Invoke(studio,new object[]{Key.Escape,ModifierKeys.None})&&
            Field<FrameworkElement>("brushDetail")==null,"Escape left the import review open");

        // A synthetic profile with no matching brush should offer the entire
        // set even when the gallery happens to be filtered to special brushes.
        const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var folder=Directory.CreateDirectory(@"synthetic\settings\custool\nrm");
        File.WriteAllText(Path.Combine(folder.FullName,"_0.saitset"),"0=1\n.\n--EOF--\n");
        File.WriteAllText(Path.Combine(folder.FullName,"_1.saitgrp"),"name=U:测试\n0=1\n.\n--EOF--\n");
        File.WriteAllText(Path.Combine(folder.FullName,"1.saitdat"),"tidstr=S:pencil\nname=U:自有铅笔\ncursize=I:71\n.\n--EOF--\n");
        var profile=assembly.GetType("AtriKeys.SaiProfile").GetMethod("Load",S)
            .Invoke(null,new object[]{folder.FullName});
        var candidates=(IList)assembly.GetType("AtriKeys.ProfileSync").GetField("Candidates",S).GetValue(null);
        candidates.Add(profile);
        studio.GetType().GetMethod("RefreshCustomGallery",Instance).Invoke(studio,null);
        studio.GetType().GetMethod("ShowGallery",Instance).Invoke(studio,new object[]{false});
        var filters=Field<IList>("filterButtons");
        Click((Button)filters[2]);
        Field<TextBlock>("chengmoCount").Text="已齐全 · 12 支";
        Arrange(760,520);
        var mode=Buttons(Field<Border>("builtinSwitch")).Last();
        Check(AutomationProperties.GetName(mode)=="内置笔刷"&&VisibleButton(mode).Bottom<=VisibleButton(open).Top,
            "Import covers the gallery selector or old tab name is present");
        Click(open);
        review=Field<FrameworkElement>("brushDetail");
        var confirm=ReviewAction(review,"角色插画",12);
        var options=Buttons(review).Where(b=>AutomationProperties.GetName(b).StartsWith("选择导入 ")).ToArray();
        Check(options.Length==12,"Missing per-brush choices");
        Click(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="清空"));
        Check(!confirm.IsEnabled||AutomationProperties.GetName(confirm)=="重新检查","Cannot submit an empty selection");
        Click(options[1]);Click(options[11]);
        var notices=(Panel)review.GetType().GetField("notices",Instance).GetValue(review);
        var selected=(TextBlock)notices.Children[0];
        Check(new[]{options[1],options[11]}.All(o=>selected.Text.Contains(AutomationProperties.GetName(o).Substring(5))),
            "Pinned summary should identify both brushes when the list scrolls");
        Check(options.Count(b=>AutomationProperties.GetItemStatus(b)=="已选择")==2&&
            (AutomationProperties.GetName(confirm)=="确认导入 2 支"||AutomationProperties.GetName(confirm)=="重新检查"),
            "Mixed group selection does not match confirmation");
        Click(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="返回内置笔刷"));
        Click(PackButton("基础练习"));
        Click(open);
        review=Field<FrameworkElement>("brushDetail");
        var action=ReviewAction(review,"基础练习",7);
        var summary=(Panel)review.GetType().GetField("summary",Instance).GetValue(review);
        if(AutomationProperties.GetName(action).StartsWith("确认导入"))
        {
            // A profile refresh between review and confirmation must require
            // a fresh decision, even when the settings folder has not moved.
            candidates[0]=assembly.GetType("AtriKeys.SaiProfile").GetMethod("Load",S)
                .Invoke(null,new object[]{folder.FullName});
            studio.GetType().GetMethod("RefreshCustomGallery",Instance).Invoke(studio,null);
            Click(action);
            Check(summary.Children.OfType<TextBlock>().Any(t=>t.Text.Contains("画笔库已切换或更新")),
                "Stale review did not stop at the profile switch");
            var busy=assembly.GetType("AtriKeys.ProfileSync").GetProperty("Busy",S);
            busy.SetValue(null,true,null);
            Click(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="重新检查"));
            busy.SetValue(null,false,null);
            Check(summary.Children.OfType<TextBlock>().Any(t=>t.Text.Contains("正在刷新")),
                "Busy profile did not explain why importing was paused");
        }
        Click(Buttons(review).Single(b=>AutomationProperties.GetName(b)=="返回内置笔刷"));
        Check(folder.GetFiles().Length==3&&Field<int>("brushGroup")==2,"Preview changed files or reset filter");
        Click((Button)filters[0]);
        Check(Field<IList>("visibleStudies").Count==7,"Returning from review changed the pack");
        Click(PackButton("角色插画"));
        var brushes=Field<IList>("visibleStudies");
        studio.GetType().GetMethod("ReviewSingleImport",Instance).Invoke(studio,new object[]{brushes[11]});
        ReviewSingle(12,"虹膜光点");
        studio.GetType().GetMethod("Navigate",Instance).Invoke(studio,new object[]{"workflow"});
        Arrange(760,520);
        Click(Buttons(Field<Grid>("workflowPacks")).Last());Arrange(760,520);
        var nav=studio.GetType().GetMethod("HandleWorkflowKey",Instance);
        nav.Invoke(studio,new object[]{Key.End,ModifierKeys.None});
        var step=Field<ScrollViewer>("workflowDetail");
        Button import=null;
        var until=DateTime.UtcNow.AddSeconds(5);
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            Arrange(760,520);
            import=Buttons(step).FirstOrDefault(b=>AutomationProperties.GetName(b)=="导入这支笔");
            if(import==null)Thread.Sleep(10);
        }while(import==null&&DateTime.UtcNow<until);
        Check(import!=null,"Workflow did not find the missing practice brush");
        VisibleButton(import);Click(import);Arrange(760,520);
        ReviewSingle(7,"折光描边");
        studio.GetType().GetMethod("ShowGallery",Instance).Invoke(studio,new object[]{true});
        var maintenance=studio.GetType().GetMethod("OpenBrushMaintenance",Instance);
        var active=candidates[0];
        var tools=(IList)active.GetType().GetField("Brushes",Instance).GetValue(active);
        maintenance.Invoke(studio,new object[]{active,tools[0]});
        Arrange(760,520);
        var overlay=Field<FrameworkElement>("maintenancePage");
        VisibleButton(Buttons(overlay).Single(b=>AutomationProperties.GetName(b)=="确认移除"));
        Click(Buttons(overlay).Single(b=>AutomationProperties.GetName(b)=="取消"));
        maintenance.Invoke(studio,new object[]{active,null});
        Arrange(760,520);
        VisibleButton(Buttons(Field<FrameworkElement>("maintenancePage")).Single(b=>AutomationProperties.GetName(b)=="备份当前画笔库"));
        key.Invoke(studio,new object[]{Key.Escape,ModifierKeys.None});
        Check(Field<object>("maintenancePage")==null&&folder.GetFiles().Length==3,"Maintenance cancellation must not touch the profile");
        candidates.Clear();
        studio.GetType().GetMethod("RefreshCustomGallery",Instance).Invoke(studio,null);
        Console.WriteLine("PASS Both brush packs, filters, details, import preview and cancel at 760");
    }

    static void BrushPaths(Assembly assembly)
    {
        string[] names={"长弧","轻重","排线","铺色","发束","眼线","流星"};
        var study=assembly.GetType("AtriKeys.BrushStudy");
        var all=Field<IList>("visibleStudies");
        var pair=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(study));
        pair.Add(all[0]);pair.Add(all[1]);
        studio.GetType().GetMethod("ShowStudyCompare",Instance).Invoke(studio,new object[]{pair});
        var page=Field<Grid>("comparePage");
        Arrange(760,520);
        var compare=new[]{"原预览"}.Concat(names).Select(name=>
            Buttons(page).Single(b=>AutomationProperties.GetName(b)=="对比"+name)).ToArray();
        PathLayout(compare);
        foreach(var button in compare.Skip(5))
        {
            Click(button);
            Check(compare.All(b=>(AutomationProperties.GetItemStatus(b)=="已选择")==(b==button)),
                "Wrong comparison mode after "+AutomationProperties.GetName(button));
        }
        studio.GetType().GetMethod("CloseBrushCompare",Instance).Invoke(studio,null);
        studio.GetType().GetMethod("Navigate",Instance).Invoke(studio,new object[]{"lab"});
        var modes=Field<IList>("labModes").Cast<Button>().ToArray();
        Check(modes.Select(b=>((TextBlock)b.Content).Text).SequenceEqual(names),"Unexpected editor path order");
        PathLayout(modes.Concat(new[]{Field<Button>("labUndo"),Field<Button>("labPlay")}).ToArray());
        var pad=Field<FrameworkElement>("labPad");
        var type=pad.GetType();
        type.GetMethod("Start",Instance).Invoke(pad,new object[]{new Point(15,16),.3,(byte)2,10});
        type.GetMethod("Record",Instance).Invoke(pad,new object[]{new Point(85,32),.7,100,false});
        type.GetMethod("Finish",Instance).Invoke(pad,null);
        Func<string> save=()=>(string)type.GetMethod("Serialize",Instance).Invoke(pad,null);
        string drawing=save();
        Check(drawing.Length>0,"Synthetic input was not recorded");
        var packet=assembly.GetType("AtriKeys.PenPacket");
        var begin=packet.GetField("Begin",Instance);
        var time=packet.GetField("Time",Instance);
        int[] strokes={3,4,3};
        for(int i=4;i<modes.Length;i++)
        {
            Click(modes[i]);
            var packets=(IList)type.GetField("packets",Instance).GetValue(pad);
            int starts=0;
            for(int j=0;j<packets.Count;j++)
            {
                if(!(bool)begin.GetValue(packets[j]))continue;
                if(j>0)Check((int)time.GetValue(packets[j])>(int)time.GetValue(packets[j-1]),
                    "Missing lift between strokes for "+names[i]);
                starts++;
            }
            Check(Field<int>("labPreset")==i&&starts==strokes[i-4],"Wrong stroke boundaries for "+names[i]);
        }
        Click(Field<Button>("labUndo"));
        Check(save()==drawing,"Undo lost the original pen input after switching paths");
        Console.WriteLine("PASS Editor and comparison paths at 760 / 1180, stroke boundaries and pen undo");
    }

    [STAThread]
    static int Main()
    {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        File.WriteAllText("窗口设置.ini","page=brushes\nmotion=reduced\ncompact=0\n");
        var assembly = Assembly.LoadFrom("SAITRI.exe");
        var usage = Activator.CreateInstance(assembly.GetType("AtriKeys.ShortcutUsage"),true);
        studio = (Window)Activator.CreateInstance(assembly.GetType("AtriKeys.StudioWindow"),Instance,null,
            new object[]{usage,new Func<bool>(()=>false)},null);
        shell = (FrameworkElement)studio.Content;
        studio.Width=1050;
        studio.Height=710;
        Fit(800,542,true);
        Fit(760,520,true);
        Toggle();
        Fit(760,520,false);
        Fit(1180,800,false);
        Check(studio.Width==1050 && studio.Height==710,"Normal dimensions were lost.");
        Fit(920,660,false);
        Toggle();
        Fit(760,520,true);
        Toggle();
        Fit(800,542,false);
        Fit(920,660,true);
        Check(File.ReadAllText("窗口设置.ini").Contains("compact=1"),"Automatic rail changed the manual preference.");
        Toggle();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Workflow();
        SwitchPacks();
        ImportReview(assembly);
        BrushPaths(assembly);
        Check(new WindowInteropHelper(studio).Handle==IntPtr.Zero,"Unexpected native window.");
        Console.WriteLine("PASS Small screens, brush toolbar, manual rail and normal layout restoration");
        return 0;
    }
}
