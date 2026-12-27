using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace AiCad.Core
{
    /// <summary>Minimal ASCII DXF reader so the shipped .exe needs no Python and no AutoCAD.
    /// Reads TEXT / MTEXT / LINE / LWPOLYLINE from the ENTITIES section and $INSUNITS from the
    /// header. Block references (INSERT) are counted and reported, not expanded yet.</summary>
    public static class DxfReader
    {
        public sealed class ReadStats
        {
            public int Inserts;
            public int Tables;
            public int Skipped;
            public List<string> Notes = new List<string>();
        }

        public static EntityDump Read(string path, out ReadStats stats)
        {
            stats = new ReadStats();
            var dump = new EntityDump { File = Path.GetFileName(path) };
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            int i = 0;
            string section = "";
            TextItem curText = null;
            LineItem curLine = null;
            List<double[]> poly = null;
            string curType = null;
            string layer = "";
            string layerForEntity = "";
            var mtext = new StringBuilder();
            double x1 = 0, y1 = 0, x2 = 0, y2 = 0, height = 25;
            bool inEntity = false;

            while (i + 1 < lines.Length)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1];
                i += 2;
                if (code.Length == 0) continue;

                if (code == "0")
                {
                    // close the previous entity
                    if (curType != null) CloseEntity(dump, stats, curType, layerForEntity, x1, y1, x2, y2, height, curText, curLine, poly, mtext);
                    curType = null; curText = null; curLine = null; poly = null; mtext.Clear();
                    x1 = y1 = x2 = y2 = 0; height = 25;
                    string v = val.Trim();
                    if (v == "SECTION") { section = "?"; }
                    else if (v == "ENDSEC") { section = ""; }
                    else if (v == "ENDSEC") { }
                    else if (section == "ENTITIES" || section == "BLOCKS")
                    {
                        if (v == "TEXT" || v == "MTEXT" || v == "LINE" || v == "LWPOLYLINE")
                        {
                            curType = v;
                            inEntity = true;
                        }
                        else if (v == "INSERT") { stats.Inserts++; }
                        else if (v == "ACAD_TABLE" || v == "TABLE") { stats.Tables++; }
                        else if (v != "ENDSEC") { stats.Skipped++; }
                    }
                    continue;
                }

                if (section == "?" && code == "2") { section = val.Trim(); continue; }
                if (section == "HEADER" && code == "9") continue;
                if (section == "HEADER" && code == "70" && dump.Units == 0)
                {
                    int u;
                    if (int.TryParse(val.Trim(), out u)) dump.Units = u;
                }
                if (section != "ENTITIES" && section != "BLOCKS") continue;
                if (curType == null) continue;

                switch (code)
                {
                    case "8": layerForEntity = val.Trim(); break;
                    case "10": if (poly != null) poly.Add(new[] { ParseD(val), 0.0 }); else x1 = ParseD(val); break;
                    case "20":
                        if (poly != null && poly.Count > 0) { poly[poly.Count - 1][1] = ParseD(val); }
                        else y1 = ParseD(val);
                        break;
                    case "11": x2 = ParseD(val); break;
                    case "21": y2 = ParseD(val); break;
                    case "40": height = ParseD(val); break;
                    case "1": if (curType == "MTEXT") mtext.Append(val); else if (curType == "TEXT") mtext.Append(val); break;
                    case "3": if (curType == "MTEXT") mtext.Append(val); break;
                }
                if (curType == "LWPOLYLINE" && poly == null && code == "90") poly = new List<double[]>();
                if (curType == "LWPOLYLINE" && poly == null) poly = new List<double[]>();
            }
            if (curType != null) CloseEntity(dump, stats, curType, layerForEntity, x1, y1, x2, y2, height, curText, curLine, poly, mtext);

            if (stats.Inserts > 0)
                stats.Notes.Add("فيه " + stats.Inserts + " بلوك (INSERT) في الرسم — البلوكات لسه مش بتتفك في النسخة دي");
            if (stats.Tables > 0)
                stats.Notes.Add("فيه " + stats.Tables + " جدول ACAD_TABLE — محتاج تحويله لنصوص قبل القراءة");
            return dump;
        }

        private static void CloseEntity(EntityDump dump, ReadStats stats, string type, string layer,
            double x1, double y1, double x2, double y2, double height, TextItem t, LineItem l, List<double[]> poly, StringBuilder text)
        {
            if (type == "TEXT" || type == "MTEXT")
            {
                string s = CleanMText(text.ToString());
                if (!string.IsNullOrWhiteSpace(s))
                    dump.Texts.Add(new TextItem { Text = s, X = x1, Y = y1, Height = height, Layer = layer, Type = type });
            }
            else if (type == "LINE")
            {
                dump.Lines.Add(new LineItem { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Layer = layer });
            }
            else if (type == "LWPOLYLINE" && poly != null)
            {
                for (int k = 0; k + 1 < poly.Count; k++)
                    dump.Lines.Add(new LineItem { X1 = poly[k][0], Y1 = poly[k][1], X2 = poly[k + 1][0], Y2 = poly[k + 1][1], Layer = layer });
            }
        }

        private static string CleanMText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if (n == 'P' || n == 'p') { sb.Append(' '); i++; continue; }
                    if (n == '\\' || n == '{' || n == '}') { sb.Append(n); i++; continue; }
                    // skip formatting code up to ';'
                    int j = i + 1;
                    while (j < s.Length && s[j] != ';') j++;
                    if (j < s.Length) { i = j; continue; }
                    i++; continue;
                }
                if (c == '{' || c == '}') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static double ParseD(string s)
        {
            double d;
            return double.TryParse((s ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out d) ? d : 0;
        }
    }
}
