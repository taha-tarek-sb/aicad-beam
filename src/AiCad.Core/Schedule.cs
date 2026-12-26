using System;
using System.Collections.Generic;
using System.Linq;

namespace AiCad.Core
{
    /// <summary>Finds the beam schedule inside a drawing by clustering positioned TEXT/MTEXT/TABLE
    /// cells into rows, locating the header row from Arabic keywords, and mapping each column.</summary>
    public static class ScheduleReader
    {
        public static string RoleOf(string header)
        {
            string c = Arabic.Compact(header);
            if (c.Length == 0) return null;
            if (c == "\u0645" || c == "\u0645." || c == "no" || c == "no." || c == "idx") return "index";
            if (Arabic.ContainsAny(header, "كمر", "beam", "الرمز", "mark")) return "mark";
            if (Arabic.ContainsAny(header, "كان", "اساور", "stirrup", "link", "حزام")) return "stirrup";
            if (Arabic.ContainsAny(header, "علوي", "علوى", "اعلي", "اعلى", "top")) return "top";
            if (Arabic.ContainsAny(header, "سفلي", "سفلى", "bottom")) return "bottom";
            if (Arabic.ContainsAny(header, "عرض", "width")) return "b";
            if (Arabic.ContainsAny(header, "عمق", "ارتفاع", "height", "depth")) return "h";
            if (Arabic.ContainsAny(header, "بحر", "طول", "span", "length")) return "span";
            if (Arabic.ContainsAny(header, "عدد", "count", "qty")) return "count";
            if (Arabic.ContainsAny(header, "ملاحظ", "note", "remark", "بيان")) return "notes";
            if (c == "b") return "b";
            if (c == "h") return "h";
            return null;
        }

        public static ScheduleTable Detect(List<TextItem> texts, List<string> log)
        {
            var items = texts.Where(t => t != null && !string.IsNullOrWhiteSpace(t.Text)).ToList();
            if (items.Count < 4) return null;

            var heights = items.Select(t => t.Height > 0 ? t.Height : 25).OrderBy(h => h).ToList();
            double medianH = heights[heights.Count / 2];
            double tol = Math.Max(1.0, medianH * 0.55);

            var sorted = items.OrderByDescending(t => t.Y).ThenBy(t => t.X).ToList();
            var rows = new List<List<TextItem>>();
            List<TextItem> current = null;
            double currentY = double.NaN;
            foreach (var t in sorted)
            {
                if (current == null || Math.Abs(t.Y - currentY) > tol)
                {
                    current = new List<TextItem>();
                    rows.Add(current);
                    currentY = t.Y;
                }
                current.Add(t);
            }
            foreach (var r in rows) r.Sort((a, b) => a.X.CompareTo(b.X));

            int best = -1, bestScore = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var roles = new HashSet<string>(StringComparer.Ordinal);
                foreach (var cell in rows[i])
                {
                    string role = RoleOf(cell.Text);
                    if (role != null) roles.Add(role);
                }
                int score = roles.Count;
                bool hasReinforcement = roles.Contains("top") || roles.Contains("bottom") || roles.Contains("stirrup");
                if (!hasReinforcement) score = 0;
                if (score > bestScore) { bestScore = score; best = i; }
            }
            if (best < 0 || bestScore < 3) return null;

            var table = new ScheduleTable { HeaderRowIndex = best, HeaderY = rows[best][0].Y };
            for (int i = 0; i <= best; i++) table.Rows.Add(rows[i].Select(ToCell).ToList());
            foreach (var cell in rows[best])
            {
                string role = RoleOf(cell.Text);
                if (role == null || table.ColumnIndex.ContainsKey(role)) continue;
                table.ColumnIndex[role] = table.HeaderX.Count;
                table.HeaderX.Add(cell.X);
                table.HeaderTexts.Add(cell.Text.Trim());
                table.DetectedRoles.Add(role);
            }
            if (table.HeaderX.Count < 3) return null;

            for (int i = best + 1; i < rows.Count; i++)
                table.Rows.Add(rows[i].Select(ToCell).ToList());

            if (log != null)
                log.Add("جدول: صف العنوان " + best + " · أعمدة: " + string.Join(", ", table.DetectedRoles.ToArray()));
            return table;
        }

        private static ScheduleCell ToCell(TextItem t)
        {
            return new ScheduleCell { Text = (t.Text ?? "").Trim(), X = t.X, Y = t.Y, Height = t.Height };
        }

