using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using F = BrushFixtures;

// Exercise a copy of the release binary without running Main, opening a
// Photoshop connection, registering input devices or reading user profiles.
internal static class PhotoshopTests
{
    const BindingFlags Shared = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Fixture = Path.Combine(Root, "test.psp");
    static readonly Assembly Product = Assembly.LoadFrom(Path.Combine(Root, "SAITRI.exe"));
    static int assertions;

    static Type App(string name) { return Product.GetType("AtriKeys." + name, true); }
    static T Field<T>(object o, string name) { return (T)o.GetType().GetField(name, Instance).GetValue(o); }
    static object Call(Type type, string name, params object[] args)
    {
        return type.GetMethod(name, Shared).Invoke(null, args);
    }
    static object Create(string type, params object[] args)
    {
        return Activator.CreateInstance(App(type), Instance, null, args, null);
    }
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        assertions++;
    }

    static IList Read(params byte[][] sections)
    {
        var bytes = F.Join(new byte[] {0, 6, 0, 2}, F.Join(sections));
        File.WriteAllBytes(Fixture, bytes);
        return (IList)Call(App("PsCatalog"), "Read", Fixture);
    }
    static void Reject(byte[] section, string description)
    {
        try { Read(section); }
        catch (TargetInvocationException ex)
        {
            if (!(ex.InnerException is InvalidDataException)) throw;
            assertions++;
            return;
        }
        throw new Exception("Expected rejection of " + description);
    }
    static string Key(object pen) { return Field<string>(pen, "Key"); }
    static string Group(object pen) { return Field<string>(pen, "Group"); }

    static void Catalog()
    {
        var a = F.Preset("a", 15.5);
        var b = F.Preset("b", 23);
        var section = F.Catalog(a, b, a);
        var pens = Read(section, F.Folders(true));
        Check(pens.Count == 3 && pens.Cast<object>().All(p => Field<string>(p, "Name") == "墨 ✍"),
            "Duplicate Unicode names were lost.");
        Check(Field<double>(pens[0], "Size") == 15.5 && Field<double>(pens[1], "Size") == 23,
            "An embedded secondary brush replaced the main diameter.");
        Check(Field<double>(pens[0], "Hardness") == 68 && Field<double>(pens[0], "Roundness") == 54 &&
            Field<double>(pens[0], "Angle") == -35, "Computed shape settings changed.");
        Check(Group(pens[0]) == "外层" && Group(pens[1]) == "外层 / 内层" && Group(pens[2]) == "",
            "Nested folder boundaries shifted.");
        Check(pens.Cast<object>().Select(Key).Distinct().Count() == 3, "Duplicate presets share a cache key.");
        Check(Key(Read(F.Catalog(b, a))[1]) == Key(pens[0]), "Reordering invalidated a stable key.");
        Check(Key(Read(F.Catalog(F.Preset("a", 16)))[0]) != Key(pens[0]), "A changed brush reused an old key.");
        Check(Read(section, F.Folders(false)).Cast<object>().All(p => Group(p) == ""),
            "Mismatched folders were applied to unrelated presets.");
        var tools = Read(F.Catalog(a, F.Preset("b", 10, "ErTl"), F.Preset("c", 20, "SmTl"), F.Preset("d", 40, "MixB")));
        Check(tools.Cast<object>().Select(p => Field<string>(p, "Tool")).SequenceEqual(
            new[] {"paintbrushTool", "eraserTool", "smudgeTool", "wetBrushTool"}), "Tool bindings changed.");
        var sampled = Read(F.Sampled());
        var tips = (IDictionary)Call(App("PsCatalog"), "LoadTips", Fixture);
        Check(sampled.Count == 2 && tips.Count == 1, "Masks must not be counted as presets.");
        Check(sampled.Cast<object>().All(p => tips.Contains(Field<string>(p, "SampleId"))), "Broken shared mask link.");
        Check(Field<double>(sampled[0], "Hardness") == -1, "Sampled tip treated as a computed brush.");
        Reject(section.Take(section.Length - 1).ToArray(), "truncated section");
        Reject(F.Join(F.Raw("8BIMdesc"), F.Number(Int32.MaxValue)), "oversized section");
        Reject(F.BadString(-1), "negative string length");
        Reject(F.BadString(Int32.MaxValue), "oversized string length");
        Reject(F.Join(section, section), "duplicate descriptor sections");
    }

    static void Merge()
    {
        // This is a synthetic reply from the Photoshop bridge. No COM calls.
        var bridge = App("PsBridge");
        var library = Create("PsLibrary");
        var items = library.GetType().GetField("Items", Instance);
        var offline = Read(F.Catalog(F.Preset("x", 7, "PbTl", "Ink | 01"), F.Preset("y", 8, "ErTl", "Old")));
        string expectedKey = Key(offline[0]);
        items.SetValue(library, offline);
        string reply = "OK|fixture\nNew|Ink%20%7C%2001|New\n" +
            "{\"brushes\":[{\"name\":\"Dry\",\"children\":[{\"name\":\"New\"}," +
            "{\"name\":\"Ink | 01\"}]},{\"name\":\"New\"}]}";
        Call(bridge, "Merge", library, reply, 12345);
        var live = (IList)items.GetValue(library);
        Check(live.Count == 3 && Field<bool>(library, "Online"), "Live catalog merge failed.");
        Check(Group(live[0]) == "Dry" && Group(live[2]) == "", "Live group boundaries lost.");
        Check(Field<string>(live[1], "Name") == "Ink | 01" && Key(live[1]) == expectedKey,
            "Escaped name no longer resolves to its offline preset.");
        Check(live.Cast<object>().Select(p => Field<int>(p, "Index")).SequenceEqual(new[] {1, 2, 3}),
            "Live preset numbers include folder headings.");
        Check(!live.Cast<object>().Any(p => Field<string>(p, "Name") == "Old"), "Removed brush still present.");
        Check((string)Call(bridge, "PreviewPath", live[0]) != (string)Call(bridge, "PreviewPath", live[2]),
            "Two new brushes with identical names share a preview.");
        Check(Product.GetManifestResourceNames().Contains("AtriKeys.Photoshop.jsx"), "Embedded bridge script is absent.");
    }

    static int Panel(object brush)
    {
        // Inspect the slot that would be sent to Photoshop without invoking COM.
        var bindings = App("PsBridge").GetField("Bound", Shared).GetValue(null);
        var args = new object[] { brush, null };
        if (!(bool)bindings.GetType().GetMethod("TryGetValue").Invoke(bindings, args))
            throw new Exception("Live brush has no panel binding.");
        return Field<int>(args[1], "Panel");
    }

    static void Regroup()
    {
        var library = Create("PsLibrary");
        var items = library.GetType().GetField("Items", Instance);
        var catalog = F.Catalog(F.Preset("a", 7), F.Preset("b", 12, "ErTl"), F.Preset("c", 18, "SmTl"));
        var offline = Read(catalog, F.Folders(true));
        var keys = offline.Cast<object>().Select(Key).ToArray();
        items.SetValue(library, offline);
        string name = Uri.EscapeDataString("墨 ✍");
        const string leaf = "{\"name\":\"墨 ✍\"}";
        const string inner = "{\"name\":\"内层\",\"children\":[" + leaf + "]}";
        // The ungrouped preset moved first, the nested preset moved before its
        // sibling and a new preset was inserted. All three old names coincide.
        string reply = "OK|reorder\n" + name + "|New|" + name + "|" + name + "\n" +
            "{\"brushes\":[" + leaf + ",{\"name\":\"New\"},{\"name\":\"外层\",\"children\":[" +
            inner + "," + leaf + "]}]}";
        Call(App("PsBridge"), "Merge", library, reply, 12345);
        var live = (IList)items.GetValue(library);
        Check(Key(live[0]) == keys[2] && Key(live[2]) == keys[1] && Key(live[3]) == keys[0],
            "Moving same-name presets across panel positions lost their individual previews.");
        Check(Group(live[2]) == "外层 / 内层" && Field<string>(live[2], "Tool") == "eraserTool" &&
            Field<double>(live[2], "Size") == 12 && Field<int>(live[2], "Index") == 3,
            "Nested preset lost its tool settings or live index after reordering.");
        Check(Panel(live[0]) == 1 && Panel(live[2]) == 5 && Panel(live[3]) == 6,
            "Duplicate selection must count both group headings in the current panel order.");

        // Both live leaves now have exactly the same path. Neither may adopt
        // the one saved preset's settings, even though their names match.
        items.SetValue(library, Read(catalog, F.Folders(true)));
        reply = "OK|ambiguous\n" + name + "|" + name + "\n" +
            "{\"brushes\":[{\"name\":\"外层\",\"children\":[" + leaf + "," + leaf + "]}]}";
        Call(App("PsBridge"), "Merge", library, reply, 12345);
        var ambiguous = ((IList)items.GetValue(library)).Cast<object>().Select(Key).ToArray();
        Check(ambiguous.Distinct().Count() == 2 && !ambiguous.Intersect(keys).Any(),
            "Ambiguous same-folder presets were incorrectly mapped to a saved preview.");

        items.SetValue(library, Read(catalog, F.Folders(true)));
        Call(App("PsBridge"), "Merge", library, "OK|no-tree\n" + name + "|" + name + "|" + name + "\n", 12345);
        var unknown = ((IList)items.GetValue(library)).Cast<object>();
        Check(unknown.All(p => Panel(p) == -1 && !keys.Contains(Key(p))),
            "Missing live groups must not select or reuse an arbitrary duplicate.");
    }

    static void Switch(string id)
    {
        var type = App("DrawingApps");
        var all = (IEnumerable)type.GetField("All", Shared).GetValue(null);
        var target = all.Cast<object>().Single(p => Field<string>(p, "Id") == id);
        var args = new object[] {target, null};
        if (!(bool)Call(type, "Select", args)) throw new Exception("Switch failed: " + args[1]);
    }

    static void Statistics()
    {
        var usage = Create("ShortcutUsage");
        var type = usage.GetType();
        var match = type.GetMethod("MatchChord", Instance);
        var record = type.GetMethod("Record", Instance);
        var rows = type.GetMethod("GetRows", Instance);
        Func<long> total = () => ((IEnumerable)rows.Invoke(usage, new object[] {false})).Cast<object>()
            .Sum(row => Field<long>(row, "Count"));
        Switch("photoshop");
        string brush = (string)match.Invoke(usage, new object[] {(int)'B'});
        Check(brush == "B", "Built-in Photoshop brush shortcut unavailable.");

        bool focused = true;
        int requests = 0;
        Task<bool> result = Task.FromResult(true);
        var commands = Create("PhotoshopCommands", (Func<bool>)(() => focused),
            (Func<int, Task<bool>>)(pid => { requests++; return result; }),
            (Action<string>)(key => record.Invoke(usage, new object[] {key})));
        var methods = commands.GetType();
        Action<string> add = key => methods.GetMethod("Add", Instance).Invoke(commands, new object[] {12345, key});
        // Drive the timer callback synchronously so CI does not depend on a
        // foreground app, a keyboard or wall-clock sleeps.
        Action verify = () => methods.GetMethod("Check", Instance).Invoke(commands, new object[] {null, EventArgs.Empty});
        add(null); verify();
        Check(requests == 0 && total() == 0, "An unmatched command triggered a query.");
        add(brush); add(brush); verify();
        Check(requests == 1 && total() == 2, "Command burst did not share one verification.");
        focused = false; add(brush); verify();
        Check(requests == 1 && total() == 2, "Unfocused candidate was recorded.");
        focused = true; result = Task.FromResult(false); add(brush); verify();
        Check(requests == 2 && total() == 2, "Unconfirmed tool was recorded.");
        var pending = new TaskCompletionSource<bool>();
        result = pending.Task; add(brush); verify();
        Check(requests == 3 && total() == 2, "Pending request committed before verification.");
        methods.GetMethod("Cancel", Instance).Invoke(commands, null);
        pending.SetResult(true);
        Check(total() == 2, "Late reply committed after cancellation.");
        result = Task.FromResult(true); add(brush); verify();
        Check(total() == 3, "Tracking failed to recover after cancellation.");
        Switch("sai2");
        Check(total() == 0, "Photoshop counts leaked into SAI2.");
        string file = Path.Combine(Root, "绘画软件", "photoshop", "快捷键统计.tsv");
        var saved = File.ReadAllLines(file);
        Check(saved.Length == 2 && saved[1].Split('\t').Length == 4 && saved[1].Contains("\tB\t3\t"),
            "Usage file must contain only per-day aggregates.");
        Switch("photoshop");
        Check(total() == 3, "Photoshop counters were lost on return.");
    }

    [STAThread]
    static int Main()
    {
        try
        {
            Catalog();
            Merge();
            Regroup();
            Statistics();
            Console.WriteLine("PASS Photoshop: {0} offline assertions", assertions);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("FAIL Photoshop: " + e);
            return 1;
        }
    }
}
