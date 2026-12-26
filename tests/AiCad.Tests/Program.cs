using System;
using System.Collections.Generic;
using System.Globalization;
using AiCad.Core;

namespace AiCad.Tests
{
    public static class Program
    {
        private static int _pass;
        private static int _fail;

        public static int Main()
        {
            ArabicTests();
            BarNotationTests();
            UnitTests();
            TableTests();
            BbsTests();
            SettingsTests();
            EndToEndTests();
            Console.WriteLine();
            Console.WriteLine("PASS " + _pass + " / FAIL " + _fail);
            return _fail == 0 ? 0 : 1;
        }

        private static void Check(string name, bool ok, string detail = "")
        {
            if (ok) { _pass++; Console.WriteLine("  ok   " + name); }
            else { _fail++; Console.WriteLine("  FAIL " + name + (detail.Length > 0 ? "  [" + detail + "]" : "")); }
        }

        private static void Near(string name, double actual, double expected, double tol = 0.01)
        {
            Check(name, Math.Abs(actual - expected) <= tol, "actual=" + actual.ToString("0.###", CultureInfo.InvariantCulture) + " expected=" + expected.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private static void ArabicTests()
        {
            Console.WriteLine("Arabic text");
            Check("normalize diacritics", Arabic.Compact("التَّسليح العُلْوي").Contains("علوي"), Arabic.Compact("التَّسليح العُلْوي"));
            Check("normalize alef/ta-marbuta", Arabic.Compact("الكمرة") == "الكمره", Arabic.Compact("الكمرة"));
            Check("presentation forms", Arabic.Compact("ﻛﻤﺮﺓ").Contains("كمر"), Arabic.Compact("ﻛﻤﺮﺓ"));
            Check("arabic-indic digits", Arabic.Normalize("٢٥").Contains("25"), Arabic.Normalize("٢٥"));
            Check("keyword contains", Arabic.ContainsAny("التسليح السفلي", "سفلي"));
            Check("visual reverse", Arabic.ToVisual("B1 كمرة") == "ةرمك B1", Arabic.ToVisual("B1 كمرة"));
            Check("reversed (visual) header still matches", Arabic.ContainsAny("يولعلا حيلستلا", "علوي"));
            Check("reversed stirrup header", ScheduleReader.RoleOf("تاناكلا") == "stirrup", ScheduleReader.RoleOf("تاناكلا"));
        }

        private static void BarNotationTests()
        {
            Console.WriteLine("Bar notation");
            var g = Bars.ParseGroups("2T16");
            Check("2T16 one group", g.Count == 1 && g[0].Count == 2 && Math.Abs(g[0].DiaMm - 16) < 0.001);
            g = Bars.ParseGroups("3Ø16+1T12");
            Check("3Ø16+1T12 two groups", g.Count == 2 && g[0].Count == 3 && g[1].DiaMm == 12);
            g = Bars.ParseGroups("2ق16");
            Check("2ق16", g.Count == 1 && g[0].Count == 2 && g[0].DiaMm == 16);
            g = Bars.ParseGroups("٤T١٦");
            Check("arabic digits in bars", g.Count == 1 && g[0].Count == 4);
            StirrupSpec s;
            Check("T8@15 -> 8/150", Bars.TryParseStirrup("T8@15", out s) && s.DiaMm == 8 && Math.Abs(s.SpacingMm - 150) < 0.001);
            Check("Ø8@150 -> 8/150", Bars.TryParseStirrup("Ø8@150", out s) && Math.Abs(s.SpacingMm - 150) < 0.001);
            Check("8@20 -> 8/200", Bars.TryParseStirrup("8@20", out s) && Math.Abs(s.SpacingMm - 200) < 0.001);
            Check("bare T10 keeps 150 default", Bars.TryParseStirrup("T10", out s) && s.DiaMm == 10 && !s.Parsed);
            Check("%%C10@200 (AutoCAD diameter code) -> 10/200", Bars.TryParseStirrup("%%C10@200", out s) && s.DiaMm == 10 && Math.Abs(s.SpacingMm - 200) < 0.001);
            Check("6 è 12 (Arabic SHX diameter glyph)", Bars.ParseGroups("6   \u00E8    12   \\  L ").Count == 1 && Bars.ParseGroups("6   \u00E8    12   \\  L ")[0].DiaMm == 12);
            Check("%%C16 in a group cell", Bars.ParseGroups("3%%C16").Count == 1 && Bars.ParseGroups("3%%C16")[0].DiaMm == 16);
        }

        private static void UnitTests()
        {
            Console.WriteLine("Units");
            Near("25 cm -> 250 mm", Bars.SectionMm(25, "auto", "b", null), 250);
            Near("250 mm stays", Bars.SectionMm(250, "auto", "b", null), 250);
            Near("span 600 cm -> 6000", Bars.SpanMm(600, "auto", null), 6000);
            Near("span 6 m -> 6000", Bars.SpanMm(6, "auto", null), 6000);
            Near("span 6000 mm stays", Bars.SpanMm(6000, "auto", null), 6000);
            Near("explicit cm", Bars.SectionMm(30, "cm", "b", null), 300);
            Near("explicit mm", Bars.SectionMm(30, "mm", "b", null), 30);
        }

        internal static EntityDump SampleDump()
        {
            var d = new EntityDump { File = "sample.dxf" };
            string[] headers = { "م", "الكمرة", "العرض", "العمق", "التسليح العلوي", "التسليح السفلي", "الكانات", "الطول" };
            string[][] rows =
            {
                new[] { "1", "B1", "25", "60", "2T16", "3T16", "T8@15", "600" },
                new[] { "2", "B2", "25", "70", "2T16", "4T16", "T8@15", "650" },
                new[] { "3", "B3", "30", "60", "2T18", "3T18", "T8@20", "600" },
                new[] { "4", "B4", "25", "50", "2T14", "2T14", "T8@20", "450" },
                new[] { "5", "B5", "30", "70", "3T16", "4T16", "T10@15", "700" },
                new[] { "6", "B6", "25", "60", "2T16", "2T16", "T8@15", "500" }
            };
            double y = 4000;
            for (int c = 0; c < headers.Length; c++)
                d.Texts.Add(new TextItem { Text = headers[c], X = 1000 + c * 800, Y = y, Height = 60 });
            y -= 300;
            foreach (var row in rows)
            {
                for (int c = 0; c < row.Length; c++)
                    d.Texts.Add(new TextItem { Text = row[c], X = 1000 + c * 800, Y = y, Height = 50 });
                y -= 250;
            }
            // unrelated drawing text that must not confuse the reader
            d.Texts.Add(new TextItem { Text = "مسقط أفقي - الدور الأرضي", X = 0, Y = 6000, Height = 120 });
            d.Texts.Add(new TextItem { Text = "SCALE 1:50", X = 0, Y = 200, Height = 80 });
            return d;
        }

        private static void TableTests()
        {
            Console.WriteLine("Schedule table detection");
            var dump = SampleDump();
            var log = new List<string>();
            var table = ScheduleReader.Detect(dump.Texts, log);
            Check("table found", table != null);
            if (table == null) return;
            Check("roles: mark/b/h/top/bottom/stirrup/span",
                table.ColumnIndex.ContainsKey("mark") && table.ColumnIndex.ContainsKey("b") && table.ColumnIndex.ContainsKey("h")
                && table.ColumnIndex.ContainsKey("top") && table.ColumnIndex.ContainsKey("bottom")
                && table.ColumnIndex.ContainsKey("stirrup") && table.ColumnIndex.ContainsKey("span"));
            var conv = new Convention();
            var warn = new List<string>();
            var beams = ScheduleReader.Read(table, conv, log, warn);
            Check("6 beams read", beams.Count == 6, "count=" + beams.Count);
            if (beams.Count < 6) return;
            Check("mark B1", beams[0].Mark == "B1", beams[0].Mark);
            Near("B1 width 250", beams[0].WidthMm, 250);
            Near("B1 depth 600", beams[0].DepthMm, 600);
            Near("B1 span 6000", beams[0].SpanMm, 6000);
            Check("B1 top 2T16", beams[0].Top.Count == 1 && beams[0].Top[0].Count == 2 && beams[0].Top[0].DiaMm == 16);
            Check("B1 bottom 3T16", beams[0].Bottom.Count == 1 && beams[0].Bottom[0].Count == 3);
            Check("B1 stirrup 8@150", beams[0].Stirrup.Parsed && beams[0].Stirrup.DiaMm == 8 && Math.Abs(beams[0].Stirrup.SpacingMm - 150) < 0.001);
            Check("B5 stirrup T10@15", beams[4].Stirrup.DiaMm == 10 && Math.Abs(beams[4].Stirrup.SpacingMm - 150) < 0.001);
            Check("no warnings on clean table", warn.Count == 0, string.Join(" | ", warn.ToArray()));
        }

        private static void BbsTests()
        {
            Console.WriteLine("Bar bending schedule");
            var conv = new Convention();
            var b = new BeamRow { Mark = "B1", WidthMm = 250, DepthMm = 600, SpanMm = 6000 };
            b.Top.Add(new BarGroup { Count = 2, DiaMm = 16 });
            b.Bottom.Add(new BarGroup { Count = 3, DiaMm = 16 });
            b.Stirrup = new StirrupSpec { DiaMm = 8, SpacingMm = 150, Parsed = true };
            var rows = BarEngine.Build(b, conv);
            Check("3 BBS rows (top, bottom, stirrup)", rows.Count == 3, "count=" + rows.Count);
            Near("top cut length 6000+2x640", rows[0].CutLengthMm, 7280);
            Near("top weight 2x7.28m x 1.580", rows[0].WeightKg, 2 * 7.28 * (16 * 16 / 162.0), 0.02);
            Near("stirrup cut 2x(200+550)+2x80", rows[2].CutLengthMm, 1660);
            Near("stirrup count ceil((6000-50)/150)+1", rows[2].Count, 41);
            Check("stirrup shape code S2", rows[2].ShapeCode == "S2");
        }

        private static void SettingsTests()
        {
            Console.WriteLine("Per-file settings");
            var c = new Convention { DimensionsSource = "plan", Units = "cm", DefaultSpanMm = 5500, ArabicText = "visual" };
            var json = c.ToJson();
            var back = Convention.FromJson(JsonValue.Parse(json.ToJson(true)));
            Check("round trip dimensionsSource", back.DimensionsSource == "plan");
            Check("round trip arabic", back.ArabicText == "visual");
            Near("round trip span", back.DefaultSpanMm, 5500);
            Check("five first-run questions", Convention.FirstRunQuestions().Count == 5);
        }

        private static void EndToEndTests()
        {
            Console.WriteLine("End to end");
            var dump = SampleDump();
            var conv = new Convention();
            var res = Analyzer.Run(dump, conv, "", true);
            Check("status ok", res.Status == "ok", res.Status);
            Check("6 beams", res.Beams.Count == 6);
            Check("18 BBS rows", res.Bbs.Count == 18, "count=" + res.Bbs.Count);
            Check("steel weight in a sane range", res.TotalWeightKg > 200 && res.TotalWeightKg < 900, Format.Kg(res.TotalWeightKg));
            Check("drawing entities built", res.Drawing.Count > 200, "count=" + res.Drawing.Count);
            Check("bounds positive", res.Bounds[2] > res.Bounds[0] && res.Bounds[3] > res.Bounds[1]);
            var json = Io.ResultToJson(res);
            Check("result json has drawing", json["drawing"]["entities"].Count > 200);
            Check("result json has bbs", json["bbs"].Count == 18);

            var res2 = Analyzer.Run(dump, conv, "", false);
            Check("first run asks the convention", res2.Status == "needs-convention" && res2.PendingQuestions.Count == 5);
            Check("first run still returns a provisional drawing", res2.Beams.Count == 6);
        }
    }
}
