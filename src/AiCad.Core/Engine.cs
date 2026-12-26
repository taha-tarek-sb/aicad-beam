using System;
using System.Collections.Generic;
using System.Globalization;

namespace AiCad.Core
{
    /// <summary>Bar bending schedule maths for one beam: cut lengths, stirrup shape and counts,
    /// steel weights. Egyptian practice defaults (cover 25 mm, 40d anchorage, d^2/162 kg/m).</summary>
    public static class BarEngine
    {
        public const string ShapeStraightCode = "S1";
        public const string ShapeStraightName = "سيخ مستقيم";
        public const string ShapeStirrupCode = "S2";
        public const string ShapeStirrupName = "كانة مقفولة بخطافين ١٣٥°";

        public static double Round5(double v) { return Math.Round(v / 5.0) * 5.0; }

        public static double UnitWeightKgPerM(double diaMm) { return diaMm * diaMm / 162.0; }

        public static List<BbsRow> Build(BeamRow b, Convention c)
        {
            var rows = new List<BbsRow>();
            double span = b.SpanMm;
            foreach (var g in b.Top) rows.Add(MainBar(b, g, "علوي", span, c));
            foreach (var g in b.Bottom) rows.Add(MainBar(b, g, "سفلي", span, c));
            rows.Add(Stirrup(b, span, c));
            return rows;
        }

        public static BbsRow MainBar(BeamRow b, BarGroup g, string position, double spanMm, Convention c)
        {
            double anchorage = c.AnchorageFactor * g.DiaMm;
            double cut = Round5(spanMm + 2.0 * anchorage);
            double totalM = cut / 1000.0 * g.Count;
            return new BbsRow
            {
                Beam = b.Mark,
                Position = position,
                ShapeCode = ShapeStraightCode,
                ShapeName = ShapeStraightName,
                Count = g.Count,
                DiaMm = g.DiaMm,
                CutLengthMm = cut,
                TotalLengthM = totalM,
                WeightKg = UnitWeightKgPerM(g.DiaMm) * totalM,
                Member = b.Mark + " " + position + " " + g.ToString()
            };
        }

        public static BbsRow Stirrup(BeamRow b, double spanMm, Convention c)
        {
            double dia = b.Stirrup.DiaMm;
            double spacing = b.Stirrup.SpacingMm > 0 ? b.Stirrup.SpacingMm : 150;
            double innerW = Math.Max(50, b.WidthMm - 2 * c.CoverMm);
            double innerH = Math.Max(50, b.DepthMm - 2 * c.CoverMm);
            double hooks = 2.0 * Math.Max(10.0 * dia, 75.0);
            double cut = Round5(2.0 * (innerW + innerH) + hooks);
            int count = (int)Math.Ceiling(Math.Max(0, spanMm - 2 * c.EndCoverMm) / spacing) + 1;
            double totalM = cut / 1000.0 * count;
            return new BbsRow
            {
                Beam = b.Mark,
                Position = "كانة",
                ShapeCode = ShapeStirrupCode,
                ShapeName = ShapeStirrupName,
                Count = count,
                DiaMm = dia,
                CutLengthMm = cut,
                TotalLengthM = totalM,
                WeightKg = UnitWeightKgPerM(dia) * totalM,
                Member = b.Mark + " كانة T" + Format.Dia(dia) + "@" + Format.Num(spacing / 10.0)
            };
        }
    }

    /// <summary>Builds a neutral drawing model (lines, polylines, circles, texts) that both the
    /// AutoCAD adapter and the offline DXF renderer turn into real entities.</summary>
    public static class ShopDrawingBuilder
    {
        private const int Cols = 4;

