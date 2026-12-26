#!/usr/bin/env python3
"""Builds the synthetic test drawings used to verify the reader without AutoCAD.

sample 1: beam_schedule_ar.dxf     - Arabic beam schedule as loose TEXT/MTEXT in model space
sample 2: beam_schedule_visual.dxf - same schedule inside a block, Arabic stored in visual
                                     (presentation-form, reversed) order like some CAD exports
sample 3: plan_beam_tags.dxf       - a plan with beam tags and no schedule (graceful failure case)
"""
import sys, os
import ezdxf
from ezdxf.enums import TextEntityAlignment

HEADERS = ["م", "الكمرة", "العرض", "العمق", "التسليح العلوي", "التسليح السفلي", "الكانات", "الطول"]
ROWS = [
    ["1", "B1", "25", "60", "2T16", "3T16", "T8@15", "600"],
    ["2", "B2", "25", "70", "2T16", "4T16", "T8@15", "650"],
    ["3", "B3", "30", "60", "2T18", "3T18", "T8@20", "600"],
    ["4", "B4", "25", "50", "2T14", "2T14", "T8@20", "450"],
    ["5", "B5", "30", "70", "3T16", "4T16", "T10@15", "700"],
    ["6", "B6", "25", "60", "2T16", "2T16", "T8@15", "500"],
]
COL_W = 800.0
ROW_H = 250.0
X0 = 1000.0
Y_HEADER = 4000.0
TEXT_H = 50.0


def visual(s: str) -> str:
    """Presentation forms in visual order - what some CAD/RTL stacks write into a DXF."""
    import arabic_reshaper
    from bidi.algorithm import get_display
    return get_display(arabic_reshaper.reshape(s))


def draw_schedule(layout, conv, y_header=Y_HEADER, x0=X0):
    for c, h in enumerate(HEADERS):
        layout.add_text(conv(h), height=TEXT_H + 10,
                        dxfattribs={"style": "Standard"}).set_placement((x0 + c * COL_W + 40, y_header + 60))
    y = y_header - ROW_H
    for row in ROWS:
        for c, cell in enumerate(row):
            layout.add_text(conv(cell), height=TEXT_H,
                            dxfattribs={"style": "Standard"}).set_placement((x0 + c * COL_W + 40, y + 60))
        y -= ROW_H
    # grid lines
    n_rows = len(ROWS) + 1
    top = y_header + 150
    bottom = y_header - len(ROWS) * ROW_H - 100
    for c in range(len(HEADERS) + 1):
        x = x0 + c * COL_W
        layout.add_line((x, bottom), (x, top), dxfattribs={"layer": "TABLE"})
    for r in range(n_rows + 1):
        y = top - r * ROW_H
        if r == 0:
            continue
        layout.add_line((x0, min(y, top)), (x0 + len(HEADERS) * COL_W, min(y, top)), dxfattribs={"layer": "TABLE"})
    return bottom


def sample_logical(path):
    doc = ezdxf.new("R2010", setup=True)
    doc.layers.add("TABLE", color=3)
    doc.layers.add("TEXT", color=7)
    msp = doc.modelspace()
    msp.add_text("لوحة كمرات الدور الأرضي", height=120).set_placement((1000, 5300))
    msp.add_mtext("جميع الأبعاد بالسنتيمتر ما لم يُذكر غير ذلك", dxfattribs={"char_height": 60}).set_location((1000, 5050))
    draw_schedule(msp, lambda s: s)
    # unrelated drawing content that must not be mistaken for the schedule
    msp.add_text("SCALE 1:50", height=80).set_placement((100, 200))
    msp.add_text("600", height=60).set_placement((12000, 9000))
    msp.add_line((100, 3000), (6000, 3000), dxfattribs={"layer": "WALLS"})
    doc.saveas(path)


def sample_visual_in_block(path):
    doc = ezdxf.new("R2010", setup=True)
    doc.layers.add("TABLE", color=3)
    blk = doc.blocks.new(name="BEAM_SCHEDULE")
    draw_schedule(blk, visual)
    msp = doc.modelspace()
    msp.add_blockref("BEAM_SCHEDULE", (1500, 800))
    msp.add_text(visual("جدول الكمرات"), height=100).set_placement((1500, 4600))
    doc.saveas(path)


def sample_plan(path):
    doc = ezdxf.new("R2010", setup=True)
    msp = doc.modelspace()
    msp.add_text("مسقط أفقي - كمرات الدور الأرضي", height=100).set_placement((0, 8000))
    for i, tag in enumerate(["B1 25x60", "B2 25x70", "B3 30x60"]):
        msp.add_text(tag, height=60).set_placement((1000 + i * 3000, 4000))
        msp.add_line((1000 + i * 3000, 3500), (3000 + i * 3000, 3500))
        msp.add_line((1000 + i * 3000, 4500), (3000 + i * 3000, 4500))
    doc.saveas(path)


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else "samples"
    os.makedirs(out, exist_ok=True)
    sample_logical(os.path.join(out, "beam_schedule_ar.dxf"))
    sample_visual_in_block(os.path.join(out, "beam_schedule_visual.dxf"))
    sample_plan(os.path.join(out, "plan_beam_tags.dxf"))
    print("samples written to", os.path.abspath(out))
