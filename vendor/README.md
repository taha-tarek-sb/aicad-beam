# Third-party: dxf-takeoff (MIT)

We do not copy code. We take **dxf-takeoff** as a pinned dependency and call it from
`tools/takeoff_guarded.py`.

- Upstream: https://github.com/Shahnawaz75/dxf-takeoff
- Fork under this account: https://github.com/taha-tarek-sb/dxf-takeoff
- Version used and tested: 0.1.0, commit `234ee73ba20fda899ea85a590d8318249b8398b3`
- Licence: MIT (Copyright (c) 2026 Shahnawaz75) — see the upstream `LICENSE`. MIT is
  compatible with this project's MIT licence; the copyright notice stays with the upstream author.

## What we take from it

1. The measurement engine: true arc lengths (polyline bulges), block references expanded through
   any depth with rotation/mirroring/non-uniform scale, hatch boundary nesting (islands), spline
   flattening with a tolerance, and a report of entity types it could not measure.
2. The rules → BOQ shell: a TOML rules file with `item / quantity / unit / waste / rate / factor`
   and attribute filters (`where = { SIZE = "100" }`), producing Excel (with live formulas), CSV
   and JSON, plus a "not in the BOQ" list of everything it could not map.

## What we keep ours

The Arabic beam-schedule and reinforcement-callout reader, the per-drawing convention sidecar,
the bar bending schedule (cut lengths, shapes, weights), the shop drawing, and the AutoCAD .NET
layer. `aicad` stays the tool that knows about beams; dxf-takeoff is the ruler and the BOQ sheet.

## The one thing we add on top

`tools/dxf_units.py` works out the drawing unit from the drawing's own DIMENSION measurements
instead of trusting `$INSUNITS`, and `tools/takeoff_guarded.py` passes the verified unit to
dxf-takeoff. On the three office drawings the header claimed inches while the drawings are in
metres; trusting it made every length 39.4x too small.

## Install

```
pip install -r vendor/requirements-takeoff.txt
```
