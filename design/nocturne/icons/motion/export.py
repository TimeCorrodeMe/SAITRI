"""Export transparent, editable SVGs and an offline preview. Python standard library."""
from pathlib import Path
import sys
from xml.etree import ElementTree as ET
from zipfile import ZIP_DEFLATED, ZipFile

from preview import ROOT, GROUPS, build, load_icons


def motion(parent, kind, start, end, delay):
    # One cycle follows the native 220 ms entry and 180 ms return with a viewing pause.
    times = [220, 660, 840 - 180 * delay]
    values = [end, end, start]
    if delay:
        times.insert(0, 220 * delay)
        values.insert(0, start)
        times.append(840)
        values.append(start)
    attributes = {
        "begin": "0s;glyph.mouseenter", "dur": "840ms", "calcMode": "spline",
        "keyTimes": "0;" + ";".join(f"{v / 840:.8g}" for v in times),
        "values": ";".join([start] + values),
        "keySplines": ";".join([".333333 0 .666667 1"] * len(times))
    }
    if kind == "opacity":
        ET.SubElement(parent, "animate", attributeName="opacity", **attributes)
        return parent
    wrapper = ET.SubElement(parent, "g", transform=f"{kind}({start})")
    ET.SubElement(wrapper, "animateTransform", attributeName="transform", type=kind, **attributes)
    return wrapper


def vector(markup, label, size, animated):
    svg = ET.Element("svg", xmlns="http://www.w3.org/2000/svg", id="glyph", width=str(size), height=str(size),
                     viewBox="0 0 24 24", color="#266668")
    ET.SubElement(svg, "title").text = label
    ET.SubElement(svg, "style").text = "@media(prefers-color-scheme:dark){svg{color:#C3ECEB}}"
    for path in ET.fromstring(markup):
        a = path.attrib
        origin = [0, 0, 0, 12, 12, 1, 1]
        parts = a.pop("data-move", "").split()
        origin[:len(parts)] = map(float, parts)
        x, y, angle, cx, cy, sx, sy = origin
        delay = float(a.pop("data-delay", 0))
        alpha = a.pop("data-alpha", "1 1").split()
        if size == 16 and "stroke-width" in a:
            a["stroke-width"] = f"{float(a['stroke-width'])*1.14:g}"
        if not animated and float(alpha[0]) == 0:
            continue
        parent = svg
        if animated and parts:
            if x or y:
                parent = motion(parent, "translate", "0 0", f"{x:g} {y:g}", delay)
            if angle or sx != 1 or sy != 1:
                parent = ET.SubElement(parent, "g", transform=f"translate({cx:g} {cy:g})")
                if angle:
                    parent = motion(parent, "rotate", "0", f"{angle:g}", delay)
                if sx != 1 or sy != 1:
                    parent = motion(parent, "scale", "1 1", f"{sx:g} {sy:g}", delay)
                parent = ET.SubElement(parent, "g", transform=f"translate({-cx:g} {-cy:g})")
        parent.append(path)
        if animated and alpha[0] != alpha[1]:
            motion(path, "opacity", *alpha, delay)
    return ET.tostring(svg,encoding="utf-8")


def export(folder):
    build(folder)
    icons = load_icons()
    labels = {name: label for group in GROUPS.values() for name, label in group.items()}
    with ZipFile(folder / "SAITRI-Nocturne-Icons.zip", "w", ZIP_DEFLATED) as kit:
        kit.write(folder / "Index.html", "Index.html")
        for file in ("Stroke.svg","Pen.svg","Orbit.svg","Actions.svg","Navigation.svg","Tools.svg","preview.py","export.py","README.md"):
            kit.write(ROOT / file, "source/" + file)
        for file in ("Build.jsx", "Export.jsx"):
            kit.write(ROOT / "workspace" / file, "source/workspace/" + file)
        for board in ("orbit","pen","stroke"):
            kit.write(ROOT / board / "Build.jsx", f"source/{board}/Build.jsx")
        for size in (16, 24):
            for key, markup in icons.items():
                for kind in ("still", "motion"):
                    kit.writestr(f"{kind}/{size}/{key}.svg", vector(markup, labels[key], size, kind=="motion"))
    print(f"{len(icons)} icons in two sizes, still and animated")


if __name__ == "__main__":
    export(Path(sys.argv[1]) if len(sys.argv)>1 else ROOT)
