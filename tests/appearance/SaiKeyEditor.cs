using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The installed profile is never discovered. The simulated host only changes a
// boolean; no hotkeys are registered and no keys leave the test dispatcher.
internal static class SaiKeyEditor
{
    const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type sync,keys,guide;
    static Window studio;
    static FrameworkElement root;
    static object sheet;
    static string fixture,pen;
    static bool host = true;
    static int checks;
    static T Field<T>(object obj,string name) { return (T)obj.GetType().GetField(name,I).GetValue(obj); }
    static T Read<T>(Type type,string name) { return (T)type.GetProperty(name,S).GetValue(null,null); }
    static object Call(object obj,string name,params object[] args)
    {
        return obj is Type ? ((Type)obj).GetMethod(name,S).Invoke(null,args) : obj.GetType().GetMethod(name,I).Invoke(obj,args);
    }
    static void Check(bool ok,string text) { if (!ok) throw new Exception(text); checks++; }
    static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Wait(Func<bool> ready,string reason)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(8);
        do { Pump(); if (ready()) return; Thread.Sleep(12); } while (DateTime.UtcNow < limit);
        throw new Exception("Timeout "+reason);
    }
    static void Arrange(int w=1160,int h=792)
    {
        Call(studio,"FitWorkArea",(double)w,(double)h);
        root.Measure(new Size(w,h));
        root.Arrange(new Rect(0,0,w,h));
        root.UpdateLayout();
        Pump();
        root.UpdateLayout();
    }
    static void Capture(string name)
    {
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var s=File.Create(name+".png")) encoder.Save(s);
    }
    static T Find<T>(DependencyObject obj,string name) where T : FrameworkElement
    {
        var element = obj as T;
        if (element!=null && AutomationProperties.GetName(element)==name) return element;
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
        {
            var found=Find<T>(VisualTreeHelper.GetChild(obj,i),name);
            if (found!=null) return found;
        }
        return null;
    }
    static Button Button(string name)
    {
        var button=Find<Button>(root,name);
        if(button==null) throw new Exception("Missing "+name);
        return button;
    }
    static void Visible(Button b)
    {
        var area=b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
        var visible=area;
        for(Visual p=b;p!=root;p=(Visual)VisualTreeHelper.GetParent(p))
        {
            var clip=VisualTreeHelper.GetClip(p);
            if (clip!=null) visible.Intersect(p.TransformToAncestor(root).TransformBounds(clip.Bounds));
        }
        visible.Intersect(new Rect(root.RenderSize));
        Check(area.Width>20 && area.Height>18 && visible.Width>=area.Width-1 && visible.Height>=area.Height-1,
            "Clipped button "+AutomationProperties.GetName(b)+" at "+root.RenderSize);
    }
    static void Click(string name)
    {
        var b=Button(name);
        Check(b.IsEnabled,"Disabled "+name);
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,b));
        Arrange((int)root.ActualWidth,(int)root.ActualHeight);
    }
    static void KeyPress(Key key,ModifierKeys mods=ModifierKeys.None)
    {
        Check((bool)Call(studio,"HandleCatalogKey",key,mods),"Unhandled "+key);
        Arrange((int)root.ActualWidth,(int)root.ActualHeight);
    }
    static object Selected() { return Field<object>(sheet,"selected"); }
    static void Choose(int id)
    {
        var list=Field<ListBox>(sheet,"list");
        var target=list.Items.Cast<object>().First(t=>Field<int>(t,"Id")==id);
        list.SelectedItem=target;
        list.ScrollIntoView(target);
        Arrange((int)root.ActualWidth,(int)root.ActualHeight);
    }
    static void Record(Key key, ModifierKeys mods=ModifierKeys.None)
    {
        Click("录入新快捷键");
        KeyPress(key,mods);
    }
    static void Setup()
    {
        fixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"样例 配置","settings");
        var folder=Directory.CreateDirectory(Path.Combine(fixture,"custool","nrm")).FullName;
        pen=Path.Combine(folder,"1.saitdat");
        Action<string,string> write=(file,text)=>File.WriteAllText(Path.Combine(folder,file),text+"\n.\n--EOF--\n",new UTF8Encoding(false));
        write("_0.saitset","curgid=I:1\n.\n0=1\n1=2");
        write("_1.saitgrp","name=U:常用\nvkc=I:0\n.\n0=1\n1=2\n2=3\n3=4");
        write("1.saitdat","tidstr=S:pencil\nname=U:起稿铅笔\nvkc=I:81\ncursize=I:180");
        write("2.saitdat","tidstr=S:pencil\nname=U:轮廓勾线\nvkc=I:68");
        write("3.saitdat","tidstr=S:eraser\nname=U:橡皮擦\nvkc=I:69");
        write("4.saitdat","tidstr=S:bucket\nname=U:油漆桶\nvkc=I:0");
        var group=new StringBuilder("name=U:特殊\nvkc=I:0\n.\n");
        for(int n=5;n<155;n++)
        {
            group.AppendLine((n-5)+"="+n);
            write(n+".saitdat","tidstr=S:brush\nname=U:"+(n==5?"头发高光":n==6?"双线发丝":"水彩练习 "+n)+"\nvkc=I:"+(n==6?"69":"0"));
        }
        write("_2.saitgrp",group.ToString());
        File.WriteAllText("窗口设置.ini","page=catalog\nmotion=reduced\ntheme=dark\n");
        File.WriteAllText("SAI2同步.ini","Folder=\nDismissed=1\nCommands=0\n");
    }
    static string Text() {return Field<TextBlock>(sheet,"message").Text;}
    static void State(string expected)
    {
        Call(sheet,"Recheck");Arrange();
        var indicator=Field<DockPanel>(sheet,"receiptPanel");
        Check(indicator.Visibility==Visibility.Visible&&AutomationProperties.GetName(indicator)==expected,
            "expected "+expected+" got "+AutomationProperties.GetName(indicator));
    }
    static void DispatchChecks(Assembly assembly)
    {
        int registration=0,removed=0,count=0,sent=0,held=0;
        IntPtr document=IntPtr.Zero;
        bool available=true;
        var live=assembly.GetType("AtriKeys.SaiLiveKeys",true);
        var router=Activator.CreateInstance(live,I,null,new object[]{
            new Func<IntPtr>(()=>document),
            new Action<int>(key=>{if(key==0x77)count++;}),
            new Func<int,int,bool>((id,key)=>{registration=id;return available && key==0x77;}),
            new Action<int>(id=>removed++),
            new Func<int,bool>(key=>key==held),
            new Func<int[],bool>(seq=>{if(seq.SequenceEqual(new[]{17,90,-90,-17}))sent++;return true;})
        },null);
        try
        {
            var meta=new IntPtr(0x77 << 16);
            Check(registration==0 && !(bool)Call(router,"Claims",0x77),"no canvas, no reservation");
            State("待画布启用");
            document=new IntPtr(1);
            Call(router,"Update");
            Check(registration>100 && (bool)Call(router,"Claims",0x77),"canvas registers exact key");
            State("临时生效");
            Call(router,"Dispatch",registration,new IntPtr(0x76 << 16));
            Check(sent==0 && count==0,"stale chord ignored");
            Call(router,"Dispatch",registration,meta);
            Check(sent==1 && count==1,"command dispatch once, count original once");
            held=1;
            Call(router,"Dispatch",registration,meta);
            Check(sent==1 && count==1,"pen or mouse contact blocks commands");
            held=0x10;
            Call(router,"Dispatch",registration,meta);
            Check(Field<bool>(router,"sending"),"extra modifier held");
            int previous=registration;
            document=IntPtr.Zero;
            Call(router,"Update");
            held=0;
            Wait(()=>!Field<bool>(router,"sending"),"cancel command on focus loss");
            Check(sent==1 && count==1 && removed==1 && !(bool)Call(router,"Claims",0x77),
                "dialog, text focus or other app cancels delayed input and releases reservation");
            available=false;
            document=new IntPtr(2);
            Call(router,"Update");
            Check(!(bool)Call(router,"Claims",0x77),"foreign registration was not replaced");
            State("有冲突");Click("同步记录");
            Click("筛选有冲突");Check(AutomationProperties.GetItemStatus(Button("筛选有冲突"))=="已选择","filter conflict");
            Capture("keys-report");Click("返回键位");
            document=IntPtr.Zero;
            Call(router,"Update");
            available=true;
            document=new IntPtr(3);
            Call(router,"Update");State("临时生效");
            Check(!(bool)Call(router,"Dispatch",previous,meta) && sent==1,"old activation not replayed in a new document");
            document=IntPtr.Zero;
            Call(router,"Dispatch",registration,meta);
            Check(sent==1 && count==1,"foreground rechecked before sending");
        }
        finally { ((IDisposable)router).Dispose(); }
        Check(removed==2,"shutdown releases remaining hotkeys");
    }

    static void Schemes()
    {
        string folder = Path.GetDirectoryName(pen), line = Path.Combine(folder,"2.saitdat");
        Func<int,int,bool> native=(a,b)=>File.ReadAllText(pen).Contains("vkc=I:"+a+"\n") &&
            File.ReadAllText(line).Contains("vkc=I:"+b+"\n");
        Func<int,int,bool> alias=(id,key)=>((IEnumerable)Call(keys,"Active",Read<object>(sync,"Current")))
            .Cast<object>().Any(m=>Field<int>(m,"Id")==id && Field<int>(m,"After")==key);
        Click("键位方案");
        Visible(Button("保存方案"));
        Capture("plans-empty");
        Click("填入插画");
        Click("保存方案");
        Visible(Button("查看方案 插画"));
        Check(!Button("当前方案").IsEnabled && ((IList)Call(keys,"LoadSchemes")).Count==1,"saved initial scheme");
        Field<TextBox>(sheet,"schemeField").Text="插画";
        Click("保存方案");
        Check(Field<TextBlock>(sheet,"summary").Text.Contains("同名"),"duplicate requires explicit replace");
        Field<TextBox>(sheet,"schemeField").Clear();
        KeyPress(Key.Escape);
        Click("选键 D");
        Check(Field<int>(Selected(),"Id")==2 && native('Q','D'),"idle occupied key locates other tool without writing");
        Visible(Button("交换键位"));
        Click("定位 起稿铅笔");
        Check(Field<int>(Selected(),"Id")==1,"conflict owner link navigates back");
        Record(Key.E);
        Check(Find<Button>(root,"定位 橡皮擦")!=null && Find<Button>(root,"定位 双线发丝")!=null &&
            Button("交换键位").Visibility==Visibility.Collapsed,"shared key lists both tools and forbids swap");
        Capture("keys-shared");
        Record(Key.D);
        Click("交换键位");
        Check(Read<int>(keys,"PendingCount")==2 && native('Q','D') && alias(1,'D') && alias(2,'Q'),
            "both temporary mappings while host remains open");
        var liveType=keys.Assembly.GetType("AtriKeys.SaiLiveKeys",true);
        int unregisters=0;
        var router=Activator.CreateInstance(liveType,I,null,new object[]{
            new Func<IntPtr>(()=>new IntPtr(1)),new Action<int>(chord=>{}),
            new Func<int,int,bool>((id,chord)=>chord!='Q'),new Action<int>(id=>unregisters++),
            new Func<int,bool>(key=>false),new Func<int[],bool>(events=>false)},null);
        Check(unregisters==1 && !(bool)Call(router,"Claims",(int)'D'),"unavailable key releases both sides of a swap");
        ((IDisposable)router).Dispose();
        Choose(4);Record(Key.P);Click("同步到 SAI2");
        Check(Read<int>(keys,"PendingCount")==3 && alias(4,'P'),"another brush can join a pending swap");
        Click("同步记录");
        Visible(Button("取消整组"));
        Capture("plans-wait");
        Click("取消整组");
        Check(Read<int>(keys,"PendingCount")==0 && !alias(1,'D') && native('Q','D'),"paired cancellation");
        Click("返回键位");
        Choose(1); Record(Key.D); Click("交换键位");
        KeyPress(Key.Escape);
        var linked=Read<object>(sync,"Current");
        Call(sync,"Disconnect");
        Check(Read<int>(keys,"PendingCount")==0 && ((IList)Call(keys,"LoadSchemes")).Count==0,"detached scheme is hidden");
        Call(sync,"Link",linked,true);
        Wait(()=>!Read<bool>(sync,"Busy"),"reload queue");
        Check(Read<int>(keys,"PendingCount")==2 && alias(1,'D') && ((IList)Call(keys,"LoadSchemes")).Count==1,
            "per-profile exchange and scheme reopened");
        Click("SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        host=false;
        Call(keys,"TryApply");
        Wait(()=>!Read<bool>(keys,"Writing"),"apply swap");
        Check(native('D','Q') && Read<int>(keys,"PendingCount")==0,"both changed after exit");
        Click("同步记录");
        Visible(Button("恢复整组"));
        Click("键位方案");
        Click("填入线稿");
        Click("保存方案");
        Click("查看方案 插画");
        Visible(Button("应用方案"));
        Visible(Button("切换到 插画"));
        Check(AutomationProperties.GetItemStatus(Button("查看方案 线稿"))=="已匹配","matching scheme is separate from preview selection");
        Capture("plans-dark");
        Arrange(760,520);
        Visible(Button("保存方案"));Visible(Button("应用方案"));Visible(Button("返回键位"));
        Visible(Button("切换到 插画"));
        Capture("plans-small");
        Click("应用方案");
        Wait(()=>!Read<bool>(keys,"Writing"),"restore native scheme");
        Arrange();
        Check(native('Q','D'),"restored saved layout");
        Visible(Button("恢复整组"));Click("恢复整组");
        Wait(()=>!Read<bool>(keys,"Writing"),"revert scheme");
        Check(native('D','Q'),"undo restores both assignments");
        Click("键位方案");
        Click("查看方案 插画");
        Call(studio,"ChooseTheme","light");Arrange();
        Capture("plans-light");
        host=true;
        Click("切换到 插画");
        Check(Read<int>(keys,"PendingCount")==2 && native('D','Q'),"one-click queued switch");
        Click("键位方案");
        Click("查看方案 插画");
        Check(!Button("待同步").IsEnabled&&AutomationProperties.GetItemStatus(Button("查看方案 插画"))=="待同步",
            "pending changes are distinguished from confirmed native values");
        Click("切换到 线稿");
        Check(Read<int>(keys,"PendingCount")==2&&native('D','Q'),"quick switching over a queue requests review first");
        Capture("plans-return");
        Click("应用方案");
        Check(Read<int>(keys,"PendingCount")==0 && native('D','Q'),"switch back without native write");
        OrbitLink();
        host=false;
        Click("键位方案");Click("查看方案 插画");Click("应用方案");
        Wait(()=>!Read<bool>(keys,"Writing"),"apply original");
        Check(native('Q','D'),"original layout after repeated switching");
        Click("返回键位");Choose(4);Record(Key.R,ModifierKeys.Control|ModifierKeys.Shift);Click("保存映射");
        Click("键位方案");Click("填入上色");Click("保存方案");
        Capture("plans-palette");
        Click("查看方案 线稿");
        Check(AutomationProperties.GetItemStatus(Button("查看方案 上色"))=="已匹配","runtime mapping included in active scheme");
        Click("切换到 插画");
        Check(!alias(4,0x50052) && native('Q','D'),"scheme deactivates a runtime-only alias");
        Click("恢复整组");
        Check(alias(4,0x50052) && Read<int>(keys,"PendingCount")==0,"undo restores runtime-only alias");
        Click("键位方案");Click("查看方案 插画");Click("应用方案");
        Click("键位方案");Click("查看方案 线稿");Click("更新方案");Click("确认更新");
        Check(!Button("当前方案").IsEnabled,"explicit scheme overwrite");
        Click("删除方案");Click("确认删除");
        Check(((IList)Call(keys,"LoadSchemes")).Count==2 && native('Q','D'),"deleting a scheme never edits the host");
        Click("返回键位");
        Call(studio,"ChooseTheme","dark");
        host=true;
        Choose(1);
    }

    static void OrbitLink()
    {
        Call(studio,"CloseSaiKeys");
        Call(studio,"Navigate","orbit");Arrange();
        var editor=Field<object>(studio,"orbitPage");
        var book=Field<object>(editor,"book");
        var library=Field<object>(editor,"draft");
        var plan=((IList)Field<object>(library,"Plans"))[0];
        plan.GetType().GetField("Keys",I).SetValue(plan,"插画");
        Click("每页 6 支");
        Click("录入上一支");
        Call(editor,"Handle",Key.F6,ModifierKeys.Control|ModifierKeys.Shift);
        Arrange();Click("保存并应用");
        Visible(Button("确认切换"));
        Check(Read<int>(keys,"PendingCount")==0,"review before changing key plan");
        Capture("orbit-link");
        Click("返回布局");
        Check(Read<int>(keys,"PendingCount")==0,"back keeps native keys");
        Click("保存并应用");Click("确认切换");
        Check(Read<int>(keys,"PendingCount")==2&&File.ReadAllText(pen).Contains("vkc=I:68"),"linked change queued as one group");
        var actual=Call(book,"CurrentPlan",fixture);
        Check(Field<string>(actual,"Keys")=="插画"&&Field<int>(actual,"Count")==6,"linked work plan saved");
        Call(keys,"CancelPlan");
        Call(studio,"Navigate","catalog");Arrange();
        Click("SAI2 键位");sheet=Field<object>(studio,"keySheet");
        Choose(1);Record(Key.F6,ModifierKeys.Control|ModifierKeys.Shift);
        Check(!Field<Button>(sheet,"accept").IsEnabled&&Text().Contains("上一支"),"picker chord is not reassigned");
        Button("前往环形选笔");
        Choose(2);
    }

    static void Run()
    {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        Setup();
        var assembly=Assembly.LoadFrom("SAITRI.exe");
        sync=assembly.GetType("AtriKeys.ProfileSync",true);
        keys=assembly.GetType("AtriKeys.SaiKeySync",true);
        guide=assembly.GetType("AtriKeys.GuideData",true);
        var samples=(string[])Call(guide,"DefaultLines");
        string legacy="绘画\tQ\t纸纹起稿\t用带纸纹的浅线找头型、发束和衣褶的大走向。\t草稿 草图 铅笔 起形 qigao caogao sketch pencil";
        File.WriteAllLines("快捷键.tsv",samples.Select(line=>line.StartsWith("绘画\tQ\t")?legacy:line));
        Call(guide,"LoadApp");
        keys.GetField("Running",S).SetValue(null,new Func<bool>(()=>host));
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Call(sync,"Start");
        Call(sync,"Detect",fixture);
        Wait(()=>!Read<bool>(sync,"Busy"),"read");
        var usage=Activator.CreateInstance(assembly.GetType("AtriKeys.ShortcutUsage"),true);
        studio=(Window)Activator.CreateInstance(assembly.GetType("AtriKeys.StudioWindow"),I,null,
            new object[]{usage,new Func<bool>(()=>false)},null);
        root=(FrameworkElement)studio.Content;
        Arrange();
        Visible(Button("SAI2 键位"));
        Click("SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        Visible(Button("关联并设置"));
        Click("关联并设置");
        Wait(()=>!Read<bool>(sync,"Busy"),"link");
        Arrange();
        Check(Read<string>(sync,"Source")==fixture && Field<int>(Selected(),"Id")==1,"linked folder and initial target");
        var imported=((IEnumerable)Call(guide,"Search","")).Cast<object>().Single(t=>Field<int>(t,"Chord")=='Q');
        Check(Field<object>(imported,"Sources")!=null && File.ReadAllText("快捷键.tsv").Contains(legacy),
            "3.0 sample does not mask actual Q assignment or require rewriting the manual");
        Check(Field<ListBox>(sheet,"list").ItemContainerGenerator.ContainerFromIndex(140)==null,"list not virtualized");
        Capture("keys-dark");
        Schemes();
        Click("选键 Ctrl");
        Click("选键 Shift");
        Click("选键 R");
        Check(Field<int>(sheet,"proposed")==0x50052 && Field<Button>(sheet,"accept").IsEnabled,"onscreen chord");
        Choose(2);
        Choose(1);
        Click("录入新快捷键");
        KeyPress(Key.Escape);
        Check(!Field<bool>(sheet,"recording") && Field<int>(sheet,"proposed")==-1,"Esc cancels recording only");
        Record(Key.D);
        Check(!Field<Button>(sheet,"accept").IsEnabled && Text().Contains("轮廓勾线"),"collision disabled");
        Capture("keys-conflict");
        Record(Key.P);
        Click("同步到 SAI2");
        Check(Read<int>(keys,"PendingCount")==1 && File.ReadAllText(pen).Contains("vkc=I:81"),"held change did not write");
        Check((string)Call(usage,"MatchChord",(int)'P')=="P","shortcut visible to usage while waiting");
        Arrange(760,520);
        Visible(Button("取消待同步"));
        Visible(Button("刷新配置"));
        Capture("keys-small");
        State("待写入");
        Click("取消待同步");
        Check(Read<int>(keys,"PendingCount")==0 && (string)Call(usage,"MatchChord",(int)'Q')=="Q","cancel returns original");
        Record(Key.P);
        Click("同步到 SAI2");
        host=false;
        Wait(()=>Read<int>(keys,"PendingCount")==0 && !Read<bool>(keys,"Writing"),"automatic host exit write");
        Arrange(760,520);
        Check(File.ReadAllText(pen).Contains("vkc=I:80") && Text().Contains("已写入"),"applied and reread");
        State("已生效");
        host=true;
        Record(Key.K);
        Click("同步到 SAI2");
        Check(Read<int>(keys,"PendingCount")==1,"change after native assignment");
        Click("取消待同步");
        Record(Key.K,ModifierKeys.Control);
        Click("保存映射");
        Check(Call(usage,"MatchChord",0x1004b)!=null,"temporary mapping over native undo");
        Click("移除映射");
        Check(Text().Contains("原键为 Q"),"cancelled edit and removed mapping preserve native undo");
        host=false;
        Click("恢复原键");
        Wait(()=>!Read<bool>(keys,"Writing"),"undo");
        Check(File.ReadAllText(pen).Contains("vkc=I:81"),"undo kept source");
        Choose(4);
        Record(Key.G);
        Click("同步到 SAI2");
        Wait(()=>!Read<bool>(keys,"Writing"),"unassigned");
        Check((string)Call(usage,"MatchChord",(int)'G')=="G","unassigned now bound");
        Click("清除工具键");
        Click("同步到 SAI2");
        Wait(()=>!Read<bool>(keys,"Writing"),"unbind");
        Check(Call(usage,"MatchChord",(int)'G')==null,"unbind removes key from usage");
        Choose(3);
        Record(Key.H);
        Click("同步到 SAI2");
        Wait(()=>!Read<bool>(keys,"Writing"),"reassign shared key");
        Click("恢复原键");
        Wait(()=>!Read<bool>(keys,"Writing"),"restore original shared key");
        string folder=Path.GetDirectoryName(pen);
        Check(File.ReadAllText(Path.Combine(folder,"3.saitdat")).Contains("vkc=I:69") &&
            File.ReadAllText(Path.Combine(folder,"6.saitdat")).Contains("vkc=I:69"),"undo can restore originally shared key");
        Call(studio,"ChooseTheme","light");
        Arrange();
        Choose(2);
        Record(Key.R,ModifierKeys.Control|ModifierKeys.Shift);
        Click("保存映射");
        Check((string)Call(usage,"MatchChord",0x50052)=="Ctrl + Shift + R","tool chord maps");
        Capture("keys-light");
        Click("移除映射");
        Click("命令映射");
        var list=Field<ListBox>(sheet,"list");
        list.SelectedItem=list.Items.Cast<object>().First(t=>Field<int>(t,"Key")==0x1005a);
        Record(Key.F8);
        Click("保存映射");
        Check((string)Call(usage,"MatchChord",0x77)=="F8","command mapping exposed to usage");
        DispatchChecks(assembly);
        Capture("keys-command");
        Click("移除映射");
        Check(Call(usage,"MatchChord",0x77)==null,"remove live mapping");
        Click("工具与分组");
        Field<TextBox>(sheet,"filter").Text="头发";
        Check(Field<int>(Selected(),"Id")==5,"search selects matching tool");
        KeyPress(Key.Escape);
        KeyPress(Key.Escape);
        Check(Field<object>(studio,"keySheet")==null && !Read<bool>(keys,"Writing"),"Esc closes sheet");
        Arrange(760,520);
        Visible(Button("新增快捷键"));
        Visible(Button("SAI2 键位"));
        Capture("keys-catalog");
        Click("编辑 轮廓勾线");
        Field<TextBox>(studio,"entryKeys").Text="P";
        Click("设置 SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        Check(Field<int>(sheet,"proposed")=='P' && Field<int>(Selected(),"Id")==2,"typed change forwarded to the exact tool");
        KeyPress(Key.Escape);
        Check(!File.ReadAllText("快捷键.tsv").Contains("\tP\t"),"no manual edit when forwarding to SAI2");
        host=true;
        Click("SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        Choose(2);
        Record(Key.P);
        Click("同步到 SAI2");
        Choose(5);
        Record(Key.F);
        Click("同步到 SAI2");
        Check(Read<int>(keys,"PendingCount")==2,"multiple queued choices");
        KeyPress(Key.Escape);
        object active=Read<object>(sync,"Current");
        Call(sync,"Disconnect");
        Check(Read<int>(keys,"PendingCount")==0 && File.ReadAllText("快捷键.tsv").Contains(legacy),
            "disconnect suspends jobs and restores manual");
        var otherTool=Path.Combine(folder,"2.saitdat");
        File.WriteAllText(otherTool,File.ReadAllText(otherTool).Replace("vkc=I:68","vkc=I:73"));
        Call(sync,"Link",active,true);
        Wait(()=>!Read<bool>(sync,"Busy"),"resume original profile");
        Check(Read<int>(keys,"PendingCount")==2,"profile-specific pending work persisted");
        host=false;
        Call(keys,"TryApply");
        Wait(()=>!Read<bool>(keys,"Writing") && Read<int>(keys,"PendingCount")==1,"unrelated item can finish after conflict");
        Check(File.ReadAllText(otherTool).Contains("vkc=I:73") && Call(keys,"Failure",2)!=null &&
            File.ReadAllText(Path.Combine(folder,"5.saitdat")).Contains("vkc=I:70"),"competing host edit protected");
        Click("SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        Check(Field<int>(Selected(),"Id")==2 && Text().Contains("原键"),"returns to unresolved choice");
        Click("取消待同步");
        var replaced=Path.Combine(folder,"5.saitdat");
        File.WriteAllText(replaced,File.ReadAllText(replaced).Replace("头发高光","新工具"));
        Call(sync,"Poll",true);
        Wait(()=>!Read<bool>(sync,"Busy"),"external replacement");
        Choose(5);
        Check(Field<object>(sheet,"existing")==null,"old undo not offered for reused id");
        Record(Key.K);
        Check(Field<Button>(sheet,"accept").IsEnabled,"renamed tool can be configured again");
        File.WriteAllText(pen,File.ReadAllText(pen).Replace("cursize=I:180","cursize=I:215"));
        Call(sync,"Poll",true);
        Wait(()=>!Read<bool>(sync,"Busy"),"unrelated tool refresh");
        Check(Field<int>(Selected(),"Id")==5 && Field<int>(sheet,"proposed")=='K' &&
            Field<Button>(sheet,"accept").IsEnabled,"unrelated changes keep open draft");
        File.WriteAllText(replaced,File.ReadAllText(replaced).Replace("vkc=I:70","vkc=I:74"));
        Call(sync,"Poll",true);
        Wait(()=>!Read<bool>(sync,"Busy"),"draft original changed");
        Check(Field<int>(sheet,"original")=='J' && Field<int>(sheet,"proposed")==-1 &&
            !Field<Button>(sheet,"accept").IsEnabled,"do not submit an obsolete draft after external key change");
        KeyPress(Key.Escape);
        active=Read<object>(sync,"Current");
        Call(sync,"Disconnect");
        string store=Directory.GetFiles(".","*.keys.tsv").Single();
        byte[] saved=File.ReadAllBytes(store);
        File.WriteAllText(store,"invalid");
        Call(sync,"Link",active,true);
        Wait(()=>!Read<bool>(sync,"Busy"),"incomplete local settings");
        Click("SAI2 键位");
        sheet=Field<object>(studio,"keySheet");
        Check(Read<string>(keys,"Error")!=null && File.ReadAllText(store)=="invalid","bad store remains untouched");
        File.WriteAllBytes(store,saved);
        Click("刷新配置");
        Wait(()=>!Read<bool>(sync,"Busy"),"restore local settings");
        Check(Read<string>(keys,"Error")==null,"refresh can resume after a local read error");
        KeyPress(Key.Escape);
        var apps=assembly.GetType("AtriKeys.DrawingApps",true);
        var ps=((Array)apps.GetField("All",S).GetValue(null)).GetValue(1);
        Check((bool)Call(studio,"ChangeApplication",ps,null),"switch to Photoshop");
        Arrange();
        Check(Field<Button>(studio,"saiKeysButton").Visibility==Visibility.Collapsed,"Photoshop hides SAI shortcuts");
        Check(new WindowInteropHelper(studio).Handle==IntPtr.Zero,"no native window");
        Call(sync,"Stop");
        Console.WriteLine("PASS SAI2 key editor {0} checks, activation, conflict, delayed sync, undo, commands, Photoshop isolation",checks);
    }
    [STAThread] static int Main()
    {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine("FAIL key editor after {0}: {1}",checks,e);return 1; }
    }
}
