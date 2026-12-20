using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

// The runner gives this test its own portable directory. No UI or real input is required.
static class ShortcutCatalog
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string Catalog = "快捷键.tsv", Stats = "快捷键统计.tsv";
    const string Header = "# SAITRI usage v1\r\n";
    static readonly Func<DateTime> Today = () => new DateTime(2024, 3, 1);
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static Assembly lib;
    static object usage;
    static int checks, failures;
    static Type T(string name) { return lib.GetType("AtriKeys." + name, true); }
    static object Call(object target, string method, params object[] args)
    {
        var type = target as Type;
        return (type ?? target.GetType()).GetMethod(method, type == null ? Instance : Static)
            .Invoke(type == null ? target : null, args);
    }
    static object Store(string file)
    {
        return Activator.CreateInstance(T("ShortcutUsage"), Instance, null,
            new object[] { Path.GetFullPath(file), Today }, CultureInfo.InvariantCulture);
    }
    static object Snapshot(object store)
    {
        return Call(store, "GetSnapshot", Enum.Parse(T("UsagePeriod"), "All"));
    }
    static decimal Total(object store)
    {
        var snapshot = Snapshot(store);
        return (decimal)snapshot.GetType().GetField("Total", Instance).GetValue(snapshot);
    }
    static IList Search(string term) { return (IList)Call(T("GuideData"), "Search", term); }
    static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
    }
    static void Test()
    {
        const string tail = "\t短句\t自定义列";
        File.WriteAllText("绘画软件.ini", "sai2\n", Utf8);
        File.WriteAllLines(Catalog, new[] { "# fixture", "绘制\tD\t原工具\t说明\t旧别名" + tail,
            "视图\tCtrl + Shift + =\t放大\t增加倍率", "绘制\tCtrl + X\t剪切\t剪切内容",
            "绘制\tShift + =\t加号\t增加数值" }, Utf8);
        File.WriteAllText(Stats, Header + "2024-02-29\tCtrl + Shift + D\t2\t历史\r\n", new UTF8Encoding(true));
        usage = Store(Stats);
        // Register the clock-injected instance exactly as a workspace store.
        ((IList)T("ShortcutUsage").GetField("live", Static).GetValue(null)).Add(new WeakReference(usage));
        Check(Total(usage) == 2, "UTF-8 signature does not hide existing totals");
        var zoom = Search("Ctrl + +");
        Check(zoom.Count == 1 && zoom[0] == Search("放大")[0], "plus key does not match unrelated Ctrl chords");
        Check(Search("+").Count == 1, "literal plus is a searchable key");

        var guide = T("GuideData");
        var item = Call(guide, "SaveEntry", Search("原工具")[0], "绘制", "Control Shift D", "描线", "说明", "新别名");
        Check(File.ReadAllLines(Catalog)[1].EndsWith(tail, StringComparison.Ordinal), "editing preserves extra columns");
        Check(Search("新别名").Contains(item) && Search("Shift + Ctrl + D").Contains(item),
            "aliases and reordered modifiers find the saved entry");
        const int chord = (1 << 16) | (1 << 18) | 'D';
        var matched = (string)Call(usage, "MatchChord", chord);
        Check(matched == "Ctrl + Shift + D" && Call(usage, "MatchChord", (int)'D') == null,
            "space-separated modifiers update the live keyboard map");
        if (matched != null) Call(usage, "Record", matched);
        Call(usage, "Flush");
        Check(Total(Store(Stats)) == 3, "historical and new hits survive a flush and reload");
        Call(guide, "DeleteEntry", item);
        Check(Search("描线").Count == 0 && File.ReadAllLines(Catalog)[0] == "# fixture",
            "deleting an edited row respects other lines");
        Check(Total(usage) == 3 && Call(usage, "MatchChord", chord) == null,
            "deleting a shortcut stops counting without erasing history");
        Call(guide, "DeleteEntry", Search("放大")[0]);
        Check(Search("Ctrl + +").Count == 0, "missing plus binding does not match unrelated Ctrl chords");
        var snapshot = Snapshot(usage);
        var ranking = snapshot.GetType().GetField("Ranking", Instance).GetValue(snapshot);
        Check(((IList)Call(T("StudioWindow"), "FilterRanking", ranking, "Shift + Ctrl + D")).Count == 1 &&
            ((IList)Call(T("StudioWindow"), "FilterRanking", ranking, "+")).Count == 0,
            "historical ranking accepts reordered modifiers and distinguishes literal plus");
    }
    [STAThread] static int Main()
    {
        try
        {
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            lib = Assembly.LoadFrom("SAITRI.exe");
            Test();
            Console.WriteLine("SUMMARY {0}/{1} shortcut catalog checks", checks - failures, checks);
            return failures == 0 ? 0 : 1;
        }
        catch (Exception ex) { Console.WriteLine(ex.GetBaseException()); return 1; }
    }
}
