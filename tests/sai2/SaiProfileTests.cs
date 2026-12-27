using System;
using System.Collections;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

// Exercise the built application without running its entry point, starting SAI2
// or discovering any real profile. All paths belong to the test AppDomain.
internal static class SaiProfileTests
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Vendor = "SYSTEMAX Software Development";
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static Type profile, guide;
    static int checks;

    // Product types are internal. Resolve members on the actual release candidate
    // so the tests cannot pass against a different copy of the parser source.
    static object Call(object target, string method, params object[] args)
    {
        var type = target as Type;
        return type == null
            ? target.GetType().GetMethod(method, Instance).Invoke(target, args)
            : type.GetMethod(method, Static).Invoke(null, args);
    }

    static T Get<T>(object target, string name)
    {
        var type = target.GetType();
        var property = type.GetProperty(name, Instance);
        return (T)(property != null ? property.GetValue(target, null) : type.GetField(name, Instance).GetValue(target));
    }

    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        checks++;
    }

    static void Reject<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (TargetInvocationException ex)
        {
            if (!(ex.InnerException is T)) throw;
            checks++;
            return;
        }
        throw new InvalidOperationException("Unexpected success: " + description);
    }

    static object Load(string path) { return Call(profile, "Load", path); }
    static bool Changed(object snapshot) { return (bool)Call(snapshot, "HasChanged"); }
    static IList Detect(params string[] roots) { return (IList)Call(profile, "DetectIn", (object)roots); }
    static string Tools(string settings) { return Path.Combine(settings, "custool", "nrm"); }

    static void Write(string path, string contents)
    {
        File.WriteAllText(path, contents + "\n.\n--EOF--\n", Utf8);
    }

    static string Fixture(string documents)
    {
        string settings = Path.Combine(documents, Vendor, "SAIv2", "settings");
        string dir = Tools(settings);
        Directory.CreateDirectory(dir);
        // Mixed line endings, sparse slots and out-of-order records are intentional.
        File.WriteAllText(Path.Combine(dir, "_0.saitset"),
            "curgid=I:6\r\n.\r\n9=2\r\n0=6\r\n.\r\n--EOF--\r\n", new UTF8Encoding(true));
        Write(Path.Combine(dir, "_6.saitgrp"), "name=U:笔刷组\nvkc=I:77\n.\n6=4\n0=2\n3=9");
        Write(Path.Combine(dir, "_2.saitgrp"), "name=U:第二组\nvkc=I:0\n.\n2=8\n0=1\n1=5\n4=7");
        Write(Path.Combine(dir, "_3.saitgrp"), "name=U:未启用\n.\n0=99");
        Write(Path.Combine(dir, "2.saitdat"), "tidstr=S:pencil\nname=U:画笔＝甲=A\nvkc=I:81\n.\n" +
            "cursize=I:185\ncurdens=I:94\nminsize=I:3\nszprsf=I:1\nfomcat=I:2\nfomnam=U:发丝\ntexnam=U:麻纸");
        Write(Path.Combine(dir, "4.saitdat"), "tidstr=S:bucket\nname=U:桶\nvkc=I:0");
        Write(Path.Combine(dir, "9.saitlnk"), "tarcat=I:1\ntarid=I:8");
        Write(Path.Combine(dir, "8.saitlnk"), "tarcat=I:1\ntarid=I:1");
        Write(Path.Combine(dir, "1.saitdat"), "tidstr=S:selpen\nname=U:选区笔\nvkc=I:65");
        Write(Path.Combine(dir, "5.saitdat"), "tidstr=S:dotpen\nname=U:点\nvkc=I:99999\nopacity=I:128");
        Write(Path.Combine(dir, "7.saitdat"), "tidstr=S:scatter\nname=U:星\nvkc=I:112\nfomcat=I:4\nfomnam=U:星\ntexnam=U:..\\外部");
        Write(Path.Combine(dir, "99.saitdat"), "tidstr=S:airbrush\nname=U:不显示");
        Directory.CreateDirectory(Path.Combine(dir, "bak"));
        File.WriteAllText(Path.Combine(dir, "bak", "1.saitdat"), "old");
        File.WriteAllText(Path.Combine(dir, "2.saitdat.tmp"), "partial");
        // Only metadata is used by the profile reader. No real artwork is needed.
        foreach (var asset in new[] { @"brushfom\bristle\发丝.bmp", @"brushtex\麻纸.bmp", @"scatter\星.bmp", "外部.bmp" })
        {
            string file = Path.Combine(settings, asset);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, new byte[64]);
        }
        return settings;
    }

    static void GridGeometry(Assembly product, string settings)
    {
        var type = product.GetType("AtriKeys.SaiGrid", true);
        var snapshot = Load(settings);
        // Ordinary, 150% and higher-density panels. The last divider may
        // include the integer remainder from dividing the client width.
        foreach (int edge in new[] { 1, 2, 3 })
        {
            int dx = edge == 1 ? 43 : edge == 2 ? 65 : 86;
            int dy = edge == 1 ? 34 : edge == 2 ? 51 : 68;
            int width = 4*dx+edge+(edge == 1 ? 0 : 3);
            int height = 3*dy+edge+6;
            using (var map = new Bitmap(width,height))
            using (var g = Graphics.FromImage(map))
            using (var ruler = new SolidBrush(Color.FromArgb(224,224,224)))
            using (var outline = new SolidBrush(Color.FromArgb(142,142,255)))
            using (var reader = (IDisposable)Activator.CreateInstance(type,Instance,null,new[]{snapshot},null))
            {
                g.Clear(Color.White);
                for (int i=0;i<=4;i++) g.FillRectangle(ruler,i*dx,0,i==4 ? width-4*dx : edge,height);
                for (int i=0;i<=3;i++) g.FillRectangle(ruler,0,i*dy,width,edge);
                foreach (int slot in new[]{0,3,6})
                    g.FillRectangle(Brushes.Black,slot%4*dx+8,slot/4*dy+7,9,4);
                g.FillRectangle(outline,2*dx+edge,dy+edge,1,dy-edge);
                type.GetField("groupIndex",Instance).SetValue(reader,0);
                Check((bool)Call(reader,"ReadLines",map),"locate grid divider bands at width "+edge);
                Check(Get<int>(reader,"cellWidth")==dx&&Get<int>(reader,"cellHeight")==dy&&
                    Get<int>(reader,"columnCount")==4,"four columns independent of divider width");
                Check((bool)Call(reader,"IdentifyScroll",map),"unique pattern with sparse tools");
                Check((int)Call(reader,"SelectedSlot",map)==6,"selection follows inner left edge");
                g.FillRectangle(outline,edge,edge,1,dy-edge);
                Check((int)Call(reader,"SelectedSlot",map)==-1,"ambiguous selection rejected");
                g.FillRectangle(Brushes.Black,dx+9,9,9,3);
                Check(!(bool)Call(reader,"VerifyRows",map),"different panel content rejected");
                g.FillRectangle(ruler,dx+14,0,edge,height);
                Check(!(bool)Call(reader,"ReadLines",map),"reject inconsistent divider spacing");
            }
        }
    }

    static void ReadProfile(string docs, string settings)
    {
        var cache = Path.Combine(Root, "Cache");
        Directory.CreateDirectory(Path.Combine(cache, Vendor, "SAIv2"));
        var dir = Tools(settings);
        var profiles = Detect(null, "", cache, docs, docs + "\\", docs);
        Check(profiles.Count == 1, "ignore duplicate roots and empty caches");
        var p = profiles[0];
        Check(Get<string>(p, "ToolsPath") == dir && Get<string>(p, "SettingsPath") == settings, "locate settings");
        Check(!Changed(p), "initial snapshot");
        var groups = Get<IList>(p, "Groups");
        var tools = Get<IList>(p, "Tools");
        Check(groups.Count == 2 && Get<int>(p, "CurrentGroupId") == 6, "only active groups");
        Check(Get<int>(groups[0], "Id") == 6 && Get<int>(groups[1], "Id") == 2, "sparse group order");
        Check(Get<string>(groups[0], "Keys") == "M" && Get<string>(groups[1], "Keys") == "", "group bindings");
        Check(tools.Count == 7 && Get<int>(p, "ToolCount") == 5 && Get<IList>(p, "Brushes").Count == 3, "unique targets");
        Check(tools.Cast<object>().Select(t => Get<int>(t, "Id")).SequenceEqual(new[] { 2, 9, 4, 1, 5, 8, 7 }), "slot order");
        Check(Get<int>(tools[1], "GridIndex") == 3 && Get<int>(tools[2], "GridIndex") == 6, "grid keeps empty slots");
        var b = tools[0];
        Check(Get<string>(b, "Name") == "画笔＝甲=A" && Get<string>(b, "Group") == "笔刷组", "Unicode names");
        Check(Get<double>(b, "Size") == 18.5 && Get<int>(b, "Density") == 94 && Get<int>(b, "MinSize") == 3, "brush units");
        Check(Get<IDictionary>(b, "Parameters")["szprsf"].Equals("1"), "preserve pressure flag");
        Check((string)Call(p, "ResolveTip", b) == Path.Combine(settings, @"brushfom\bristle\发丝.bmp"), "bristle tip");
        Check((string)Call(p, "ResolveTexture", b) == Path.Combine(settings, @"brushtex\麻纸.bmp"), "texture");
        Check(Get<bool>(tools[1], "IsLink") && Get<int>(tools[1], "TargetId") == 1 && Get<string>(tools[1], "Keys") == "A", "nested link");
        Check(!Get<bool>(tools[2], "IsBrush") && !Get<bool>(tools[3], "IsBrush"), "bucket and selection");
        Check(Get<string>(tools[4], "Keys") == "" && Get<int>(tools[4], "Density") == 50, "unknown key and opacity conversion");
        Check(Get<string>(tools[6], "Keys") == "F1" && (string)Call(p, "ResolveTip", tools[6]) == Path.Combine(settings, @"scatter\星.bmp"), "scatter tip");
        Check(Call(p, "ResolveTexture", tools[6]) == null, "ignore texture paths outside their folder");
        foreach (var choice in new[] { docs, Path.Combine(docs, Vendor), Path.GetDirectoryName(settings),
            settings, Path.Combine(settings, "custool"), dir + "\\" })
            Check(Get<string>(Load(choice), "ToolsPath") == dir, "manual folder " + Path.GetFileName(choice));
        Check(!Changed(p), "reading multiple folders leaves the active profile unchanged");
        Reject<DirectoryNotFoundException>(() => Load(""), "empty folder");
        Reject<InvalidDataException>(() => Load(cache), "cache only");

        File.WriteAllText(Path.Combine(dir, "bak", "2.saitdat"), "backup");
        File.WriteAllBytes(Path.Combine(settings, @"brushtex\其他.bmp"), new byte[72]);
        Check(!Changed(p), "ignore backups and unused materials");
        File.WriteAllBytes(Path.Combine(settings, @"brushtex\麻纸.bmp"), new byte[72]);
        var withTexture = Load(settings);
        Check(Changed(p) && !Changed(withTexture), "texture replacement");
        File.WriteAllBytes(Path.Combine(settings, @"brushfom\bristle\发丝.bmp"), new byte[72]);
        Check(Changed(withTexture), "tip replacement");
        var path = Path.Combine(dir, "2.saitdat");
        var clean = Load(settings);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        var resaved = Load(settings);
        Check(Changed(clean) && !Changed(resaved), "timestamp triggers refresh");
        Check((bool)Call(clean, "RefreshStamp", resaved) && !Changed(clean),
            "resaving unchanged settings keeps the gallery snapshot usable for switching and sampling");
        Write(path, "tidstr=S:brush\nname=U:已改\nvkc=I:68\ncursize=I:272\ncurdens=I:27");
        var fresh = Load(settings);
        Check(!(bool)Call(clean, "RefreshStamp", fresh) && Changed(clean),
            "file metadata from a different tool configuration must not make the old snapshot valid");
        Check(Changed(clean) && Get<string>(Get<IList>(fresh, "Tools")[0], "Name") == "已改", "detect profile edits");
        Check(Get<string>(Get<IList>(fresh, "Tools")[0], "Keys") == "D" && Get<string>(b, "Keys") == "Q", "independent snapshots");
    }

    static void MeasuredInkingTools(Assembly product)
    {
        var measured = product.GetType("AtriKeys.MeasuredBrush", true);
        var settings = Path.Combine(Root, "Inking", Vendor, "SAIv2", "settings");
        var dir = Tools(settings);
        Directory.CreateDirectory(dir);
        Write(Path.Combine(dir, "_0.saitset"), "curgid=I:1\n.\n0=1");
        Write(Path.Combine(dir, "_1.saitgrp"), "name=U:测试\n.\n0=1\n1=2");
        // Two round 9 px tools, defined independently of the built-in recipe table.
        const string common = "xidstr=S:\ntfmode=I:0\nbzintf=I:1\nmodstr=I:1836216174\n" +
            "cursize=I:90\nminsize=I:5\ncurdens=I:100\nfomgid=I:0\nfomcat=I:0\nfomnam=U:\n" +
            "blotval=I:50\nblotscl=I:100\nblotinvf=I:0\nblotivtf=I:1\nblotsharpf=I:0\n" +
            "brslmin=I:0\nbrslsiz=I:50\nbrslrnd=I:0\nbrsldir=I:1\nbrslturnf=I:1\n" +
            "scatden=I:100\nscatanc=I:1\nscatang=I:0\nscatanj=I:0\nscatscl=I:100\n" +
            "scatszj=I:0\nscatspc=I:25\nscatsct=I:0\nscathqsf=I:0\ntexgid=I:0\ntexcat=I:0\n" +
            "texnam=U:\ntexval=I:95\ntexscl=I:100\ntexscr=I:0\ntexinvf=I:0\ntexivtf=I:1\n" +
            "densamp=I:0\nv1dnprsf=I:0\nflattenf=I:1\nszprsf=I:1\n";
        const string arc = "tidstr=S:pencil\nname=U:长弧勾线\n" + common +
            "wavno=I:4\nmindens=I:0\nhardness=I:67\ndnprsf=I:0\nszsens=I:104\ndnsens=I:100";
        const string soft = "tidstr=S:brush\nname=U:柔锋主线\n" + common +
            "wavno=I:3\nmindens=I:62\nhardness=I:54\ndnprsf=I:1\nszsens=I:100\ndnsens=I:120\n" +
            "blend=I:0\ndilution=I:0\npersist=I:0\nkeepaf=I:0\nblurthres=I:50\nblprsf=I:0\ndlprsf=I:0\nblsens=I:100";
        var pencil = Path.Combine(dir, "1.saitdat");
        var brush = Path.Combine(dir, "2.saitdat");
        Write(pencil, arc);
        Write(brush, soft);
        Func<object, int, int> match = (p, index) => (int)Call(measured, "Match", p, Get<IList>(p, "Tools")[index]);
        var original = Load(settings);
        Check(match(original, 0) == 9 && match(original, 1) == 1, "distinguish the two 9 px inking recipes");
        Write(pencil, arc.Replace("\ndnprsf=I:0", "\ndnprsf=I:1"));
        Write(brush, soft.Replace("柔锋主线", "另一支笔"));
        var changed = Load(settings);
        Check(match(changed, 0) == -1, "a changed pressure flag invalidates the same-named trial");
        Check(match(changed, 1) == 1, "renaming preserves the measured trial");
    }

    static void ImportChengmo(Assembly product)
    {
        var importer = product.GetType("AtriKeys.ChengmoImport", true);
        var measured = product.GetType("AtriKeys.MeasuredBrush", true);
        var settings = Fixture(Path.Combine(Root, "导入测试"));
        var dir = Tools(settings);
        var backups = Path.Combine(Root, "导入备份");
        var set = Path.Combine(dir, "_0.saitset");
        var legacyPack = product.GetType("AtriKeys.BrushPack", true).GetField("Legacy", Static).GetValue(null);
        Func<object> prepare = () => Call(importer, "PreparePack", Load(settings), legacyPack);
        // Exercise only the file transaction. Apply also checks the user's running processes.
        var stale = prepare();
        var original = Path.Combine(dir, "2.saitdat");
        File.WriteAllText(original, File.ReadAllText(original).Replace("画笔＝甲=A", "素描铅笔"), Utf8);
        Reject<IOException>(() => Call(stale, "Install", backups), "profile changed after import preview");
        Check(Get<IList>(Load(settings), "Groups").Count == 2, "stale preview leaves group list alone");

        var texture = Path.Combine(settings, @"brushtex\基础练习-素描纸.bmp");
        File.WriteAllBytes(texture, new byte[64]);
        var before = Directory.GetFiles(settings, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, path => File.ReadAllBytes(path));
        var snapshot = Load(settings);
        var plan = Call(importer, "PreparePack", snapshot, legacyPack);
        Check(Get<int>(plan, "Total") == 13 && Get<int>(plan, "Present") == 0 && Get<int>(plan, "Missing") == 13
            && Get<int>(plan, "Conflicts") == 1 && Get<string[]>(plan, "AddNames").Contains("素描铅笔"),
            "preview counts the same-named personal tool separately");
        Check(!Changed(snapshot) && Directory.GetFiles(settings, "*", SearchOption.AllDirectories).Length == before.Count,
            "preview does not install tools or materials");
        Call(plan, "Install", backups);
        Check(File.ReadAllBytes(Path.Combine(Get<string>(plan, "BackupPath"), "_0.saitset")).SequenceEqual(before[set]),
            "backup preserves the original set including BOM and sparse slots");
        Check(before.All(pair => pair.Key == set || File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),
            "preserve user tools, links, inactive IDs and colliding texture");
        var loaded = Load(settings);
        var groups = Get<IList>(loaded, "Groups").Cast<object>().ToArray();
        Check(Get<int>(loaded, "CurrentGroupId") == 6 && groups.Select(g => Get<string>(g, "Name"))
            .SequenceEqual(new[] { "笔刷组", "第二组", "基础练习·常用", "基础练习·特殊" }), "append groups without switching tabs");
        Check(Get<IList>(groups[2], "Tools").Count == 9 && Get<IList>(groups[3], "Tools").Count == 4, "9 + 4 tool layout");
        var added = groups.Skip(2).SelectMany(g => Get<IList>(g, "Tools").Cast<object>()).ToArray();
        Check(added.All(t => Get<IDictionary>(t, "Parameters")["vkc"].Equals("0") && Get<string>(t, "Name") != "素描铅笔"),
            "new tools do not take over existing names or shortcuts");
        Check(added.Select(t => (int)Call(measured, "Match", loaded, t)).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 13)),
            "all native recipes and material references match the measured studies");
        var materials = added.SelectMany(t => new[] { Get<string>(t, "Texture"), Get<string>(t, "Tip") })
            .Where(s => !String.IsNullOrEmpty(s)).ToArray();
        Check(materials.Length == 7 && materials.All(s => s.StartsWith("基础练习-")) && materials.Contains("基础练习-素描纸-2"),
            "new classic materials use the pack label and leave the colliding texture intact");
        var repeat = prepare();
        Check((string)Call(repeat,"Shortcut",0)=="","an unbound import must not display the default pencil shortcut");
        Check(Get<int>(repeat, "Present") == 13 && Get<int>(repeat, "Missing") == 0
            && Get<string[]>(repeat, "AddNames").Length == 0 && !Changed(loaded), "second preview adds nothing");

        Func<string, string> toolPath = name => Path.Combine(dir,
            Get<int>(added.Single(t => Get<string>(t, "Name") == name), "Id") + ".saitdat");
        var arc = toolPath("长弧勾线");
        var glint = toolPath("碎光扁笔");
        var glintTip = Path.Combine(settings, @"brushfom\bristle\基础练习-碎光扁锋.bmp");
        File.Move(glintTip, Path.Combine(settings, @"brushfom\bristle\澄墨-碎光扁锋.bmp"));
        var resized = File.ReadAllText(arc).Replace("cursize=I:90", "cursize=I:157").Replace("vkc=I:0","vkc=I:87");
        var edited = File.ReadAllText(glint).Replace("curdens=I:96", "curdens=I:42").Replace("基础练习-碎光扁锋", "澄墨-碎光扁锋");
        File.WriteAllText(arc, resized, Utf8);
        File.WriteAllText(glint, edited, Utf8);
        var patch = prepare();
        Check((string)Call(patch,"Shortcut",9)=="W","use the resized tool's real shortcut");
        Check(Get<int>(patch, "Present") == 12 && Get<int>(patch, "Resized") == 1 && Get<int>(patch, "Conflicts") == 1
            && Get<string[]>(patch, "AddNames").SequenceEqual(new[] { "碎光扁笔" }), "keep diameter edits, offer missing recipe only");
        Call(patch, "Install", backups);
        var final = Get<IList>(Load(settings), "Groups");
        Check(final.Count == 4 && Get<IList>(final[3], "Tools").Count == 5 && Get<int>(prepare(), "Missing") == 0,
            "append to existing special group without a second copy of either group");
        Check(File.ReadAllText(arc) == resized && File.ReadAllText(glint) == edited && !File.Exists(glintTip),
            "repair preserves both personal edits and reuses the older classic tip");

        // Older classic installs kept the same brush names, but a different conflict suffix.
        var pencil = toolPath("素描铅笔（基础练习）");
        var legacy = File.ReadAllText(pencil).Replace("（基础练习）", "（澄墨）").Replace("cursize=I:160", "cursize=I:200");
        File.WriteAllText(pencil, legacy, Utf8);
        var previous = prepare();
        Check(Get<int>(previous, "Missing") == 0 && Get<int>(previous, "Resized") == 2,
            "recognise the classic pack's old conflict suffix after resizing");

        // The revised practice set gets fresh IDs. It can coexist with every
        // old tool and must not silently reuse the old SAI2 samples.
        var captures = product.GetType("AtriKeys.SaiPathTrial", true);
        var batch = product.GetType("AtriKeys.BrushBatch", true);
        var practice = Call(importer, "Prepare", Load(settings));
        Check(Get<int>(practice, "Total") == 7 && Get<int>(practice, "Missing") == 7
            && Get<string[]>(practice, "AddNames").SequenceEqual(new[] {
                "排线起形","提锋描线","剪影铺色","暗面罩染","柔化接色","布纹干刷","折光描边" }),
            "only the seven practice recipes appear in the current import checklist");
        var saved = Directory.GetFiles(settings, "*", SearchOption.AllDirectories)
            .Where(path=>path.EndsWith(".saitdat")||path.EndsWith(".bmp"))
            .ToDictionary(path=>path,path=>File.ReadAllBytes(path));
        Call(practice, "Install", backups);
        var mixed = Load(settings);
        Check(saved.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value))
            && Directory.GetFiles(settings, "*.bmp", SearchOption.AllDirectories).Length==saved.Keys.Count(p=>p.EndsWith(".bmp")),
            "practice preserves every legacy tool and reuses compatible materials");
        var both = Get<IList>(mixed, "Groups");
        var common = Get<IList>(both[2], "Tools").Cast<object>().Skip(9);
        var extra = Get<IList>(both[3], "Tools").Cast<object>().Skip(5);
        var tools = common.Concat(extra).ToArray();
        Check(both.Count==4 && common.Count()==5 && extra.Count()==2 &&
            tools.Select(t=>(int)Call(measured, "Match", mixed, t)).SequenceEqual(Enumerable.Range(25,7))
            && tools.All(t=>Get<IDictionary>(t, "Parameters")["vkc"].Equals("0"))
            && tools.All(t=>!(bool)Call(batch, "HasNativeSample", mixed, t))
            && Enumerable.Range(25,7).All(id=>Call(captures,"Find",id)==null),
            "new practice data round-trips without inheriting a key or an old measured reference");
        Check(Get<int>(Call(importer, "Prepare", mixed), "Missing") == 0 && Get<int>(prepare(), "Missing")==0,
            "both practice generations still match after importing the new set");
    }

    static void ImportBrushPacks(Assembly product)
    {
        var importer = product.GetType("AtriKeys.ChengmoImport", true);
        var packs = product.GetType("AtriKeys.BrushPack", true);
        var measured = product.GetType("AtriKeys.MeasuredBrush", true);
        var current = packs.GetField("Default", Static).GetValue(null);
        var classic = packs.GetField("Classic", Static).GetValue(null);
        var all = (IList)packs.GetField("All", Static).GetValue(null);
        var studies = (IList)product.GetType("AtriKeys.BrushStudy", true).GetField("All", Static).GetValue(null);
        Check(all[0] == current && all.Contains(classic) && Get<string>(current, "Name") == "角色插画"
            && Get<string>(classic, "Name") == "基础练习", "default and classic pack identity");
        var old = packs.GetField("Legacy", Static).GetValue(null);
        Check(all.Count==2 && !all.Contains(old) && all.Cast<object>().Concat(new[]{old}).SelectMany(p => Get<int[]>(p, "Order")).OrderBy(i => i)
            .SequenceEqual(Enumerable.Range(0, studies.Count)), "every reference belongs to exactly one pack");

        var settings = Fixture(Path.Combine(Root, "多套画笔"));
        var dir = Tools(settings);
        var backups = Path.Combine(Root, "多套备份");
        Func<object,object> prepare = pack => Call(importer, "PreparePack", Load(settings), pack);
        var personal = Path.Combine(dir, "2.saitdat");
        string original = File.ReadAllText(personal).Replace("画笔＝甲=A", "轮廓勾线");
        File.WriteAllText(personal, original, Utf8);
        Call(prepare(classic), "Install", backups);
        var plan = prepare(current);
        Check(Get<int>(plan, "Total") == 12 && Get<int>(plan, "Missing") == 12 && Get<int>(plan, "Conflicts") == 1,
            "the classic set never satisfies the new recipes");
        Call(plan, "Install", backups);
        var loaded = Load(settings);
        var groups = Get<IList>(loaded, "Groups").Cast<object>().Skip(2).ToArray();
        Check(groups.Select(g => Get<string>(g, "Name")).SequenceEqual(
            new[] { "基础练习·常用", "基础练习·特殊", "角色插画·常用", "角色插画·特殊" })
            && groups.Select(g => Get<IList>(g, "Tools").Count).SequenceEqual(new[] { 5, 2, 9, 3 }),
            "each pack has its own pair of groups");
        var added = groups.Skip(2).SelectMany(g => Get<IList>(g, "Tools").Cast<object>()).ToArray();
        Check(added.Select(t => (int)Call(measured, "Match", loaded, t)).SequenceEqual(Enumerable.Range(13, 12)),
            "new tools round-trip to their own material and measured sample in painting order");
        Check(added.Select(t => Get<string>(t, "Name")).SequenceEqual(new[] {
            "起稿铅笔", "轮廓勾线（角色插画）", "眼线睫毛", "底色平涂", "阴影扁笔", "半透明叠色",
            "混色水彩", "柔边喷枪", "边缘模糊", "双线发丝", "头发高光", "虹膜光点"
        }) && File.ReadAllText(personal) == original,
            "keep the user's same-named brush when installing the new pack");
        Check(added.SelectMany(t => new[] { Get<string>(t, "Texture"), Get<string>(t, "Tip") })
            .Where(s => !String.IsNullOrEmpty(s)).SequenceEqual(new[] { "角色插画-铅笔纸纹", "角色插画-弧形扁锋",
                "角色插画-双线发丝", "角色插画-分段高光", "角色插画-虹膜光点" }), "descriptive material names");
        Check(File.ReadAllText(Path.Combine(Get<string>(plan, "BackupPath"), "还原说明.txt")).Contains("角色插画"),
            "the backup identifies the pack that was installed");

        Func<int, string> toolFile = i => Path.Combine(dir, Get<int>(added[i], "Id") + ".saitdat");
        var arc = toolFile(1);
        var size = (string)Get<IDictionary>(added[1], "Parameters")["cursize"];
        var resized = File.ReadAllText(arc).Replace("cursize=I:" + size, "cursize=I:" + (Int32.Parse(size) + 17))
            .Replace("vkc=I:0", "vkc=I:87");
        File.WriteAllText(arc, resized, Utf8);
        var repeat = prepare(current);
        Check(Get<int>(repeat, "Missing") == 0 && Get<int>(repeat, "Resized") == 1
            && (string)Call(repeat, "Shortcut", 14) == "W" && Get<int>(prepare(classic), "Missing") == 0,
            "a resized conflict copy remains usable without duplicating either pack");

        // Simulate a mixed library with a legacy group, two resized tools and a customised ink tip.
        var group = Path.Combine(dir, "_" + Get<int>(groups[2], "Id") + ".saitgrp");
        File.WriteAllText(group, File.ReadAllText(group).Replace("角色插画", "晴汐"), Utf8);
        var oldArc = resized.Replace("轮廓勾线（角色插画）", "游丝长线（晴汐2）");
        var sketch = File.ReadAllText(toolFile(0)).Replace("起稿铅笔", "雾铅起形").Replace("cursize=I:180", "cursize=I:191");
        var plane = File.ReadAllText(toolFile(4)).Replace("阴影扁笔", "弦月切面")
            .Replace("角色插画-弧形扁锋", "晴汐-弦月锋").Replace("curdens=I:100", "curdens=I:64");
        var tip = Path.Combine(settings, @"brushfom\bristle\角色插画-弧形扁锋.bmp");
        File.Move(tip, Path.Combine(settings, @"brushfom\bristle\晴汐-弦月锋.bmp"));
        File.WriteAllText(arc, oldArc, Utf8);
        File.WriteAllText(toolFile(0), sketch, Utf8);
        File.WriteAllText(toolFile(4), plane, Utf8);
        var patch = prepare(current);
        Check(Get<int>(patch, "Resized") == 2 && (string)Call(patch, "Shortcut", 14) == "W"
            && Get<string[]>(patch, "AddNames").SequenceEqual(new[] { "阴影扁笔" })
            && (string)Call(patch, "TargetGroupName", false) == "晴汐·常用", "preview repairs in the original group");
        Call(patch, "Install", backups);
        var repaired = Get<IList>(Load(settings), "Groups");
        Check(repaired.Count == 6 && Get<string>(repaired[4], "Name") == "晴汐·常用"
            && Get<string>(Get<IList>(repaired[4], "Tools")[9], "Name") == "阴影扁笔"
            && !File.Exists(tip) && Get<int>(prepare(current), "Missing") == 0,
            "append the missing recipe once using its new name and the existing legacy tip");
        Check(File.ReadAllText(arc) == oldArc && File.ReadAllText(toolFile(0)) == sketch
            && File.ReadAllText(toolFile(4)) == plane, "keep resized and customised legacy tools unchanged");
    }

    static void AutoUpdateBrushes(Assembly product)
    {
        var settings = Fixture(Path.Combine(Root, "自动更新"));
        var dir = Tools(settings);
        var file = Path.Combine(Root, "角色插画同步.ini");
        var backups = Path.Combine(Root, "更新前备份");
        var auto = product.GetType("AtriKeys.AutoPack", true);
        var archive = product.GetType("AtriKeys.BrushArchive", true);
        var importer = product.GetType("AtriKeys.ChengmoImport", true);
        var pack = product.GetType("AtriKeys.BrushPack", true).GetField("Default", Static).GetValue(null);
        var recipes = (IList)product.GetType("AtriKeys.MeasuredBrush", true).GetField("Recipes", Static).GetValue(null);
        Func<object> snapshot = () => Load(settings);
        Func<int> backupCount = () => ((IList)Call(archive, "List", snapshot(), backups)).Count;
        Check((int)Call(auto, "Enroll", snapshot(), file) == 0 && !File.Exists(file),
            "do not enroll a library with no matching brushes");
        var plan = Call(importer, "PreparePack", snapshot(), pack);
        Call(plan, "Install", Path.Combine(Root, "自动更新导入"));
        var original = snapshot();
        Call(auto, "Update", file, backups, false);
        Check(!Changed(original) && !File.Exists(file) && backupCount() == 0,
            "installing a pack does not opt a library into updates");
        Check((int)Call(auto, "Enroll", original, file) == 12 && !Changed(original),
            "enrollment only records the twelve installed tools");

        // Stand in for an older release by exchanging two pencil recipes in
        // its registration. Keep their native IDs, group slots and filenames.
        var lines = File.ReadAllLines(file);
        int a = Array.FindIndex(lines, line => line.StartsWith("13\t"));
        int b = Array.FindIndex(lines, line => line.StartsWith("14\t"));
        int first = Int32.Parse(lines[a].Split('\t')[1]), second = Int32.Parse(lines[b].Split('\t')[1]);
        Action stageRevision = () => {
            lines[1] = "0";
            for (int i = 2; i < lines.Length; i++)
                if (lines[i].StartsWith("13\t") || lines[i].StartsWith("14\t"))
                    lines[i] = (lines[i].StartsWith("13\t") ? "14" : "13") + lines[i].Substring(2);
            File.WriteAllLines(file, lines, Utf8);
        };
        stageRevision();
        var pen = Path.Combine(dir, first + ".saitdat");
        var resized = File.ReadAllText(pen).Replace("cursize=I:180", "cursize=I:191").Replace("vkc=I:0", "vkc=I:81");
        File.WriteAllText(pen, resized, Utf8);
        var third = lines.Single(line => line.StartsWith("15\t")).Split('\t')[1];
        var customFile = Path.Combine(dir, third + ".saitdat");
        var custom = Regex.Replace(File.ReadAllText(customFile), @"curdens=I:\d+", "curdens=I:23");
        File.WriteAllText(customFile, custom, Utf8);
        var personal = Path.Combine(dir, "2.saitdat");
        var untouched = File.ReadAllText(personal);
        var before = snapshot();
        Call(auto, "Update", file, backups, true);
        Check(!Changed(before) && File.ReadAllLines(file).SequenceEqual(lines) && backupCount() == 0,
            "defer the pending revision while SAI2 is running");

        Call(auto, "Update", file, backups, false);
        var after = snapshot();
        var tools = Get<IList>(after, "Brushes").Cast<object>().ToDictionary(t => Get<int>(t, "TargetId"));
        Check((bool)Call(recipes[14], "Matches", after, tools[first], true)
            && (bool)Call(recipes[13], "Matches", after, tools[second], true),
            "apply changed recipes and materials in place after SAI2 exits");
        Check(Get<double>(tools[first], "Size") == 19.1 && Get<string>(tools[first], "Keys") == "Q"
            && File.ReadAllText(personal) == untouched, "preserve the user's size, key and unrelated brush");
        var saved = (IList)Call(archive, "List", after, backups);
        Check(saved.Count == 1 && File.ReadAllText(Path.Combine(Get<string>(saved[0], "Folder"),
            @"备份\settings\custool\nrm", first + ".saitdat")) == resized, "save the pre-update library once");
        Call(auto, "Update", file, backups, false);
        Check(!Changed(after) && backupCount() == 1, "the current revision never rewrites a preset");
        lines = File.ReadAllLines(file);
        Check(Int32.Parse(lines[1]) > 0, "the new revision is recorded after the update");
        Check(File.ReadAllText(customFile) == custom && !lines.Any(line => line.StartsWith("15\t")),
            "detach a locally modified brush instead of resetting its paint controls");
        lines[1] = "0";
        File.WriteAllLines(file, lines, Utf8);
        Call(auto, "Update", file, backups, false);
        Check(!Changed(after) && backupCount() == 1, "unchanged recipes do not create redundant backups");
        stageRevision();
        Call(auto, "Disable", file);
        Call(auto, "Update", file, backups, false);
        Check(!Changed(after) && backupCount() == 1, "disabling cancels pending updates");
    }

    static void ManageLibrary(Assembly product)
    {
        var settings=Fixture(Path.Combine(Root,"整理"));
        var dir=Tools(settings);
        var records=Path.Combine(Root,"恢复点");
        var archive=product.GetType("AtriKeys.BrushArchive",true);
        var library=product.GetType("AtriKeys.BrushDuplicates",true);
        var importer=product.GetType("AtriKeys.ChengmoImport",true);
        var pack=product.GetType("AtriKeys.BrushPack",true).GetField("Default",Static).GetValue(null);
        Func<object> snapshot=()=>Load(settings);
        Func<object> plan=()=>Call(importer,"PreparePack",snapshot(),pack);
        Func<object,IList> backups=p=>(IList)Call(archive,"List",p,records);
        var backup=Call(archive,"Save",snapshot(),records,"手动备份");
        var original=Directory.GetFiles(dir).ToDictionary(f=>f,f=>File.ReadAllBytes(f));
        string locked=Path.Combine(dir,"_0.saitset");
        var lockedPlan=Call(plan(),"SelectMissing",new[]{13});
        using(var stream=File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.Read))
            Reject<IOException>(()=>Call(lockedPlan,"Install",Path.Combine(Root,"中断")),"locked set cancels import");
        Check(original.Count==Directory.GetFiles(dir).Length&&!File.Exists(Path.Combine(settings,@"brushtex\角色插画-铅笔纸纹.bmp")),
            "failed append cleaned up new tools and material");
        var one=Call(plan(),"SelectMissing",new[]{14});
        Check(Get<int>(one,"Missing")==1&&Get<string[]>(one,"AddNames")[0]=="轮廓勾线","only the requested study");
        Call(one,"Install",records);
        Check(Get<int>(plan(),"Missing")==11&&Get<IList>(snapshot(),"Groups").Count==3,"single tool adds one group");
        var subset=Call(plan(),"SelectMissing",new[]{13,14,17,17,23});
        Check(Get<int>(subset,"Missing")==3,"skip existing and repeated selections");
        Call(subset,"Install",records);
        Check(Get<int>(plan(),"Missing")==8&&Get<IList>(snapshot(),"Groups").Count==4,
            "partial install across both groups");
        Check(backups(snapshot()).Count==3 && backups(Load(Fixture(Path.Combine(Root,"另一个库")))).Count==0,
            "only the current library's manual and automatic backups are listed");
        var target=Get<IList>(snapshot(),"Groups")[2];
        var source=Path.Combine(dir,"_"+Get<int>(target,"Id")+".saitgrp");
        var first=Get<int>(Get<IList>(target,"Tools")[0],"Id");
        var next=Get<int>(Get<IList>(target,"Tools")[1],"Id");
        var prior=snapshot();
        var arc=Get<IList>(prior,"Brushes").Cast<object>().Single(t=>Get<int>(t,"Id")==first);
        Call(archive,"Remove",prior,arc,records);
        Check(Get<int>(plan(),"Missing")==9&&File.ReadAllText(source).Contains("csrbid0=I:"+(unchecked((int)0x90000000)+next)),
            "remove one slot and move tool selection to a surviving brush");
        var checkpoint=backups(snapshot())[0];
        Call(checkpoint,"Restore",snapshot(),records);
        Check(Get<int>(plan(),"Missing")==8,"restore the removed brush");
        using(var stream=File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.Read))
            Reject<IOException>(()=>Call(backup,"Restore",snapshot(),records),"locked set cancels restore");
        Check(Get<int>(plan(),"Missing")==8,"failed restore preserves current-only tools and groups");
        File.WriteAllBytes(Path.Combine(settings,@"brushtex\麻纸.bmp"),new byte[128]);
        Call(backup,"Restore",snapshot(),records);
        Check(original.Count==Directory.GetFiles(dir).Length&&original.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value))
            && new FileInfo(Path.Combine(settings,@"brushtex\麻纸.bmp")).Length==64,
            "ordinary tools, sparse groups, inactive files, links and texture restored");
        var undo=backups(snapshot())[0];
        Call(undo,"Restore",snapshot(),records);
        Check(Get<int>(plan(),"Missing")==8&&new FileInfo(Path.Combine(settings,@"brushtex\麻纸.bmp")).Length==128,
            "a restore can be undone");
        var loose=Path.Combine(settings,@"brushtex\角色插画-铅笔纸纹.bmp");
        Call(backup,"Restore",snapshot(),records);
        File.WriteAllBytes(loose,new byte[96]);
        Call(undo,"Restore",snapshot(),records);
        Check(new FileInfo(loose).Length>96,"archive reinstates a tip that had the same name");
        Call(backups(snapshot())[0],"Restore",snapshot(),records);
        Check(new FileInfo(loose).Length==96,"undo restores an unreferenced texture with a colliding name");
        string pencil=File.ReadAllText(Path.Combine(dir,"2.saitdat"));
        File.WriteAllText(Path.Combine(dir,"9001.saitdat"),pencil.Replace("画笔＝甲=A","复制笔").Replace("vkc=I:81","vkc=I:66")
            .Replace("cursize=I:185","cursize=I:225"),Utf8);
        File.WriteAllText(Path.Combine(dir,"9002.saitdat"),pencil.Replace("curdens=I:94","curdens=I:52"),Utf8);
        Write(Path.Combine(dir,"9003.saitlnk"),"tarcat=I:1\ntarid=I:2");
        var groupPath=Path.Combine(dir,"_6.saitgrp");
        File.WriteAllText(groupPath,File.ReadAllText(groupPath).Replace("6=4","6=4\n8=9001\n9=9002\n15=9003"),Utf8);
        var profile=snapshot();
        var duplicates=((IEnumerable)Call(library,"Find",profile)).Cast<int>().OrderBy(i=>i);
        Check(duplicates.SequenceEqual(new[]{2,9001}),"copies ignore diameter and shortcut but not actual paint parameters or links");
        var brushes=Get<IList>(profile,"Brushes");
        var related=(IList)Call(library,"Related",profile,brushes[0]);
        Check(related.Count==2&&Get<int>(related[0],"Id")==9001,"show same-recipe then same-name candidates");
        var pair=Array.CreateInstance(brushes[0].GetType(),2);
        pair.SetValue(brushes[0],0);pair.SetValue(related[0],1);
        var diff=((IEnumerable)Call(library,"Differences",(object)pair)).Cast<string>().Single();
        Check(diff.Contains("笔径")&&diff.Contains("18.5")&&diff.Contains("22.5"),"readable parameter differences");
        Call(archive,"Remove",profile,brushes.Cast<object>().Single(t=>Get<int>(t,"Id")==9003),records);
        Check(Get<IList>(snapshot(),"Brushes").Cast<object>().Any(t=>Get<int>(t,"Id")==2),
            "removing one linked slot does not delete its target");
    }

    static void BrokenFiles(string docs, string settings, string second)
    {
        Check(Detect(docs, second).Count == 2, "multiple profiles");
        var dir = Tools(settings);
        var link = Path.Combine(dir, "8.saitlnk");
        var pen = Path.Combine(dir, "2.saitdat");
        Write(link, "tarcat=I:1\ntarid=I:9");
        Reject<InvalidDataException>(() => Load(settings), "cycle");
        Write(link, "tarcat=I:1\ntarid=I:999");
        Reject<InvalidDataException>(() => Load(settings), "dangling link");
        Write(link, "tarcat=I:2\ntarid=I:1");
        Check(Get<IList>(Load(settings), "Tools").Cast<object>().All(t => !Get<bool>(t, "IsLink")), "foreign category link");
        File.WriteAllText(pen, "tidstr=S:brush\nname=U:partial");
        Reject<InvalidDataException>(() => Load(settings), "partial write");
        Check(Detect(docs, second).Count == 1, "skip broken profile without dropping valid alternative");
        File.WriteAllBytes(pen, new byte[] { 255, 255, 255, 255 });
        Reject<InvalidDataException>(() => Load(settings), "malformed UTF-8");
        File.WriteAllBytes(pen, new byte[1024 * 1024 + 1]);
        Reject<InvalidDataException>(() => Load(settings), "oversized record");
    }

    static object Entry(string title)
    {
        return ((IList)Call(guide, "Search", "")).Cast<object>().SingleOrDefault(e => Get<string>(e, "Title") == title);
    }

    static void Link(string settings)
    {
        Call(guide, "ChangeProfile", Load(settings), true, false, Call(guide, "LoadProfileEdits", settings));
    }

    static void ShortcutProjection(Assembly product, string settings)
    {
        string catalog = Path.Combine(Root, "快捷键.tsv");
        string manual = "自定义\tF1\t手动项\t用户自定义的功能\n";
        File.WriteAllText(catalog, manual, Utf8);
        var usage = Activator.CreateInstance(product.GetType("AtriKeys.ShortcutUsage", true), true);
        var source = Load(settings);
        Link(settings);
        Check(Entry("选区笔") != null, "linked aliases collapse to one entry");
        Check(Get<string>(Entry("切换到笔刷组"), "Keys") == "M", "include group shortcuts");
        Check(Entry("手动项") != null && Entry("星") == null, "manual binding takes priority");
        Check(Entry("桶") == null && Entry("点") == null, "skip unbound and unsupported shortcuts");
        Check((string)Call(usage, "MatchChord", (int)'Q') == "Q", "counter matches current shortcuts");
        Reject<InvalidOperationException>(() => Call(guide, "SaveEntry", Entry("画笔＝甲=A"), "绘制", "F1", "备注", "", ""), "override collides with a manual binding");
        Call(guide, "SaveEntry", Entry("画笔＝甲=A"), "绘制", "Q", "备注", "", "");
        Call(guide, "DeleteEntry", Entry("选区笔"));
        Check(!Changed(source), "local edits leave the source profile intact");
        var pen = Path.Combine(Tools(settings), "2.saitdat");
        Write(pen, "tidstr=S:pencil\nname=U:画笔＝甲=A\nvkc=I:66");
        Link(settings);
        Check(Get<string>(Entry("备注"), "Keys") == "B" && Entry("选区笔") == null, "aliases and hidden tools persist after refresh");
        Check((string)Call(usage, "MatchChord", (int)'B') == "B" && Call(usage, "MatchChord", (int)'Q') == null, "counter tracks rebinding");
        Call(guide, "SaveEntry", Entry("备注"), "绘制", "K", "备注", "", "");
        Write(pen, "tidstr=S:pencil\nname=U:画笔＝甲=A\nvkc=I:67");
        Link(settings);
        Check(Get<string>(Entry("备注"), "Keys") == "K", "explicit shortcut override wins");
        Call(guide, "ChangeProfile", null, false, false, null);
        Check(Entry("备注") == null && Entry("手动项") != null, "disconnect restores original catalog");
        Check(File.ReadAllText(catalog) == manual && !File.Exists(Path.Combine(Root, "快捷键统计.tsv")), "no catalog or usage writes");
    }

    static void KeyPlans(Assembly product)
    {
        string settings = Fixture(Path.Combine(Root, "成组键位")),dir = Tools(settings),backup = Path.Combine(Root,"交换备份");
        var target=product.GetType("AtriKeys.SaiKeyTarget",true);
        var binding=product.GetType("AtriKeys.SaiKeyBinding",true);
        var plan=product.GetType("AtriKeys.SaiKeyPlan",true);
        var writer=product.GetType("AtriKeys.SaiKeyBatchWriter",true);
        var schemes=product.GetType("AtriKeys.SaiKeyScheme",true);
        var empty=Array.CreateInstance(binding,0);
        Func<int,object> find=id=>((IEnumerable)Call(target,"List",Load(settings))).Cast<object>().Single(t=>Get<int>(t,"Id")==id);
        Func<int,int,object> swap=(first,second)=>Call(plan,"Swap",Load(settings),find(first),find(second),empty);
        Func<object,Func<bool>,object> apply=(p,test)=>Call(writer,"Apply",p,settings,backup,test);
        Func<bool> closed=()=>false;
        string aFile=Path.Combine(dir,"2.saitdat"), bFile=Path.Combine(dir,"1.saitdat");
        byte[] a=File.ReadAllBytes(aFile), b=File.ReadAllBytes(bFile);
        var before=Call(schemes,"Capture","线稿",Load(settings),empty);
        var change=swap(2,1);
        Check(change!=null && swap(2,4)==null && swap(2,5)==null,"swaps require two supported native keys");
        Check(Call(change,"Problem",Load(settings),false)==null,"paired final state accepts an occupied key");
        Reject<IOException>(()=>apply(change,()=>true),"active host keeps both keys");
        using(File.Open(bFile,FileMode.Open,FileAccess.Read,FileShare.None))
            Reject<IOException>(()=>apply(change,closed),"locked second tool prevents partial swap");
        Check(File.ReadAllBytes(aFile).SequenceEqual(a) && File.ReadAllBytes(bFile).SequenceEqual(b),"preflight preserved both originals");
        int calls=0;
        Reject<IOException>(()=>apply(change,()=>++calls==3),"host opens between writes");
        Check(calls==3 && File.ReadAllBytes(aFile).SequenceEqual(a) && File.ReadAllBytes(bFile).SequenceEqual(b),
            "failure midway rolls back both files");
        File.WriteAllText(aFile,File.ReadAllText(aFile).Replace("cursize=I:185","cursize=I:292"),new UTF8Encoding(true));
        a=File.ReadAllBytes(aFile);
        apply(change,closed);
        Check(Get<int>(find(2),"Key")=='A' && Get<int>(find(1),"Key")=='Q' && File.ReadAllText(aFile).Contains("cursize=I:292"),
            "linked tool and pencil exchanged, latest unrelated settings retained");
        int backups=Directory.GetDirectories(backup).Length;
        apply(change,closed);
        Check(Directory.GetDirectories(backup).Length==backups,"completed queue recovery does not duplicate backups");
        var reverse=Call(change,"Reverse",empty);
        apply(reverse,closed);
        Check(File.ReadAllBytes(aFile).SequenceEqual(a) && File.ReadAllBytes(bFile).SequenceEqual(b),"reverse swap exact bytes");
        apply(swap(-6,2),closed);
        Check(Get<int>(find(-6),"Key")=='Q' && Get<int>(find(2),"Key")=='M',"swap group and tool");
        apply(Call(before,"Prepare",Load(settings)),closed);
        Check(Get<int>(find(-6),"Key")=='M' && Get<int>(find(2),"Key")=='Q',"scheme restores both native files");
        File.WriteAllText(bFile,File.ReadAllText(bFile).Replace("选区笔","新工具"),Utf8);
        Reject<InvalidOperationException>(()=>apply(change,closed),"renamed target rejected");
        Reject<InvalidOperationException>(()=>Call(before,"Prepare",Load(settings)),"scheme cannot overwrite a reused ID");
        Check(File.ReadAllBytes(aFile).SequenceEqual(a),"failed validation leaves other side untouched");
        File.WriteAllBytes(bFile,b);
        var other=Path.Combine(dir,"4.saitdat");
        File.WriteAllText(other,File.ReadAllText(other).Replace("vkc=I:0","vkc=I:65"),Utf8);
        Check(swap(2,1)==null && Call(change,"Problem",Load(settings),false)!=null,"existing or newly shared keys rejected");
        Reject<InvalidOperationException>(()=>apply(change,closed),"third owner changed during wait");
        Check(Directory.GetFiles(dir,"*.tmp").Length==1 && File.ReadAllText(aFile+".tmp")=="partial",
            "transaction temporaries cleaned and independent sidecars preserved");
    }

    static void KeyBindings(Assembly product)
    {
        string settings = Fixture(Path.Combine(Root, "键位 测试"));
        string dir = Tools(settings), backup = Path.Combine(Root,"原键备份");
        var target = product.GetType("AtriKeys.SaiKeyTarget",true);
        var binding = product.GetType("AtriKeys.SaiKeyBinding",true);
        var live = product.GetType("AtriKeys.SaiLiveKeys",true);
        Func<int,object> read = id => ((IEnumerable)Call(target,"List",Load(settings))).Cast<object>().Single(t=>Get<int>(t,"Id")==id);
        Func<int,int,object> assign = (id,key) => Call(binding,"Create",read(id),key);
        Func<bool> closed = () => false;
        Func<object,object> apply = item => Call(item,"Apply",settings,backup,closed);
        Func<object,string> problem = item => (string)Call(item,"Problem",Load(settings),Array.CreateInstance(binding,0));
        object pencil = assign(2,'P');
        string path = Path.Combine(dir,"2.saitdat");
        string old = File.ReadAllText(path).Replace("\n","\r\n") + "# trailing note\r\n";
        File.WriteAllText(path,old,new UTF8Encoding(true));
        byte[] initial = File.ReadAllBytes(path);
        Check(problem(pencil)==null && problem(assign(2,'A')).Contains("选区笔") &&
            problem(assign(2,'M')).Contains("笔刷组"),"normal and group conflicts");
        Check(problem(assign(5,'D'))!=null && problem(assign(2,0x30020))!=null &&
            problem(assign(2,0x80051))!=null && problem(assign(2,0x7b))!=null,"unsupported, picker, Win, F12");
        Check(problem(assign(2,0x60073))!=null && problem(assign(2,0x7002e))!=null,
            "extra modifiers do not bypass system key exclusions");
        Reject<IOException>(()=>Call(pencil,"Apply",settings,backup,new Func<bool>(()=>true)),"running SAI");
        Check(!Directory.Exists(backup) && File.ReadAllBytes(path).SequenceEqual(initial),"no disk change while running");
        string store=Path.Combine(Root,"键位记录.tsv");
        var queue = Array.CreateInstance(binding,1);
        queue.SetValue(pencil,0);
        Call(binding,"Save",store,queue);
        var loaded = (IList)Call(binding,"Read",store);
        Check(loaded.Count==1 && Get<int>(loaded[0],"After")=='P' && Get<bool>(loaded[0],"Pending"),"queue restart");
        Check(((string)Call(assign(4,'P'),"Problem",Load(settings),loaded)).Contains("冲突"),"pending collision");
        var beforeFiles=Directory.GetFiles(dir).Where(f=>f!=path).ToDictionary(f=>f,File.ReadAllBytes);
        apply(loaded[0]);
        Check(Get<int>(read(2),"Key")=='P' && File.ReadAllText(path)==old.Replace("vkc=I:81","vkc=I:80") &&
            File.ReadAllBytes(path)[0]==239,"only vkc changed, preserving BOM and CRLF");
        Check(beforeFiles.All(f=>File.ReadAllBytes(f.Key).SequenceEqual(f.Value)),"other files unchanged");
        Check(File.ReadAllBytes(Directory.GetFiles(backup,"2.saitdat",SearchOption.AllDirectories).Single()).SequenceEqual(initial),
            "backup matches original bytes");
        apply(loaded[0]);
        Check(Directory.GetDirectories(backup).Length==1,"idempotent interrupted queue recovery");
        apply(assign(2,'Q'));
        Check(initial.SequenceEqual(File.ReadAllBytes(path)),"exact undo");
        var linkFiles = Directory.GetFiles(dir,"*.saitlnk").ToDictionary(f=>f,File.ReadAllBytes);
        var changed = apply(assign(1,'X'));
        Check(((IEnumerable)Get<object>(changed,"Tools")).Cast<object>().Where(t=>Get<int>(t,"TargetId")==1)
            .All(t=>Get<string>(t,"Keys")=="X") && linkFiles.All(f=>File.ReadAllBytes(f.Key).SequenceEqual(f.Value)),
            "links share the new key without editing links");
        apply(assign(-6,'L'));
        Check(Get<int>(read(-6),"Key")=='L',"group key");
        apply(assign(4,'G'));
        Check(Get<int>(read(4),"Key")=='G',"formerly unassigned tool");
        apply(assign(4,0));
        Check(Get<int>(read(4),"Key")==0,"clear key");
        object held = assign(2,'H');
        File.WriteAllText(path,old.Replace("cursize=I:185","cursize=I:371"),Utf8);
        apply(held);
        Check(File.ReadAllText(path).Contains("cursize=I:371"),"latest diameter survives delayed write");
        var pending = assign(2,'U');
        File.WriteAllText(path,old.Replace("vkc=I:81","vkc=I:66"),Utf8);
        Reject<InvalidOperationException>(()=>apply(pending),"native key changed");
        File.WriteAllText(path,old.Replace("画笔＝甲=A","不同的笔").Replace("vkc=I:81","vkc=I:72"),Utf8);
        Reject<InvalidOperationException>(()=>apply(pending),"reused target");
        File.WriteAllText(path,old.Replace("vkc=I:81","vkc=I:72\r\nvkc=I:72"),Utf8);
        Reject<InvalidDataException>(()=>apply(pending),"ambiguous key");
        File.WriteAllText(path,old.Replace("vkc=I:81","vkc=I:72").Replace("--EOF--",""),Utf8);
        Reject<InvalidDataException>(()=>apply(pending),"partial file");
        File.WriteAllText(path,old.Replace("vkc=I:81","vkc=I:72"),Utf8);
        int probe=0;
        Reject<IOException>(()=>Call(pending,"Apply",settings,backup,new Func<bool>(()=>++probe==2)),"opened mid-write");
        Check(Get<int>(read(2),"Key")=='H' && Directory.GetFiles(dir,"*.tmp").Single()==path+".tmp" &&
            File.ReadAllText(path+".tmp")=="partial","race kept key and unrelated temporary file intact");
        var combo = assign(2,0x50046);
        Check(Get<object>(combo,"Mode").ToString()=="Live","combinations stay in the app");
        Reject<InvalidOperationException>(()=>apply(combo),"combo never persists to SAI");
        var cmd=Call(binding,"Create",Call(target,"Command","撤销",0x1005a),0x77);
        Check(problem(cmd)==null && Get<bool>(cmd,"Active"),"command map");
        Reject<InvalidOperationException>(()=>apply(cmd),"command never touches native settings");
        Check((uint)Call(live,"Modifiers",0x50042)==6 && (uint)Call(live,"Modifiers",0x20042)==1,"Windows modifiers");
        Check(((int[])Call(live,"CommandKeys",0x5005a,0)).SequenceEqual(new[]{17,16,90,-90,-16,-17}) &&
            ((int[])Call(live,"CommandKeys",0x5005a,0x10000)).SequenceEqual(new[]{16,90,-90,-16}) &&
            Call(live,"CommandKeys",0x1005a,0x20000)==null,"never release physical modifiers");
        File.WriteAllText(store,"broken",Utf8);
        Reject<InvalidDataException>(()=>Call(binding,"Read",store),"invalid queue retained");
        Console.WriteLine("PASS tool, group, command mapping, delayed write, conflict, backup and rollback");
    }

    static int Main()
    {
        try
        {
            if (File.Exists(Path.Combine(Root, "快捷键.tsv")) || Directory.Exists(Path.Combine(Root, "OneDrive")))
                throw new IOException("Use run.ps1 with a new output directory.");
            var product = Assembly.LoadFrom(Path.Combine(Root, "SAITRI.exe"));
            profile = product.GetType("AtriKeys.SaiProfile", true);
            guide = product.GetType("AtriKeys.GuideData", true);
            var docs = Path.Combine(Root, "OneDrive", "我的文档");
            var second = Path.Combine(Root, "Documents");
            var settings = Fixture(docs);
            GridGeometry(product,settings);
            ReadProfile(docs, settings);
            MeasuredInkingTools(product);
            ImportChengmo(product);
            ImportBrushPacks(product);
            AutoUpdateBrushes(product);
            ManageLibrary(product);
            var other = Fixture(second);
            BrokenFiles(docs, settings, second);
            ShortcutProjection(product, other);
            KeyBindings(product);
            KeyPlans(product);
            Console.WriteLine("PASS SAI2 {0} offline checks", checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL SAI2 after {0} checks. {1}", checks, error);
            return 1;
        }
    }
}