        public static void Build(AnalysisResult res, Convention c)
        {
            var ents = res.Drawing;
            ents.Clear();
            double y = 0; // built downwards from the top of the sheet

            // 1) title block
            AddText(ents, c, "شوب دروينج كمرات — AiCad Beam Agent", 300, y - 110, 130, "left");
            AddText(ents, c, "ملف: " + res.File + "  ·  كمرات: " + res.Beams.Count + "  ·  وزن الحديد: " + Format.Kg(res.TotalWeightKg) + " كجم", 300, y - 300, 65, "left");
            AddText(ents, c, "MIT — مفتوح المصدر — كل الأرقام محسوبة من جدول الكمرات المقروء من اللوحة", 300, y - 430, 55, "left");
            y -= 700;

            // 2) sections, 4 per row, RTL order
            double maxDepth = 0, maxWidth = 0;
            foreach (var b in res.Beams) { maxDepth = Math.Max(maxDepth, b.DepthMm); maxWidth = Math.Max(maxWidth, b.WidthMm); }
            double slotW = maxWidth + 1000;
            double slotH = maxDepth + 800;
            int n = res.Beams.Count;
            int rowCount = (int)Math.Ceiling(n / (double)Cols);
            for (int i = 0; i < n; i++)
            {
                int col = i % Cols;
                int row = i / Cols;
                double ox = 300 + (Cols - 1 - col) * slotW;   // first beam on the right
                double oy = y - row * slotH - maxDepth - 350;
                DrawSection(ents, c, res.Beams[i], ox, oy);
            }
            y -= rowCount * slotH + 200;

            // 3) beam table
            var beamHeaders = new[] { "م", "الكمرة", "العرض×العمق (سم)", "التسليح العلوي", "التسليح السفلي", "الكانات", "البحر (سم)", "عدد الكانات", "وزن الحديد (كجم)" };
            var beamWidths = new[] { 120.0, 260.0, 560.0, 620.0, 620.0, 320.0, 340.0, 400.0, 640.0 };
            var beamRows = new List<string[]>();
            foreach (var b in res.Beams)
            {
                double w = 0;
                int stirrups = 0;
                foreach (var r in res.Bbs)
                {
                    if (r.Beam != b.Mark) continue;
                    w += r.WeightKg;
                    if (r.Position == "كانة") stirrups = r.Count;
                }
                beamRows.Add(new[]
                {
                    b.Index.ToString(CultureInfo.InvariantCulture), b.Mark,
                    Format.Num(b.WidthMm / 10.0) + "×" + Format.Num(b.DepthMm / 10.0),
                    JoinBars(b.Top), JoinBars(b.Bottom), b.Stirrup.ToString(),
                    Format.Num(b.SpanMm / 10.0), stirrups.ToString(CultureInfo.InvariantCulture), Format.Kg(w)
                });
            }
            y -= Table(ents, c, "جدول الكمرات المقروء من اللوحة", beamHeaders, beamWidths, beamRows, y, 130, 190, 55);
            y -= 450;

            // 4) bar bending schedule
            var bbsHeaders = new[] { "الكمرة", "الموقع", "شكل السيخ", "القطر", "العدد", "طول القص (مم)", "الطول الكلي (م)", "الوزن (كجم)" };
            var bbsWidths = new[] { 260.0, 240.0, 900.0, 200.0, 200.0, 450.0, 520.0, 400.0 };
            var bbsRows = new List<string[]>();
            foreach (var r in res.Bbs)
            {
                bbsRows.Add(new[]
                {
                    r.Beam, r.Position, r.ShapeCode + " " + r.ShapeName, "T" + Format.Dia(r.DiaMm),
                    r.Count.ToString(CultureInfo.InvariantCulture), Format.Num(r.CutLengthMm),
                    Format.Kg(r.TotalLengthM), Format.Kg(r.WeightKg)
                });
            }
            y -= Table(ents, c, "جدول تسليح الكمرات (BBS)", bbsHeaders, bbsWidths, bbsRows, y, 130, 190, 55);

            // bounds
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var e in ents)
            {
                var pts = new List<double[]>();
                if (e.Kind == "line") { pts.Add(new[] { e.X1, e.Y1 }); pts.Add(new[] { e.X2, e.Y2 }); }
                else if (e.Kind == "polyline") { pts.AddRange(e.Points); }
                else if (e.Kind == "circle") { pts.Add(new[] { e.X1 - e.Radius, e.Y1 - e.Radius }); pts.Add(new[] { e.X1 + e.Radius, e.Y1 + e.Radius }); }
                else { pts.Add(new[] { e.X1, e.Y1 }); pts.Add(new[] { e.X1 + (e.Text != null ? e.Text.Length : 1) * e.Height * 0.6, e.Y1 + e.Height }); }
                foreach (var p in pts)
                {
                    if (p[0] < minX) minX = p[0];
                    if (p[0] > maxX) maxX = p[0];
                    if (p[1] < minY) minY = p[1];
                    if (p[1] > maxY) maxY = p[1];
                }
            }
            if (minX == double.MaxValue) { minX = 0; minY = 0; maxX = 100; maxY = 100; }
            res.Bounds = new[] { minX, minY, maxX, maxY };
        }

