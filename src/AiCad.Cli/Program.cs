using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AiCad.Core;

namespace AiCad.Cli
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                // Double-click friendly: run the only DXF in this folder, else explain and wait.
                var here = Directory.GetFiles(Directory.GetCurrentDirectory(), "*.dxf");
                Console.WriteLine("AiCad Beam Agent 0.2.1 — قراءة جدول كمرات من DXF وحساب جدول التسليح");
                Console.WriteLine();
                if (here.Length == 1)
                {
                    Console.WriteLine("لقيت ملف واحد في الفولدر: " + Path.GetFileName(here[0]));
                    Console.WriteLine();
                    var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "dxf", here[0] }, { "wait", "true" } };
                    return Run(o);
                }
                Console.WriteLine("طريقة الاستخدام:");
                Console.WriteLine("  ١) حط ملف DXF في نفس فولدر aicad.exe (ملف واحد بس)");
                Console.WriteLine("  ٢) دبل كليك على aicad.exe");
                Console.WriteLine("  ٣) هيطلع لك تقرير الكمرات + ملف <اسم الملف>.bbs.csv يفتح في إكسل");
                Console.WriteLine();
                Console.WriteLine("أو من الـCMD:  aicad.exe run --dxf \"لوحة.dxf\"");
                if (here.Length > 1)
                    Console.WriteLine("(فيه " + here.Length + " ملفات DXF في الفولدر — حدد واحد بالأمر فوق)");
                Console.WriteLine();
                Console.WriteLine("اضغط أي زر للإغلاق...");
                try { Console.ReadKey(true); } catch (Exception) { }
                return 0;
            }
            string cmd = args[0];
            var opt = Parse(args, 1);
            switch (cmd)
            {
                case "analyze": return Analyze(opt);
                case "init": return Init(opt);
                case "questions": return Questions();
                case "callouts": return Callouts(opt);
                case "run": return Run(opt);
                case "version": Console.WriteLine("aicad 0.1.0"); return 0;
                default: Usage(); return 2;
            }
        }

        private static void Usage()
        {
            Console.WriteLine("aicad — قراءة جدول كمرات عربي من DXF/DWG وحساب جدول تسليح");
            Console.WriteLine("  aicad analyze --entities e.json [--settings s.json] [--out r.json]");
            Console.WriteLine("  aicad init    --entities e.json --out s.json [--dimensions table|plan] [--reinforcement table|computed]");
            Console.WriteLine("                [--units auto|cm|mm] [--span 6000] [--arabic logical|visual] [--cover 25]");
            Console.WriteLine("  aicad questions");
            Console.WriteLine("  aicad version");
        }

        private static int Callouts(Dictionary<string, string> opt)
        {
            string entities;
            if (!opt.TryGetValue("entities", out entities)) { Console.Error.WriteLine("محتاج --entities"); return 2; }
            var dump = Io.ReadDump(entities);
            var list = CalloutReader.Scan(dump);
            Console.WriteLine(CalloutReader.Summarize(list));
            var byLayer = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in list) { if (!byLayer.ContainsKey(c.Layer)) byLayer[c.Layer] = 0; byLayer[c.Layer]++; }
            foreach (var kv in byLayer) Console.WriteLine("  طبقة " + kv.Key + ": " + kv.Value);
            return 0;
        }

        private static int Run(Dictionary<string, string> opt)
        {
            string dxf;
            if (!opt.TryGetValue("dxf", out dxf)) { Console.Error.WriteLine("محتاج --dxf ملف.dxf"); return 2; }
            if (!File.Exists(dxf)) { Console.Error.WriteLine("الملف مش موجود: " + dxf); return 2; }

            DxfReader.ReadStats stats;
            var dump = DxfReader.Read(dxf, out stats);

            string settingsPath = opt.ContainsKey("settings") ? opt["settings"] : Io.SidecarPath(dxf);
            bool existed;
            var conv = Io.LoadConvention(settingsPath, out existed);

            var res = Analyzer.Run(dump, conv, settingsPath, true);
            foreach (var n in stats.Notes) res.Warnings.Add(n);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("AiCad Beam Agent 0.2.1");
            sb.AppendLine("الملف: " + dump.File + "  ·  نصوص: " + dump.Texts.Count + "  ·  خطوط: " + dump.Lines.Count
                          + "  ·  بلوكات: " + stats.Inserts + " (اتفك منها " + stats.BlocksExpanded + ")");
            sb.AppendLine("الحالة: " + res.Status + "  ·  كمرات: " + res.Beams.Count
                          + "  ·  وزن الحديد: " + Format.Kg(res.TotalWeightKg) + " كجم");
            foreach (var b in res.Beams)
                sb.AppendLine("  " + b.Mark + "  " + Format.Num(b.WidthMm / 10) + "×" + Format.Num(b.DepthMm / 10)
                              + "  بحر " + Format.Num(b.SpanMm / 1000) + " م  ·  علوي " + JoinBars(b.Top)
                              + "  ·  سفلي " + JoinBars(b.Bottom) + "  ·  " + b.Stirrup);
            foreach (var w in res.Warnings) sb.AppendLine("  ! " + w);
            Console.WriteLine(sb.ToString());

            string outPath;
            if (opt.TryGetValue("out", out outPath)) File.WriteAllText(outPath, Io.ResultToJson(res).ToJson(true));
            string csv;
            string reportPath = Path.ChangeExtension(dxf, ".report.txt");
            if (opt.TryGetValue("csv", out csv)) WriteBbsCsv(res, csv);
            if (!opt.ContainsKey("out") && !opt.ContainsKey("csv"))
            {
                File.WriteAllText(Path.ChangeExtension(dxf, ".result.json"), Io.ResultToJson(res).ToJson(true));
                WriteBbsCsv(res, Path.ChangeExtension(dxf, ".bbs.csv"));
                Console.WriteLine("اتكتب: " + Path.ChangeExtension(dxf, ".bbs.csv") + "  و  " + Path.ChangeExtension(dxf, ".result.json"));
            }
            try { File.WriteAllText(reportPath, sb.ToString(), new System.Text.UTF8Encoding(true)); Console.WriteLine("التقرير: " + reportPath); }
            catch (Exception) { }

            if (opt.ContainsKey("wait"))
            {
                Console.WriteLine();
                Console.WriteLine("اضغط أي زر للإغلاق...");
                try { Console.ReadKey(true); } catch (Exception) { }
            }
            return res.Status == "error" ? 1 : 0;
        }

        private static string JoinBars(List<BarGroup> gs)
        {
            if (gs == null || gs.Count == 0) return "-";
            var parts = new List<string>();
            foreach (var g in gs) parts.Add(g.ToString());
            return string.Join("+", parts.ToArray());
        }

        private static void WriteBbsCsv(AnalysisResult res, string path)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("الكمرة,الموقع,شكل السيخ,القطر,العدد,طول القص (مم),الطول الكلي (م),الوزن (كجم)");
            foreach (var r in res.Bbs)
                sb.AppendLine(string.Join(",", new[]
                {
                    r.Beam, r.Position, r.ShapeCode, "T" + Format.Dia(r.DiaMm),
                    r.Count.ToString(), Format.Num(r.CutLengthMm), Format.Kg(r.TotalLengthM), Format.Kg(r.WeightKg)
                }));
            sb.AppendLine("الإجمالي,,,,,,," + Format.Kg(res.TotalWeightKg));
            File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
        }

        private static int Questions()
        {
            foreach (var q in Convention.FirstRunQuestions()) Console.WriteLine("- " + q);
            return 0;
        }

        private static int Init(Dictionary<string, string> opt)
        {
            string outPath;
            if (!opt.TryGetValue("out", out outPath)) { Console.Error.WriteLine("محتاج --out"); return 2; }
            var c = new Convention();
            string v;
            if (opt.TryGetValue("dimensions", out v)) c.DimensionsSource = v;
            if (opt.TryGetValue("reinforcement", out v)) c.ReinforcementSource = v;
            if (opt.TryGetValue("units", out v)) c.Units = v;
            if (opt.TryGetValue("arabic", out v)) c.ArabicText = v;
            if (opt.TryGetValue("span", out v)) c.DefaultSpanMm = double.Parse(v, CultureInfo.InvariantCulture);
            if (opt.TryGetValue("cover", out v)) c.CoverMm = double.Parse(v, CultureInfo.InvariantCulture);
            if (opt.TryGetValue("anchorage", out v)) c.AnchorageFactor = double.Parse(v, CultureInfo.InvariantCulture);
            string entities;
            opt.TryGetValue("entities", out entities);
            Io.SaveConvention(outPath, c, entities);
            Console.WriteLine("اتحفظت إعدادات اللوحة في: " + outPath);
            return 0;
        }

        private static int Analyze(Dictionary<string, string> opt)
        {
            string entities;
            if (!opt.TryGetValue("entities", out entities)) { Console.Error.WriteLine("محتاج --entities"); return 2; }
            if (!File.Exists(entities)) { Console.Error.WriteLine("الملف مش موجود: " + entities); return 2; }
            var dump = Io.ReadDump(entities);

            string settingsPath, outPath;
            opt.TryGetValue("settings", out settingsPath);
            bool existed = false;
            Convention conv;
            if (!string.IsNullOrEmpty(settingsPath)) conv = Io.LoadConvention(settingsPath, out existed);
            else { conv = new Convention(); existed = true; }   // CLI without a sidecar: defaults, no prompt

            var res = Analyzer.Run(dump, conv, settingsPath ?? "", existed);
            if (!string.IsNullOrEmpty(settingsPath)) res.SettingsPath = settingsPath;

            var json = Io.ResultToJson(res);
            if (opt.TryGetValue("out", out outPath)) File.WriteAllText(outPath, json.ToJson(true));
            else Console.WriteLine(json.ToJson(true));

            Console.Error.WriteLine("الحالة: " + res.Status + " · كمرات: " + res.Beams.Count + " · وزن: " + Format.Kg(res.TotalWeightKg) + " كجم · تحذيرات: " + res.Warnings.Count);
            foreach (var w in res.Warnings) Console.Error.WriteLine("  ! " + w);
            return res.Status == "error" ? 1 : 0;
        }

        private static Dictionary<string, string> Parse(string[] args, int start)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = start; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--")) continue;
                string key = a.Substring(2);
                string val = "true";
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) { val = args[i + 1]; i++; }
                d[key] = val;
            }
            return d;
        }
    }
}
