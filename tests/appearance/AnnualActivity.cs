using System;
using System.IO;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// Independent WPF visual tree. No app entry point, HWND, wall clock, input hook or external profile.
static class AnnualActivity
{
    const BindingFlags I = BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags S = BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const string AppFile="绘画软件.ini";
    static readonly string[] LegacyPaths={Path.GetFullPath("旧版工具.exe"),Path.GetFullPath("My Paint.exe")};
    static DateTime today = new DateTime(2024,2,28);
    static Assembly lib;
    static Window studio;
    static object store;
    static int passed;
    static Type T(string name) { return lib.GetType("AtriKeys."+name,true); }
    static object New(string name,params object[] args) { return Activator.CreateInstance(T(name),I,null,args,Inv); }
    static object Field(object x,string name) {
        var type=x as Type;
        return (type??x.GetType()).GetField(name,type==null?I:S).GetValue(type==null?x:null);
    }
    static object Call(object x,string name,params object[] args) {
        var type=x as Type;
        return (type??x.GetType()).GetMethod(name,type==null?I:S).Invoke(type==null?x:null,args);
    }
    static object F(string name) { return Field(studio,name); }
    static object[] Days { get { return (object[])F("annualDays"); } }
    static object Day(int ago) { return Days[Days.Length-1-ago]; }
    static FrameworkElement Cell(int ago) { return (FrameworkElement)Field(Day(ago),"View"); }
    static Border Square(int ago) { return (Border)Field(Day(ago),"Square"); }
    static decimal Count(int ago) { return (decimal)Field(Day(ago),"Count"); }
    static decimal Total { get { return (decimal)Field(F("displayedUsage"),"Total"); } }
    static string Hint(int ago) { return (string)Cell(ago).ToolTip; }
    static void Check(bool ok,string label) {
        if(!ok)throw new Exception("FAIL "+label);
        Console.WriteLine("PASS "+label); passed++;
    }
    static void Layout(double w=1180,double h=792) {
        var shell=(FrameworkElement)studio.Content;
        shell.Measure(new Size(w,h));shell.Arrange(new Rect(0,0,w,h));shell.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
    }
    static void Refresh() { Call(studio,"RefreshStatistics");Layout(); }
    static void Click(object b) { ((Button)b).RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b)); Layout(); }
    static void Period(string period,decimal expected) {
        Click(((IDictionary)F("usagePeriods"))[Enum.Parse(T("UsagePeriod"),period)]);
        Check(Total==expected,"range "+period+" total "+expected);
    }
    static void Record(int n) { for(int i=0;i<n;i++)Call(store,"Record","Q");Refresh(); }
    static void SelectApp(string id) {
        var apps=(IList)Field(T("DrawingApps"),"All");
        var controls=(Button[])F("appButtons");
        int target=apps.IndexOf(apps.Cast<object>().Single(x=>(string)Field(x,"Id")==id));
        var old=F("annualRows");
        Click(controls[target]);
        Refresh();
        Check(controls.Length==2 && AutomationProperties.GetItemStatus(controls[target])=="已选择" &&
            AutomationProperties.GetItemStatus(controls[1-target])=="", "one active workspace button "+id);
        Check((string)F("usageApp")==id && F("annualRows")!=old, "isolated workspace "+id);
    }
    static string Row(int ago,int count) {
        return today.AddDays(-ago).ToString("yyyy-MM-dd",Inv)+"\tQ\t"+count+"\tFixture";
    }
    static void VerifyGrid() {
        var rows=(Grid)F("annualRows");
        var slots=new HashSet<int>();
        bool ok=Days.Length==365 && rows.Children.Count==369;
        for(int ago=0;ago<Days.Length;ago++) {
            var date=today.AddDays(-ago);
            var el=Cell(ago);var square=Square(ago);
            int r=Grid.GetRow(el), c=Grid.GetColumn(el);
            var note=Hint(ago);
            ok &= (DateTime)Field(Day(ago),"Date")==date &&
                slots.Add(c*7+r) && c>=1 && c<rows.ColumnDefinitions.Count &&
                r==((int)date.DayOfWeek+6)%7 && el.Parent==rows &&
                ((el is Button)==(Count(ago)>0)) &&
                square.BorderThickness.Left==(ago==0?1:0) &&
                note.Contains(Count(ago).ToString("N0")+" 次") &&
                (!(el is Button)||AutomationProperties.GetName(el)==note);
        }
        Check(ok,"365 dates, weekdays, unique slots, today indicator, accessible totals "+today.ToString("yyyy-MM-dd"));
    }
    static void Fixture() {
        File.WriteAllText("窗口设置.ini","theme=light\nmotion=reduced\npage=stats\n",Utf8);
        var previous=new[]{"clip"}.Concat(LegacyPaths).ToArray();
        File.WriteAllLines(AppFile,previous,Utf8);
        string ps=Directory.CreateDirectory(Path.Combine("绘画软件","photoshop")).FullName;
        string clip=Directory.CreateDirectory(Path.Combine("绘画软件","clip")).FullName;
        foreach(var dir in new[]{".",ps,clip})File.WriteAllText(Path.Combine(dir,"快捷键.tsv"),"绘画\tQ\tFixture\tSample\n",Utf8);
        var apps=T("DrawingApps");
        Check(((IList)Field(apps,"All")).Cast<object>().Select(a=>(string)Field(a,"Id"))
            .SequenceEqual(new[]{"sai2","photoshop"}),"only SAI2 and Photoshop are selectable, including with legacy EXE entries");
        Check((string)Field(Call(apps,"get_Current"),"Id")=="sai2" && File.ReadAllLines(AppFile).SequenceEqual(previous),
            "unsupported saved workspace defaults to SAI2 without rewriting preferences on startup");
        string folder=Directory.CreateDirectory("按格式筛选").FullName;
        foreach(string file in new[]{"a.ABR","Brushes.psp","c.BMP","d.png","e.gbr","f.sut","g.kpp","h.brushset"})
            File.WriteAllText(Path.Combine(folder,file),"");
        var listed=(IEnumerable)Call(T("BrushExchange"),"FolderFiles",folder);
        Check(listed.Cast<string>().Select(path=>Path.GetFileName(path)).SequenceEqual(new[]{"a.ABR","Brushes.psp","c.BMP","d.png"}),
            "linked folders include Photoshop and bitmap assets only");
        const string header="# SAITRI usage v1";
        File.WriteAllLines("快捷键统计.tsv",new[]{header, Row(365,10),Row(364,4),Row(8,2),Row(2,3),Row(1,2)},Utf8);
        File.WriteAllLines(Path.Combine(ps,"快捷键统计.tsv"),new[]{header,Row(0,8)},Utf8);
        store=New("ShortcutUsage",Path.GetFullPath("快捷键统计.tsv"),new Func<DateTime>(()=>today));
        // Reproduce the default constructor's workspace registration while keeping the injected calendar.
        ((IList)Field(T("ShortcutUsage"),"live")).Add(new WeakReference(store));
        studio=(Window)New("StudioWindow",store,new Func<bool>(()=>true));
        Refresh();
    }
    static void Test() {
        VerifyGrid();
        var rows=F("annualRows");
        var all=Days.Select(x=>Field(x,"View")).ToArray();
        Check(Total==5&& Count(364)==4 && Count(8)==2 && Count(1)==2 && Count(0)==0, "bounded year independent of first week");
        Check(Cell(0) is Border && Square(0).Background==((Brush[])Field(T("SaitriWindow"),"ActivityShades"))[0],"empty day has no button");
        Period("Month",7);Period("Today",0);Period("All",21);Period("Week",5);
        Check(F("annualRows")==rows && all.SequenceEqual(Days.Select(x=>Field(x,"View"))),"same 365 controls through four period changes");
        Layout(920,660); Layout(1280,800);
        Check(F("annualRows")==rows && ((Grid)rows).ActualWidth>0,"retains grid through resize");
        Click(Cell(364));
        Check((bool)F("usageDetails") && (DateTime)F("detailStart")==today.AddDays(-364) &&
            ((FrameworkElement)F("annualPanel")).Visibility==Visibility.Collapsed,"click date outside active period");
        Check((decimal)Field(((IList)F("detailMetrics"))[0],"Count")==4,"ranking reflects single date");
        Click(F("usageBack"));
        Check(!(bool)F("usageDetails") && F("annualRows")==rows && ((FrameworkElement)F("annualPanel")).Visibility==Visibility.Visible,"return from detail preserves heatmap");
        Record(1);
        Check(Total==6 && Count(0)==1 && Cell(0) is Button && Cell(0)!=all[364] && Hint(0).Contains("1 次"),"first hit promotes today's empty cell");
        Check(all.Take(364).SequenceEqual(Days.Take(364).Select(x=>Field(x,"View"))), "unchanged days retain identities");
        var button=Cell(0);var shade=Square(1).Background;
        Record(64);
        Check(button==Cell(0)&&Count(0)==65&&Total==70&&Hint(0).Contains("65 次")&&AutomationProperties.GetName(button)==Hint(0),"new hits retain today's button and update metadata");
        Check(shade!=Square(1).Background && (decimal)F("annualPeak")==65, "new peak rescales older dates");
        Check(((TextBlock)F("annualInfo")).Text.Contains("3 天"),"streak updates");
        var pale=((SolidColorBrush)Square(1).Background).Color;
        Call(studio,"ChooseTheme","dark"); Layout();
        Check(((SolidColorBrush)Square(1).Background).Color!=pale && F("annualRows")==rows,"live theme recolors retained cells");
        Click(button);Record(1);
        Check((decimal)Field(((IList)F("detailMetrics"))[0],"Count")==66,"refresh single-day ranking without closing it");
        Click(F("usageBack"));
        Check(Cell(0)==button && Count(0)==66 && Total==71 && Hint(0).Contains("66 次"),"detail return reconciles new totals");
        Call(store,"Flush");Refresh();
        Check(Count(0)==66 && Cell(0)==button,"flushing pending counts preserves identity");
        VerifyGrid();
        SelectApp("photoshop");
        Check(File.ReadAllLines(AppFile).SequenceEqual(new[]{"photoshop"}.Concat(LegacyPaths)),
            "selecting Photoshop saves only the new choice and keeps legacy EXE paths");
        Check(Count(0)==8 && Count(1)==0 && Total==8,"Photoshop has separate day totals");
        Record(1);
        Check(Count(0)==9 && Total==9,"active workspace recording");
        SelectApp("sai2");
        Check(File.ReadAllLines(AppFile).SequenceEqual(new[]{"sai2"}.Concat(LegacyPaths)) &&
            File.ReadAllText(Path.Combine("绘画软件","clip","快捷键.tsv"))=="绘画\tQ\tFixture\tSample\n",
            "round trip preserves inactive workspace files and registration lines");
        Check(Count(0)==66 && Total==71 && Count(364)==4,"return to original workspace");
        rows=F("annualRows"); today=today.AddDays(1); Refresh();
        Check(rows!=F("annualRows")&&Count(0)==0&&Count(1)==66&&Count(364)==0,"leap day rolls oldest day out");
        VerifyGrid();Record(2);rows=F("annualRows");today=today.AddDays(1);Refresh();
        Check(rows!=F("annualRows")&&Count(0)==0&&Count(1)==2&&Count(2)==66,"March rollover keeps leap day");
        VerifyGrid();
        today=today.AddYears(2);
        SelectApp("photoshop");
        Check(Total==0 && Days.All(x=>(decimal)Field(x,"Count")==0) && (decimal)F("annualPeak")==0,"empty year clears previous activity");
        Check(new WindowInteropHelper(studio).Handle==IntPtr.Zero,"no native window");
    }
    [STAThread] static int Main() {
        try {
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            Thread.CurrentThread.CurrentCulture=Inv;
            lib=Assembly.LoadFrom("SAITRI.exe");
            new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            Fixture();Test();
            Console.WriteLine("SUMMARY "+passed+" heatmap checks"); return 0;
        } catch(Exception ex) { Console.WriteLine(ex.GetBaseException()); return 1; }
    }
}
