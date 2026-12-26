using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AiCad.Core
{
    /// <summary>Parses Egyptian/Arabic bar notation as it appears in beam schedules:
    /// 2T16, 3Ø16, 2ق16, 2T16+1T12, T8@15, Ø8@150, 8@20 (cm), 2 16.</summary>
    public static class Bars
    {
        private static readonly Regex GroupRe = new Regex(
            @"(\d{1,2})\s*[Tt\u00D8\u00F8\u03A6\u03C6\u0642Qq\u00E8\u00E9\u00CA\u00CB]\s*(\d{1,2}(?:\.\d+)?)",
            RegexOptions.Compiled);

        private static readonly Regex StirrupRe = new Regex(
            @"(?:[Tt\u00D8\u00F8\u03A6\u03C6\u0642Qq\u00E8\u00E9\u00CA\u00CB]\s*)?(\d{1,2}(?:\.\d+)?)\s*@\s*(\d{2,4})",
            RegexOptions.Compiled);

        private static readonly Regex LooseDiaRe = new Regex(
            @"[Tt\u00D8\u00F8\u03A6\u03C6\u0642Qq\u00E8\u00E9\u00CA\u00CB]\s*(\d{1,2}(?:\.\d+)?)",
            RegexOptions.Compiled);

        public static string Clean(string s)
        {
            string t = Arabic.Normalize(s ?? "").Replace('\u060C', ',');
            // AutoCAD control codes used in real drawings: %%C = diameter, %%D = degree, %%P = +/-
            t = t.Replace("%%C", "\u00D8").Replace("%%c", "\u00D8").Replace("%%D", "\u00B0").Replace("%%d", "\u00B0").Replace("%%P", "\u00B1").Replace("%%p", "\u00B1");
            return t;
        }

        public static List<BarGroup> ParseGroups(string cell)
        {
            var list = new List<BarGroup>();
            if (string.IsNullOrWhiteSpace(cell)) return list;
            string text = Clean(cell);
            foreach (Match m in GroupRe.Matches(text))
            {
                int count;
                double dia;
                if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out dia)) continue;
                if (count <= 0 || count > 12) continue;
                if (dia < 6 || dia > 40) continue;
                list.Add(new BarGroup { Count = count, DiaMm = dia, Raw = m.Value.Trim() });
            }
            return list;
        }

        public static bool TryParseStirrup(string cell, out StirrupSpec spec)
        {
            spec = new StirrupSpec();
            if (string.IsNullOrWhiteSpace(cell)) return false;
            string text = Clean(cell);
            Match m = StirrupRe.Match(text);
            if (m.Success)
            {
                double dia, spacing;
                if (double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out dia) &&
                    double.TryParse(m.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out spacing))
                {
                    if (dia >= 6 && dia <= 20)
                    {
                        if (spacing < 100) spacing *= 10;      // written in cm: @15 -> 150 mm
                        if (spacing >= 75 && spacing <= 600)
                        {
                            spec = new StirrupSpec { DiaMm = dia, SpacingMm = spacing, Raw = m.Value.Trim(), Parsed = true };
                            return true;
                        }
                    }
                }
            }
            // A bare diameter ("T8") with no spacing still gives us the bar size.
            Match d = LooseDiaRe.Match(text);
            if (d.Success)
            {
                double dia;
                if (double.TryParse(d.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out dia) && dia >= 6 && dia <= 20)
                {
                    spec = new StirrupSpec { DiaMm = dia, SpacingMm = 150, Raw = d.Value.Trim(), Parsed = false };
                    return true;
                }
            }
            return false;
        }

        public static bool TryFirstNumber(string cell, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(cell)) return false;
            string text = Arabic.Normalize(cell);
            var m = Regex.Match(text, @"\d+(?:[.,]\d+)?");
            if (!m.Success) return false;
            string raw = m.Value.Replace(',', '.');
            return double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>Beam section dimensions in mm. Table cells are written in cm in Egyptian
        /// schedules; a value above 120 is taken as already being in mm.</summary>
        public static double SectionMm(double raw, string unitSetting, string what, List<string> warnings)
        {
            if (string.Equals(unitSetting, "mm", StringComparison.OrdinalIgnoreCase)) return raw;
            if (string.Equals(unitSetting, "cm", StringComparison.OrdinalIgnoreCase)) return raw * 10.0;
            if (raw <= 0) return 0;
            if (raw <= 120) return raw * 10.0;
            if (raw <= 2000) return raw;
            if (warnings != null) warnings.Add(what + " = " + Format.Num(raw) + " خارج المدى المتوقع، اترصد كما هو");
            return raw;
        }

        public static double SpanMm(double raw, string unitSetting, List<string> warnings)
        {
            if (string.Equals(unitSetting, "mm", StringComparison.OrdinalIgnoreCase)) return raw;
            if (string.Equals(unitSetting, "cm", StringComparison.OrdinalIgnoreCase)) return raw * 10.0;
            if (raw <= 0) return 0;
            if (raw < 200) return raw * 1000.0;        // metres: 6 -> 6000
            if (raw <= 2000) return raw * 10.0;        // centimetres: 600 -> 6000
            return raw;                                 // millimetres
        }
    }
}
