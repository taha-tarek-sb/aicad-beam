#!/usr/bin/env python3
"""Turns an aicad result JSON into (1) a real DXF shop drawing and (2) a PNG preview.

The DXF is what a user opens in AutoCAD; the PNG is only for review (Arabic is reshaped
and bidi-ordered for the preview because matplotlib does no shaping of its own).

  python3 tools/render_shop.py result.json out/shop
"""
import json, sys, os
import ezdxf
from ezdxf.enums import TextEntityAlignment


def to_dxf(result, path):
    doc = ezdxf.new("R2010", setup=True)
    doc.layers.add("AICAD", color=7)
    try:
        doc.styles.add("AICAD_ARABIC", font="arial.ttf")
    except Exception:
        pass
    msp = doc.modelspace()
    style = "AICAD_ARABIC" if "AICAD_ARABIC" in doc.styles else "Standard"
    for e in result["drawing"]["entities"]:
        k = e["kind"]
        if k == "line":
            msp.add_line((e["x1"], e["y1"]), (e["x2"], e["y2"]), dxfattribs={"layer": "AICAD"})
        elif k == "polyline":
            pts = [(p[0], p[1]) for p in e["points"]]
            if len(pts) >= 2:
                msp.add_lwpolyline(pts, dxfattribs={"layer": "AICAD"})
        elif k == "circle":
            msp.add_circle((e["x"], e["y"]), e["r"], dxfattribs={"layer": "AICAD"})
        elif k == "text":
            align = {"center": TextEntityAlignment.CENTER, "right": TextEntityAlignment.RIGHT}.get(e.get("align"), TextEntityAlignment.LEFT)
            msp.add_text(e["text"], height=e.get("height", 25),
                         dxfattribs={"layer": "AICAD", "style": style}).set_placement((e["x"], e["y"]), align=align)
    doc.saveas(path)
    return len(result["drawing"]["entities"])


def to_png(result, path, dpi=170):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    import arabic_reshaper
    from bidi.algorithm import get_display

    def shape(s):
        if not s:
            return s
        try:
            return get_display(arabic_reshaper.reshape(s))
        except Exception:
            return s

    x0, y0, x1, y1 = result["drawing"]["bounds"]
    w, h = max(x1 - x0, 1), max(y1 - y0, 1)
    fig_w = 16.0
    fig_h = fig_w * h / w
    fig = plt.figure(figsize=(fig_w, min(fig_h, 22)), dpi=dpi)
    ax = fig.add_axes([0.01, 0.01, 0.98, 0.98])
    ax.set_xlim(x0, x1); ax.set_ylim(y0, y1)
    ax.set_aspect("equal"); ax.axis("off")
    pt_per_unit = (fig.get_size_inches()[1] * 72.0) / h

    for e in result["drawing"]["entities"]:
        k = e["kind"]
        if k == "line":
            ax.plot([e["x1"], e["x2"]], [e["y1"], e["y2"]], color="black", lw=0.8)
        elif k == "polyline":
            pts = [(p[0], p[1]) for p in e["points"]]
            ax.plot([p[0] for p in pts], [p[1] for p in pts], color="black", lw=0.9)
        elif k == "circle":
            ax.add_patch(plt.Circle((e["x"], e["y"]), e["r"], fill=False, color="black", lw=0.8))
        elif k == "text":
            size = max(3.0, e.get("height", 25) * pt_per_unit)
            ha = {"center": "center", "right": "right"}.get(e.get("align"), "left")
            ax.text(e["x"], e["y"], shape(e["text"]), fontsize=size, ha=ha, va="baseline", color="black")
    fig.savefig(path, dpi=dpi, facecolor="white")
    plt.close(fig)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print(__doc__); sys.exit(2)
    with open(sys.argv[1], encoding="utf-8") as f:
        res = json.load(f)
    prefix = sys.argv[2]
    os.makedirs(os.path.dirname(prefix) or ".", exist_ok=True)
    n = to_dxf(res, prefix + ".dxf")
    to_png(res, prefix + ".png")
    print(f"{n} entities -> {prefix}.dxf and {prefix}.png")
