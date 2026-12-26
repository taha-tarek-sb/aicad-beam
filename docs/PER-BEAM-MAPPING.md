# Per-beam mapping — what the real drawings look like (26 Dec 2026)

Goal: turn per-sheet reinforcement callouts into a **per-beam** schedule (bars per beam mark).
This note records what the three office drawings actually contain, so the work starts from facts.

## What is in the drawings

| layer | entities (BLDG.4) |
|---|---|
| `ST-BEAMS` | 10 INSERT, 19 LWPOLYLINE, 54 LINE, 68 ARC, 180 TEXT, 2 MLINE |
| `Top STEEL` | 26 LWPOLYLINE, 52 TEXT, 2 HATCH, 2 LINE, 2 DIMENSION |
| `BOTT STEEL` | 31 LWPOLYLINE, 14 TEXT, 48 HATCH, 2 CIRCLE, 3 DIMENSION |

- Bars are drawn as **polylines and hatched shapes**, annotated by a text callout such as
  `6 è 16 \ L` (six bars of diameter 16) with a separate `G = 3.00 L` length tag nearby.
- There is **no beam schedule table** and no `ACAD_TABLE`; beam marks are written in the
  Arabic SHX font (`xarb.shx`), so they are Latin glyph codes to any reader.

## The dead end we already ruled out

Taking the closed polylines on `ST-BEAMS` as beam outlines does not work: BLDG.4 has only 11
closed polylines there, and they are 67–188 units across (3–190 m) — they are zones/regions,
not beams. All 73 callouts land inside one of them (57 in a single box), so grouping by box
produces one "beam" with 57 callouts.

## The next concrete step

1. Build beam centrelines from the `ST-BEAMS` geometry (LINE + MLINE + the polylines, chained
   into runs; `ezdxf.geometry.chain_loops` / `dxf-takeoff`'s chaining already does this).
2. Assign each bar polyline on `Top STEEL` / `BOTT STEEL` to the nearest centreline (distance
   from the bar's midpoint to the beam axis, within the beam width).
3. Attach each callout text to the bar polyline whose midpoint is nearest to the text insert.
4. Read the beam mark from the Arabic label once the `xarb.shx` glyph table is available
   (one file from the user's AutoCAD `Fonts` folder).

Until step 4 lands, a per-beam table can be produced with positional marks (`BEAM-01`,
`BEAM-02`, …) plus the sheet coordinates, which is still usable for checking quantities.

## Prototype (26 Dec 2026)

`tools/beam_map.py` does steps 1–3 above without the beam names: it groups bar polylines on
`Top STEEL` / `BOTT STEEL` by midpoint distance and direction, attaches each callout to the
nearest group, and writes one row per group (`--csv`).

First run with `--eps 6 --angle 20`:

| drawing | bar polylines | groups | callouts attached |
|---|---|---|---|
| BLDG.2 | 253 | 47 | 257 / 323 |
| BLDG.3 | 488 | 312 | 398 / 552 |
| BLDG.4 | 57 | 32 | 39 / 73 |

BLDG.3 fragmenting into 312 groups shows the parameters are not calibrated yet: the grouping
must be tuned against a beam count a surveyor confirms on one drawing, then applied to the rest.
