#!/usr/bin/env python3
"""First step of the per-beam map: group the drawn reinforcement bars into beams.

On the office drawings the bars are LWPOLYLINEs on the layers `Top STEEL` / `BOTT STEEL`
and each bar is annotated by a callout text like `6 è 16 \\ L`. This tool:

  1. takes every bar polyline on those layers (start-to-end direction and length);
  2. groups bars that lie close together and point the same way -> one group = one beam;
  3. attaches every callout to the nearest group of bars;
  4. prints one row per group with positional marks (BEAM-01, BEAM-02, ...).

The beam *names* on the drawings are written in the Arabic SHX font (`xarb.shx`), so until
that glyph table is available the marks are positional, not the drawing's own marks. The
grouping parameters (--eps, --angle) are NOT yet validated against a human beam count.

  python3 tools/beam_map.py drawing.dxf --eps 6 --angle 20 --csv out.csv
"""
from __future__ import annotations

import argparse
import csv
import math
import re
import sys
from collections import defaultdict

import ezdxf

BAR_RE = re.compile(r"(\d{1,2})\s*[\u00E8\u00E9\u00CA\u00CB\u00D8\u00F8Tt]\s*(\d{1,2})")
BAR_LAYERS = ("Top STEEL", "BOTT STEEL")


def bars(doc):
    out = []
    for layout in doc.layouts:
        for e in layout.query("LWPOLYLINE"):
            if e.dxf.layer not in BAR_LAYERS:
                continue
            pts = [(p[0], p[1]) for p in e.get_points()]
            if len(pts) < 2:
                continue
            x0, y0 = pts[0]
            x1, y1 = pts[-1]
            length = math.dist((x0, y0), (x1, y1))
            if length < 0.3:
                continue
            angle = math.degrees(math.atan2(y1 - y0, x1 - x0)) % 180.0
            out.append({"mx": (x0 + x1) / 2, "my": (y0 + y1) / 2, "angle": angle,
                        "length": length, "layer": e.dxf.layer})
    return out


def callouts(doc):
    out = []
    for layout in doc.layouts:
        for e in layout.query("TEXT MTEXT"):
            text = e.dxf.text if e.dxftype() == "TEXT" else e.plain_text()
            m = BAR_RE.search(text or "")
            if not m:
                continue
            count, dia = int(m.group(1)), int(m.group(2))
            if not (1 <= count <= 30 and 6 <= dia <= 40):
                continue
            p = e.dxf.insert
            out.append({"x": p.x, "y": p.y, "count": count, "dia": dia,
                        "layer": e.dxf.layer, "text": text.strip()})
    return out


def group_bars(items, eps, angle_tol):
    parent = list(range(len(items)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    def union(a, b):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[rb] = ra

    for i in range(len(items)):
        for j in range(i + 1, len(items)):
            d = math.dist((items[i]["mx"], items[i]["my"]), (items[j]["mx"], items[j]["my"]))
            da = abs(items[i]["angle"] - items[j]["angle"])
            da = min(da, 180.0 - da)
            if d <= eps and da <= angle_tol:
                union(i, j)
    groups = defaultdict(list)
    for i in range(len(items)):
        groups[find(i)].append(items[i])
    return list(groups.values())


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("dxf")
    ap.add_argument("--eps", type=float, default=6.0)
    ap.add_argument("--angle", type=float, default=20.0)
    ap.add_argument("--attach", type=float, default=3.0, help="max distance from a callout to a bar")
    ap.add_argument("--csv", default=None)
    a = ap.parse_args(argv[1:])

    doc = ezdxf.readfile(a.dxf)
    bs = bars(doc)
    cs = callouts(doc)
    if not bs:
        print("مفيش بولي لاينات تسليح على Top STEEL / BOTT STEEL", file=sys.stderr)
        return 1

    groups = group_bars(bs, a.eps, a.angle)
    groups.sort(key=lambda g: (-len(g), -max(b["length"] for b in g)))

    owner = {}
    for ci, c in enumerate(cs):
        best, gi = 1e9, None
        for idx, g in enumerate(groups, 1):
            d = min(math.dist((c["x"], c["y"]), (b["mx"], b["my"])) for b in g)
            if d < best:
                best, gi = d, idx
        if gi is not None and best <= a.attach:
            owner[ci] = gi

    per_group = defaultdict(list)
    for ci, gi in owner.items():
        per_group[gi].append(cs[ci])

    print(f"{a.dxf}: {len(bs)} bar polylines -> {len(groups)} beam groups, {len(cs)} callouts "
          f"({len(owner)} attached)")
    print(f"{'beam':8s} {'bars':>4s} {'calls':>5s}  reinforcement")
    out_rows = []
    for idx, g in enumerate(groups, 1):
        cals = per_group.get(idx, [])
        desc = " + ".join(f"{c['count']}T{c['dia']}" for c in cals)
        print(f"BEAM-{idx:02d} {len(g):4d} {len(cals):5d}  {desc}")
        out_rows.append({"beam": f"BEAM-{idx:02d}", "bars": len(g), "callouts": len(cals),
                         "reinforcement": desc, "angle_deg": round(g[0]["angle"], 1),
                         "bar_len_min": round(min(b["length"] for b in g), 2),
                         "bar_len_max": round(max(b["length"] for b in g), 2),
                         "layer": g[0]["layer"]})
    if a.csv:
        with open(a.csv, "w", newline="", encoding="utf-8") as fh:
            w = csv.DictWriter(fh, fieldnames=list(out_rows[0].keys()))
            w.writeheader()
            w.writerows(out_rows)
        print(f"-> {a.csv}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
