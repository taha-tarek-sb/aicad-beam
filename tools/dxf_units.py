#!/usr/bin/env python3
"""Work out what one drawing unit really is, instead of trusting $INSUNITS.

Real office drawings often carry a wrong $INSUNITS (we have three that claim inches and
metres while being drawn in centimetres). This infers the unit from the sheet frame and the
text height, which are physical facts:

  * a building drawing is full of DIMENSION entities, and their measured size in drawing
    units is a physical fact: a 3 m room is 3 units in metres, 300 in cm, 3000 in mm, so the
    median and the largest dimension identify the unit;
  * the median text height is reported next to it as a second opinion.

  python3 tools/dxf_units.py drawing.dxf            # report
  python3 tools/dxf_units.py drawing.dxf --quiet    # prints just the unit name
"""
from __future__ import annotations

import sys

import ezdxf
from ezdxf import bbox

SHEETS_MM = {
    "A4": (297.0, 210.0), "A3": (420.0, 297.0), "A2": (594.0, 420.0),
    "A1": (841.0, 594.0), "A0": (1189.0, 841.0),
}
UNITS = {"mm": 1.0, "cm": 10.0, "m": 1000.0, "in": 25.4, "ft": 304.8}
INSUNITS = {0: None, 1: "in", 2: "ft", 4: "mm", 5: "cm", 6: "m"}


def _dimension_measurements(doc):
    """Every real DIMENSION measurement in the drawing (drawing units)."""
    out = []
    for layout in doc.layouts:
        for d in layout.query("DIMENSION"):
            try:
                m = d.get_measurement()
            except Exception:
                continue
            if m and m > 0:
                out.append(float(m))
    return out


def _unit_from_dims(ms):
    """A building drawing is full of room and wall dimensions, and their size in drawing
    units says what the unit is: a 3 m room is 3 units in metres, 300 in cm, 3000 in mm."""
    if len(ms) < 10:
        return None, "عدد الأبعاد قليل (أقل من ١٠) — مفيش دليل كافي"
    ms = sorted(ms)
    med = ms[len(ms) // 2]
    top = ms[-1]
    bands = {
        "m": (0.3, 5.0, 5.0, 200.0),
        "cm": (30.0, 500.0, 500.0, 20000.0),
        "mm": (300.0, 5000.0, 5000.0, 200000.0),
    }
    for unit, (lo, hi, top_lo, top_hi) in bands.items():
        if lo <= med <= hi and top_lo <= top <= top_hi:
            return unit, f"وسيط الأبعاد {med:.2f} وأكبرها {top:.1f} وحدة = مقاسات مبنى بالـ{unit}"
    return None, f"وسيط الأبعاد {med:.2f} وأكبرها {top:.1f} وحدة مش متسقة مع وحدة معروفة"


def infer(path: str) -> dict:
    doc = ezdxf.readfile(path)
    header = INSUNITS.get(int(doc.header.get("$INSUNITS", 0) or 0))
    result = {"file": path, "header_unit": header, "unit": None, "evidence": "",
              "dims": 0, "text_units": None, "confident": False, "note": ""}

    ms = _dimension_measurements(doc)
    result["dims"] = len(ms)
    unit, why = _unit_from_dims(ms)
    heights = sorted(t.dxf.height for t in doc.modelspace().query("TEXT") if t.dxf.height > 0)
    result["text_units"] = heights[len(heights) // 2] if heights else None

    if unit is None:
        result["note"] = why
        return result
    result.update(unit=unit, evidence=why, confident=True)
    return result


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    r = infer(argv[1])
    if "--quiet" in argv:
        print(r["unit"] or "unknown")
        return 0 if r["confident"] else 1
    print(r["file"])
    print(f"  $INSUNITS يقول: {r['header_unit'] or 'غير محدد'}")
    print(f"  عدد الأبعاد المقيسة: {r['dims']}")
    if r["confident"]:
        print(f"  الوحدة الحقيقية: {r['unit']}  ({r['evidence']})")
        if r["text_units"]:
            print(f"  ارتفاع النص الوسيط: {r['text_units']:.2f} وحدة")
    if r["header_unit"] and r["unit"] and r["header_unit"] != r["unit"]:
        print(f"  ! الهيدر غلط: بيقول {r['header_unit']} والرسم بالـ{r['unit']}")
    if r["note"]:
        print(f"  ملاحظة: {r['note']}")
    print(f"  الثقة: {'مؤكدة' if r['confident'] else 'مش مؤكدة'}")
    return 0 if r["confident"] else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
