#!/usr/bin/env python3
"""Dumps the text and line geometry of a DXF (or a DWG converted with LibreDWG's dwg2dxf)
into the neutral entity JSON that AiCad.Core reads. This is the offline stand-in for the
AutoCAD adapter's reader: same data, no AutoCAD.

  python3 tools/dxf_probe.py drawing.dxf entities.json
  dwg2dxf -o drawing.dxf drawing.dwg && python3 tools/dxf_probe.py drawing.dxf entities.json
"""
import json, sys, os
import ezdxf
from ezdxf.math import Matrix44, Vec3


def collect(layout, matrix, texts, lines, depth=0):
    if depth > 3:
        return
    for e in layout:
        t = e.dxftype()
        if t == "TEXT":
            p = matrix.transform(Vec3(e.dxf.insert))
            texts.append({"text": e.dxf.text, "x": p.x, "y": p.y,
                          "h": e.dxf.height, "rot": e.dxf.rotation, "layer": e.dxf.layer, "type": "TEXT"})
        elif t == "MTEXT":
            p = matrix.transform(Vec3(e.dxf.insert))
            texts.append({"text": e.plain_text(), "x": p.x, "y": p.y,
                          "h": e.dxf.char_height, "rot": e.dxf.rotation, "layer": e.dxf.layer, "type": "MTEXT"})
        elif t == "LINE":
            a = matrix.transform(Vec3(e.dxf.start)); b = matrix.transform(Vec3(e.dxf.end))
            lines.append({"x1": a.x, "y1": a.y, "x2": b.x, "y2": b.y, "layer": e.dxf.layer})
        elif t == "LWPOLYLINE":
            pts = [matrix.transform(Vec3(p[0], p[1], 0)) for p in e.get_points()]
            for i in range(len(pts) - 1):
                lines.append({"x1": pts[i].x, "y1": pts[i].y, "x2": pts[i + 1].x, "y2": pts[i + 1].y, "layer": e.dxf.layer})
            if e.closed and len(pts) > 2:
                lines.append({"x1": pts[-1].x, "y1": pts[-1].y, "x2": pts[0].x, "y2": pts[0].y, "layer": e.dxf.layer})
        elif t == "INSERT":
            ins = e.dxf.insert
            m = Matrix44.chain(
                Matrix44.scale(e.dxf.xscale, e.dxf.yscale, 1.0),
                Matrix44.z_rotate(e.dxf.rotation),
                Matrix44.translate(ins.x, ins.y, 0.0),
            )
            sub = matrix @ m
            for a in e.attribs:
                if not a.dxf.text.strip():
                    continue
                p = sub.transform(Vec3(a.dxf.insert))
                texts.append({"text": a.dxf.text, "x": p.x, "y": p.y,
                              "h": a.dxf.height, "rot": 0.0, "layer": a.dxf.layer, "type": "ATTRIB"})
            try:
                collect(e.virtual_entities(), sub, texts, lines, depth + 1)
            except Exception:
                pass


def probe(path, out_path=None):
    doc = ezdxf.readfile(path)
    texts, lines = [], []
    identity = Matrix44()
    for layout in doc.layouts:
        collect(layout, identity, texts, lines)
    dump = {"file": os.path.basename(path), "units": int(doc.header.get("$INSUNITS", 4)),
            "texts": texts, "lines": lines}
    if out_path:
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(dump, f, ensure_ascii=False, indent=1)
    return dump


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print(__doc__); sys.exit(2)
    src = sys.argv[1]
    dst = sys.argv[2] if len(sys.argv) > 2 else None
    d = probe(src, dst)
    print(f"{src}: {len(d['texts'])} texts, {len(d['lines'])} lines" + (f" -> {dst}" if dst else ""))
