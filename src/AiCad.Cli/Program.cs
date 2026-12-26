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
            if (args.Length == 0) { Usage(); return 2; }
            string cmd = args[0];
            var opt = Parse(args, 1);
            switch (cmd)
            {
                case "analyze": return Analyze(opt);
                case "init": return Init(opt);
                case "questions": return Questions();
                case "callouts": return Callouts(opt);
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