        public static List<BeamRow> Read(ScheduleTable table, Convention conv, List<string> log, List<string> warnings)
        {
            var beams = new List<BeamRow>();
            if (table == null) return beams;
            var roleByColumn = new Dictionary<int, string>();
            foreach (var kv in table.ColumnIndex) roleByColumn[kv.Value] = kv.Key;

            int emptyRun = 0;
            for (int r = table.HeaderRowIndex + 1; r < table.Rows.Count; r++)
            {
                var row = table.Rows[r];
                if (row.Count == 0) continue;
                var mapped = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var cell in row)
                {
                    int col = NearestColumn(table.HeaderX, cell.X);
                    if (col < 0) continue;
                    string role;
                    if (!roleByColumn.TryGetValue(col, out role)) continue;
                    if (!mapped.ContainsKey(role)) mapped[role] = cell.Text;
                }
                if (mapped.Count == 0) { emptyRun++; if (emptyRun >= 3) break; continue; }
                emptyRun = 0;

                var beam = new BeamRow { SourceRow = r };
                beam.CellTexts = row.Select(c => c.Text).ToList();

                string mark;
                if (mapped.TryGetValue("mark", out mark)) beam.Mark = CleanMark(mark);
                if (string.IsNullOrEmpty(beam.Mark)) beam.Mark = "B" + (beams.Count + 1).ToString();

                // A repeated header row inside the table is not a beam.
                if (Arabic.ContainsAny(beam.Mark, "كمر", "beam")) continue;

                double w = 0, h = 0;
                string wText, hText;
                bool hasW = mapped.TryGetValue("b", out wText) && Bars.TryFirstNumber(wText, out w);
                bool hasH = mapped.TryGetValue("h", out hText) && Bars.TryFirstNumber(hText, out h);
                if (!hasW || !hasH)
                {
                    warnings.Add("صف " + beam.Mark + ": مقاس القطاع ناقص، الصف اتخطى");
                    continue;
                }
                beam.WidthMm = Bars.SectionMm(w, conv.Units, "عرض " + beam.Mark, warnings);
                beam.DepthMm = Bars.SectionMm(h, conv.Units, "عمق " + beam.Mark, warnings);

                string topText, bottomText, stirrupText, spanText, notesText;
                if (mapped.TryGetValue("top", out topText)) beam.Top = Bars.ParseGroups(topText);
                if (mapped.TryGetValue("bottom", out bottomText)) beam.Bottom = Bars.ParseGroups(bottomText);
                if (mapped.TryGetValue("stirrup", out stirrupText))
                {
                    StirrupSpec spec;
                    if (Bars.TryParseStirrup(stirrupText, out spec)) beam.Stirrup = spec;
                }
                if (mapped.TryGetValue("span", out spanText))
                {
                    double s;
                    if (Bars.TryFirstNumber(spanText, out s) && s > 0)
                    {
                        beam.SpanMm = Bars.SpanMm(s, conv.Units, warnings);
                        beam.SpanFromTable = true;
                    }
                }
                if (mapped.TryGetValue("notes", out notesText)) beam.Notes = notesText;

                if (beam.Top.Count == 0)
                {
                    beam.Top.Add(new BarGroup { Count = 2, DiaMm = 12, Raw = "افتراضي" });
                    beam.Warnings.Add("لا يوجد تسليح علوي في الجدول — استخدمت 2T12 كافتراض");
                }
                if (beam.Bottom.Count == 0)
                {
                    beam.Bottom.Add(new BarGroup { Count = 2, DiaMm = 12, Raw = "افتراضي" });
                    beam.Warnings.Add("لا يوجد تسليح سفلي في الجدول — استخدمت 2T12 كافتراض");
                }
                if (!beam.Stirrup.Parsed)
                {
                    StirrupSpec def;
                    if (Bars.TryParseStirrup(conv.DefaultStirrup, out def)) beam.Stirrup = def;
                    beam.Warnings.Add("الكانات مش مقروءة — استخدمت " + conv.DefaultStirrup);
                }
                if (beam.SpanMm <= 0)
                {
                    beam.SpanMm = conv.DefaultSpanMm;
                    beam.Warnings.Add("بحر الكمرة مش في الجدول — استخدمت " + Format.Num(conv.DefaultSpanMm) + " مم");
                }
                beams.Add(beam);
                if (beams.Count >= 200) break;
            }
            for (int i = 0; i < beams.Count; i++) beams[i].Index = i + 1;
            if (log != null) log.Add("كمرات مقروءة: " + beams.Count);
            return beams;
        }

        private static string CleanMark(string s)
        {
            string t = (s ?? "").Trim();
            t = t.Replace("\n", " ").Replace("\r", " ");
            return t.Length > 16 ? t.Substring(0, 16) : t;
        }

        private static int NearestColumn(List<double> xs, double x)
        {
            int best = -1;
            double bestD = double.MaxValue;
            for (int i = 0; i < xs.Count; i++)
            {
                double d = Math.Abs(xs[i] - x);
                if (d < bestD) { bestD = d; best = i; }
            }
            return bestD <= 900 ? best : -1; // a cell far from every header is not part of the table
        }
    }
}