        private static string JoinBars(List<BarGroup> groups)
        {
            if (groups == null || groups.Count == 0) return "-";
            var parts = new List<string>();
            foreach (var g in groups) parts.Add(g.ToString());
            return string.Join(" + ", parts.ToArray());
        }

        private static void DrawSection(List<DrawEnt> ents, Convention c, BeamRow b, double ox, double oy)
        {
            double w = b.WidthMm, h = b.DepthMm;
            AddPoly(ents, new[] { new[] { ox, oy }, new[] { ox + w, oy }, new[] { ox + w, oy + h }, new[] { ox, oy + h } }, true);
            double cv = c.CoverMm;
            AddPoly(ents, new[]
            {
                new[] { ox + cv, oy + cv }, new[] { ox + w - cv, oy + cv },
                new[] { ox + w - cv, oy + h - cv }, new[] { ox + cv, oy + h - cv }
            }, true);

            DrawBarRow(ents, b.Top, ox + cv + b.Top[0].DiaMm / 2, ox + w - cv - b.Top[0].DiaMm / 2, oy + h - cv - b.Top[0].DiaMm / 2);
            DrawBarRow(ents, b.Bottom, ox + cv + b.Bottom[0].DiaMm / 2, ox + w - cv - b.Bottom[0].DiaMm / 2, oy + cv + b.Bottom[0].DiaMm / 2);

            AddText(ents, c, b.Mark + "  " + Format.Num(w / 10.0) + "×" + Format.Num(h / 10.0), ox + w / 2, oy + h + 260, 70, "center");
            AddText(ents, c, JoinBars(b.Top), ox + w / 2, oy + h + 140, 60, "center");
            AddText(ents, c, JoinBars(b.Bottom), ox + w / 2, oy - 150, 60, "center");
            AddText(ents, c, b.Stirrup.ToString(), ox + w + 130, oy + h / 2 + 60, 55, "left");
            AddText(ents, c, "بحر " + Format.Num(b.SpanMm / 10.0) + " سم", ox + w + 130, oy + h / 2 - 60, 50, "left");
        }

        private static void DrawBarRow(List<DrawEnt> ents, List<BarGroup> groups, double x1, double x2, double y)
        {
            int total = 0;
            foreach (var g in groups) total += g.Count;
            if (total <= 0) return;
            double step = total > 1 ? (x2 - x1) / (total - 1) : 0;
            int idx = 0;
            foreach (var g in groups)
            {
                for (int i = 0; i < g.Count; i++)
                {
                    double x = total > 1 ? x1 + idx * step : (x1 + x2) / 2;
                    ents.Add(new DrawEnt { Kind = "circle", X1 = x, Y1 = y, Radius = g.DiaMm / 2.0 });
                    idx++;
                }
            }
        }

