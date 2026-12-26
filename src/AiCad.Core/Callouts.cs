using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AiCad.Core
{
    /// <summary>Reinforcement callout on a structural drawing, e.g. "6 è 12 \ L" (6 bars of
    /// diameter 12) and a length tag "G = 3.00 L" (3.00 m). In the office drawings the diameter
    /// is drawn with the Arabic SHX font glyph U+00E8, so it reaches us as a Latin letter.</summary>
    public sealed class Callout
    {
        public string Text = "";
        public string Layer = "";
        public double X, Y;
        public int Count;
        public double DiaMm;
        public double LengthM;   // 0 = no length tag on the same text
    }

    public static class CalloutReader
    {
        private static readonly Regex BarRe = new Regex(
            @"(\d{1,2})\s*[\u00E8\u00E9\u00CA\u00CB\u00D8\u00F8Tt\u03A6\u03C6]\s*(\d{1,2})",
            RegexOptions.Compiled);

        private static readonly Regex LenRe = new Regex(
            @"G\s*=\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);

        public static List<Callout> Scan(EntityDump dump)
        {
            var list = new List<Callout>();
            if (dump == null) return list;
            var tags = new List<double[]>();   // x, y, metres
            double medianH = 25;
            var heights = new List<double>();
            foreach (var t in dump.Texts)
            {
                if (string.IsNullOrWhiteSpace(t.Text)) continue;
                if (t.Height > 0) heights.Add(t.Height);
                var lm0 = LenRe.Match(t.Text);
                if (lm0.Success && !BarRe.IsMatch(t.Text))
                {
                    double metres;
                    if (double.TryParse(lm0.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out metres))
                        tags.Add(new[] { t.X, t.Y, metres });
                }
            }
            if (heights.Count > 0)
            {
                heights.Sort();
                medianH = heights[heights.Count / 2];
            }
            double maxDist = Math.Max(60.0, medianH * 20.0);

            foreach (var t in dump.Texts)
            {
                if (string.IsNullOrWhiteSpace(t.Text)) continue;
                var m = BarRe.Match(t.Text);
                if (!m.Success) continue;
                int count;
                double dia;
                if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out dia)) continue;
                if (count < 1 || count > 30 || dia < 6 || dia > 40) continue;

                double len = 0;
                var lm = LenRe.Match(t.Text);
                if (lm.Success) double.TryParse(lm.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out len);
                if (len <= 0)
                {
                    double best = double.MaxValue;
                    foreach (var tag in tags)
                    {
                        double dx = tag[0] - t.X, dy = tag[1] - t.Y;
                        double d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < best && d <= maxDist) { best = d; len = tag[2]; }
                    }
                }
                list.Add(new Callout
                {
                    Text = t.Text.Trim(), Layer = t.Layer, X = t.X, Y = t.Y,
                    Count = count, DiaMm = dia, LengthM = len
                });
            }
            return list;
        }

        public static string Summarize(List<Callout> callouts)
        {
            if (callouts == null || callouts.Count == 0) return "مفيش استدعاءات تسليح مقروءة";
            var byDia = new SortedDictionary<double, int>();
            int bars = 0;
            double meters = 0;
            int withLen = 0;
            double weightKg = 0;
            foreach (var c in callouts)
            {
                if (!byDia.ContainsKey(c.DiaMm)) byDia[c.DiaMm] = 0;
                byDia[c.DiaMm]++;
                bars += c.Count;
                if (c.LengthM > 0) { meters += c.LengthM * c.Count; withLen++; weightKg += c.LengthM * c.Count * (c.DiaMm * c.DiaMm / 162.0); }
            }
            var parts = new List<string>();
            foreach (var kv in byDia) parts.Add("T" + Format.Dia(kv.Key) + "×" + kv.Value);
            return "استدعاءات: " + callouts.Count + " · أسياخ: " + bars + " · " + string.Join(" · ", parts.ToArray())
                   + (withLen > 0 ? " · أطوال مقروءة لـ" + withLen + " استدعاء = " + Format.Kg(meters) + " م طول سيخ ≈ " + Format.Kg(weightKg / 1000.0) + " طن" : "");
        }
    }
}
