#!/usr/bin/env python3
"""Run dxf-takeoff with the drawing unit verified first, instead of trusting $INSUNITS.

dxf-takeoff (vendored, MIT) measures the DXF correctly but takes the drawing unit from the
$INSUNITS header. On the office drawings that header is wrong, which scales every length by
the wrong factor. This wrapper infers the unit from the sheet frame and text height, passes
it to dxf-takeoff explicitly, and says so loudly when the header disagrees.

  python3 tools/takeoff_guarded.py drawing.dxf --out-units m [dxf-takeoff options...]
"""
from __future__ import annotations

import subprocess
import sys

from dxf_units import infer


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    path = argv[1]
    rest = argv[2:]
    info = infer(path)
    if not info["confident"]:
        print(f"[!] مقدرتش أحدد وحدة الرسم بثقة: {info['note'] or 'سبب غير معروف'}", file=sys.stderr)
        if info["header_unit"]:
            print(f"    هستخدم الهيدر ({info['header_unit']}) وده غير موثوق — راجع الأرقام.", file=sys.stderr)
            unit = info["header_unit"]
        else:
            print("    مفيش وحدة معروفة — لازم --units صريح.", file=sys.stderr)
            return 3
    else:
        unit = info["unit"]
        if info["header_unit"] and info["header_unit"] != unit:
            print(f"[!] الهيدر بيقول {info['header_unit']} والرسم فعليًا بالـ{unit} — هستخدم {unit}.",
                  file=sys.stderr)
        else:
            print(f"[ok] الوحدة متأكدة من الورقة: {unit}", file=sys.stderr)
    cmd = [sys.executable, "-m", "dxf_takeoff", path, "--units", unit] + rest
    return subprocess.call(cmd)


if __name__ == "__main__":
    sys.exit(main(sys.argv))
