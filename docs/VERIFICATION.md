# Verification log — v0.1.0 (26 Dec 2026)

Environment: Linux container, .NET SDK 8.0.428, Python 3.10 + ezdxf 1.4.5, matplotlib 3.10.9.
No AutoCAD and no Windows in this environment.

## 1. Core logic — automated tests
`dotnet run --project tests/AiCad.Tests` → **PASS 55 / FAIL 0**

Covered: Arabic normalization (diacritics, alef/ya/ta-marbuta, presentation forms U+FE70–FEFF,
Arabic-Indic digits), reversed/visual-order header matching, bar notation (2T16, 3Ø16+1T12, 2ق16,
T8@15, Ø8@150, 8@20, bare T10), unit inference (cm/mm/m), header-row detection and column mapping,
6-beam table read, BBS maths against hand-computed values:
- top bar 2T16, span 6000 → cut 7280 mm, weight 2×7.28×1.580 = 23.0 kg
- stirrup T8@15, 250×600 → cut 1660 mm, 41 stirrups
- end-to-end: 6 beams → 18 BBS rows, 540.3 kg, 508 drawing entities
- first run returns `needs-convention` with the 5 questions and a provisional drawing;
  second run with the sidecar returns `ok`.

## 2. Drawing path — DXF in, shop drawing out
```
python3 tools/make_sample.py samples
python3 tools/dxf_probe.py samples/beam_schedule_ar.dxf /tmp/e1.json      # 60 texts, 17 lines
python3 tools/dxf_probe.py samples/beam_schedule_visual.dxf /tmp/e2.json  # 57 texts, inside a block
python3 tools/dxf_probe.py samples/plan_beam_tags.dxf /tmp/e3.json        # 4 texts (no schedule)
aicad analyze --entities /tmp/e1.json --settings /tmp/s1.json --out /tmp/r1.json
```
- e1 (logical Arabic): 6 beams, 18 BBS rows, 540.3 kg, 0 warnings.
- e2 (Arabic in presentation forms + visual order, schedule inside a block): 6 beams, 540.3 kg — same result.
- e3 (plan only, no schedule): status `error`, message "مفيش جدول كمرات مفهوم في الرسم" — graceful.
- `tools/render_shop.py` produced `out/shop_B1-B6.dxf` (508 entities) and a PNG that was inspected
  visually: sections at true size with bars and stirrups, RTL beam table and BBS table, readable headers.

## 3. AutoCAD layer — NOT executed
`src/AiCad.AutoCad` is written against the documented ObjectARX .NET API
(Transaction, DBText, MText, Table, BlockReference attributes, Polyline, DBText/Line/Circle creation,
DocumentLock, PromptKeywordOptions/PromptDoubleOptions/PromptPointOptions).
It has **not been compiled against acdbmgd.dll/acmgd.dll and has not run inside AutoCAD** —
neither exists in this environment. First real test must be on Taha's machine (or any machine with
AutoCAD 2021+), on a copy of a plan.

## 4. Known gaps
- DWG direct read is not implemented in the offline path; the documented route is
  `dwg2dxf` (LibreDWG) → `dxf_probe.py`. Inside AutoCAD, DWG is read natively by the adapter.
- Sample drawings are synthetic (built with ezdxf), not real office DWGs.
- Reinforcement is taken from the table only; "computed from loads" is phase 2.
- Arabic rendering inside AutoCAD depends on the text style's font; the sidecar setting
  `arabicText: visual` covers CAD stacks that do not apply bidi themselves.

## 5. Real office drawings (26 Dec 2026)

Three DWGs from the office (STR Shops & Cafeteria BLDG.2/3/4, AC1032) were converted with
LibreDWG 0.13.3 (`dwg2dxf`, built from source here) and read with ezdxf.

- No `ACAD_TABLE` in any of them: there is no beam-schedule table. Reinforcement is drawn as
  callouts on layers `Top STEEL` / `BOTT STEEL` / `ST-BEAMS`.
- Arabic text is written with the SHX font `xarb.shx` (style `MK`), so it reaches any reader
  (including the AutoCAD API) as Latin glyph codes.
- Callouts read: BLDG.2 327 callouts / 1,576 bars / 5,178 m ~ 7.1 t; BLDG.3 558 / 2,711 /
  8,908 m ~ 13.9 t; BLDG.4 79 / 411 / 1,004 m ~ 1.5 t (lengths from the nearest `G = 3.00 L` tag).
- Unit check (`tools/dxf_units.py`): all three are drawn in **metres** (891/1,010/228 dimensions,
  median 0.85/1.70/0.80 units, largest 18.5/38.0/24.0). BLDG.2's header agrees; BLDG.3 and
  BLDG.4 claim inches, so dxf-takeoff without the guard under-reports by 39.4x.
- With the guard: BLDG.2 70,504 m of lines / 139,394 m2, BLDG.3 131,747 m / 176,101 m2,
  BLDG.4 47,364 m / 139,900 m2. Areas are loop-chained regions, not rooms: filter per layer.
- A 3-line rules file on BLDG.2 produced a BOQ of 712,621.44 EGP (walls 5,527.5 m +5% x 120;
  hatch 326.3 m2 +10% x 45) and listed every layer/block it could not map.