        /// <summary>Draws a table with the first logical column at the right (RTL reading order).</summary>
        private static double Table(List<DrawEnt> ents, Convention c, string title, string[] headers, double[] widths,
            List<string[]> rows, double y0, double rowH, double headerH, double textH)
        {
            double y = y0;
            AddText(ents, c, title, 300, y - 80, 70, "left");
            y -= 220;

            double x = 300;
            for (int i = 0; i < headers.Length; i++)
            {
                int col = headers.Length - 1 - i;   // right-to-left column order
                AddPoly(ents, new[]
                {
                    new[] { x, y }, new[] { x + widths[col], y },
                    new[] { x + widths[col], y - headerH }, new[] { x, y - headerH }
                }, true);
                AddText(ents, c, headers[col], x + widths[col] / 2, y - headerH + (headerH - textH) / 2, textH, "center");
                x += widths[col];
            }
            y -= headerH;

            foreach (var row in rows)
            {
                x = 300;
                for (int i = 0; i < headers.Length; i++)
                {
                    int col = headers.Length - 1 - i;
                    AddPoly(ents, new[]
                    {
                        new[] { x, y }, new[] { x + widths[col], y },
                        new[] { x + widths[col], y - rowH }, new[] { x, y - rowH }
                    }, true);
                    string cell = col < row.Length ? row[col] : "";
                    AddText(ents, c, cell, x + widths[col] / 2, y - rowH + (rowH - textH) / 2, textH, "center");
                    x += widths[col];
                }
                y -= rowH;
            }
            return y0 - y;
        }

        private static void AddText(List<DrawEnt> ents, Convention c, string text, double x, double y, double height, string align)
        {
            string t = text ?? "";
            if (string.Equals(c.ArabicText, "visual", StringComparison.OrdinalIgnoreCase)) t = Arabic.ToVisual(t);
            ents.Add(new DrawEnt { Kind = "text", X1 = x, Y1 = y, Text = t, Height = height, Align = align });
        }

        private static void AddPoly(List<DrawEnt> ents, double[][] pts, bool closed)
        {
            var e = new DrawEnt { Kind = "polyline" };
            foreach (var p in pts) e.Points.Add(p);
            if (closed) e.Points.Add(pts[0]);
            ents.Add(e);
        }
    }

    public static class Analyzer
    {
        public static AnalysisResult Run(EntityDump dump, Convention conv, string settingsPath, bool settingsExisted)
        {
            var res = new AnalysisResult
            {
                File = dump != null ? dump.File : "",
                SettingsPath = settingsPath ?? "",
                TextCount = dump != null ? dump.Texts.Count : 0,
                LineCount = dump != null ? dump.Lines.Count : 0
            };
            if (!settingsExisted)
            {
                res.Status = "needs-convention";
                res.PendingQuestions = Convention.FirstRunQuestions();
            }
            if (dump == null)
            {
                res.Status = "error";
                res.Warnings.Add("مفيش بيانات رسم (entity dump)");
                return res;
            }
            var table = ScheduleReader.Detect(dump.Texts, res.Log);
            if (table == null)
            {
                var callouts = CalloutReader.Scan(dump);
                if (callouts.Count > 0)
                {
                    res.Status = "no-schedule";
                    res.Warnings.Add("مفيش جدول كمرات بصف عنوان في الرسم، لكن فيه تسليح مرسوم كاستدعاءات على الكمرات: "
                                     + CalloutReader.Summarize(callouts));
                    res.Warnings.Add("المسار المطلوب للوحة زي دي: قراءة الاستدعاءات وربطها بالكمرة بالجغرافيا (مرحلة تانية).");
                    res.Log.Add("callouts=" + callouts.Count);
                }
                else
                {
                    res.Status = "error";
                    res.Warnings.Add("مفيش جدول كمرات مفهوم في الرسم — محتاج صف عنوان فيه كلمة كمرة + عرض + عمق + تسليح.");
                }
                return res;
            }
            res.Beams = ScheduleReader.Read(table, conv, res.Log, res.Warnings);
            if (res.Beams.Count == 0)
            {
                res.Status = "error";
                res.Warnings.Add("الجدول اتلقى لكن مفيش صف كمرة كامل فيه.");
                return res;
            }
            foreach (var b in res.Beams)
            {
                res.Bbs.AddRange(BarEngine.Build(b, conv));
                foreach (var w in b.Warnings) res.Warnings.Add(b.Mark + ": " + w);
            }
            foreach (var r in res.Bbs)
            {
                res.TotalWeightKg += r.WeightKg;
                res.TotalSteelLengthM += r.TotalLengthM;
                res.TotalBarPieces += r.Count;
            }
            ShopDrawingBuilder.Build(res, conv);
            return res;
        }
    }
}
