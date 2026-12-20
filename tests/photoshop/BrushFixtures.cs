using System;
using System.Linq;
using System.Text;

// Minimal Photoshop descriptors written entirely in memory. The two fixtures
// deliberately share one mask so counting samples as presets breaks a test.
internal static class BrushFixtures
{
    internal const string MaskId = "00000000-0000-0000-0000-000000000001";

    internal static byte[] Join(params byte[][] parts)
    {
        return parts.SelectMany(part => part).ToArray();
    }

    internal static byte[] Number(int n) { return BitConverter.GetBytes(n).Reverse().ToArray(); }
    internal static byte[] Raw(string text) { return Encoding.ASCII.GetBytes(text); }

    static byte[] Unicode(string text)
    {
        return Join(Number(text.Length + 1), Encoding.BigEndianUnicode.GetBytes(text + "\0"));
    }

    static byte[] Tag(string name)
    {
        return Join(Number(name.Length == 4 ? 0 : name.Length), Raw(name));
    }

    static byte[] Field(string name, string value)
    {
        return Join(Tag(name), Raw("TEXT"), Unicode(value));
    }

    static byte[] Metric(string name, string unit, double value)
    {
        return Join(Tag(name), Raw("UntF" + unit), BitConverter.GetBytes(value).Reverse().ToArray());
    }

    static byte[] ObjectOf(string type, params byte[][] fields)
    {
        return Join(Raw("Objc"), Unicode(""), Tag(type), Number(fields.Length), Join(fields));
    }

    static byte[] Section(string name, string key, params byte[][] objects)
    {
        var bytes = Join(Number(16), Unicode(""), Tag("null"), Number(1), Tag(key),
            Raw("VlLs"), Number(objects.Length), Join(objects));
        return Join(Raw("8BIM" + name), Number(bytes.Length), bytes);
    }

    static byte[] Tip(double size)
    {
        return Join(Tag("Brsh"), ObjectOf("computedBrush", Metric("Dmtr", "#Pxl", size),
            Metric("Hrdn", "#Prc", 68), Metric("Rndn", "#Prc", 54), Metric("Angl", "#Ang", -35)));
    }

    internal static byte[] Preset(string id, double size, string tool = "PbTl", string name = "墨 ✍")
    {
        return ObjectOf("brushPreset", Field("Nm  ", name), Field("zuid", id),
            Join(Tag("dualBrush"), ObjectOf("dualBrush", Tip(999), Field("Nm  ", "辅助"))),
            Tip(size), Join(Tag("toolOptions"), ObjectOf(tool, Tip(888))));
    }

    internal static byte[] Catalog(params byte[][] rows)
    {
        return Section("desc", "Brsh", rows);
    }

    internal static byte[] Folders(bool valid)
    {
        var outer = ObjectOf("Grup", Field("Nm  ", "外层"));
        var inner = ObjectOf("Grup", Field("Nm  ", "内层"));
        var end = ObjectOf("groupEnd");
        var brush = ObjectOf("preset");
        if (!valid) return Section("phry", "hierarchy", outer, brush, end);
        return Section("phry", "hierarchy", outer, brush, inner, brush, end, end, brush);
    }

    internal static byte[] BadString(int length)
    {
        return Catalog(ObjectOf("brushPreset", Join(Tag("Nm  "), Raw("TEXT"), Number(length))));
    }

    internal static byte[] Sampled()
    {
        var tip = Join(Tag("Brsh"), ObjectOf("sampledBrush", Field("sampledData", MaskId)));
        var presets = Catalog(ObjectOf("brushPreset", Field("Nm  ", "Ink"), tip),
            ObjectOf("brushPreset", Field("Nm  ", "Chalk"), tip));
        // Version 6.2 uses a 301-byte mask header followed by bounds, depth,
        // compression and pixels. This sample is two pixels wide.
        var mask = Join(new byte[] {36}, Raw(MaskId), new byte[264], Number(0), Number(0),
            Number(1), Number(2), new byte[] {0, 8, 0, 50, 180});
        var record = Join(Number(mask.Length), mask, new byte[2]);
        return Join(presets, Raw("8BIMsamp"), Number(record.Length), record);
    }
}
