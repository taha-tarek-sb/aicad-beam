using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace AiCad.Core
{
    /// <summary>Minimal ASCII DXF reader so the shipped .exe needs no Python and no AutoCAD.
    /// Reads TEXT / MTEXT / LINE / LWPOLYLINE, the $INSUNITS header, and expands block
    /// references (INSERT) with their rotation and scale, including nested blocks.</summary>
    public static class DxfReader
    {
        public sealed class ReadStats
        {
            public int Inserts;
            public int BlocksExpanded;
            public int Tables;
            public int Skipped;
            public bool Truncated;
            public List<string> Notes = new List<string>();
        }

        private sealed class Raw
        {
            public string Type;
            public string Layer = "";
            public string Text = "";
            public string Name = "";
            public double X, Y, X2, Y2, H = 25, Rot, Sx = 1, Sy = 1;
            public List<double[]> Poly;
        }

        private const int MaxEntities = 400000;

        public static EntityDump Read(string path, out ReadStats stats)
        {
            stats = new ReadStats();
            var dump = new EntityDump { File = Path.GetFileName(path) };
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);

            var model = new List<Raw>();
            var blocks = new Dictionary<string, List<Raw>>(StringComparer.OrdinalIgnoreCase);
            List<Raw> target = model;
            string section = "";
            Raw cur = null;
            var mtext = new StringBuilder();

            int i = 0;
            while (i + 1 < lines.Length)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1];
                i += 2;
                if (code.Length == 0) continue;

                if (code == "0")
                {
                    if (cur != null) { if (cur.Type == "MTEXT" || cur.Type == "TEXT") cur.Text = CleanMText(mtext.ToString()); target.Add(cur); }
                    cur = null; mtext.Clear();
                    string v = val.Trim();
                    if (v == "SECTION") { section = "?"; continue; }
                    if (v == "ENDSEC") { section = ""; continue; }
                    if (v == "BLOCK") { section = "BLOCK_DEF"; continue; }
                    if (v == "ENDBLK") { section = "BLOCKS"; continue; }

                    if (section == "BLOCKS" || section == "ENTITIES" || section == "BLOCK_DEF")
                    {
                        if (v == "TEXT" || v == "MTEXT" || v == "LINE" || v == "LWPOLYLINE" || v == "INSERT")
                        {
                            cur = new Raw { Type = v };
                            if (v == "INSERT") stats.Inserts++;
                        }
                        else if (v == "ACAD_TABLE") stats.Tables++;
                        else stats.Skipped++;
                    }
                    continue;
                }

                if (section == "?")
                {
                    if (code == "2")
                    {
                        section = val.Trim();
                        if (section == "ENTITIES") target = model;
                    }
                    continue;
                }
                if (section == "HEADER")
                {
                    if (code == "70" && dump.Units == 0) { int u; if (int.TryParse(val.Trim(), out u)) dump.Units = u; }
                    continue;
                }
                if (section == "BLOCK_DEF" && cur == null)
                {
                    if (code == "2") { var name = val.Trim(); if (!blocks.ContainsKey(name)) blocks[name] = new List<Raw>(); target = blocks[name]; }
                    continue;
                }
                if (section != "BLOCKS" && section != "ENTITIES" && section != "BLOCK_DEF") continue;
                if (cur == null) continue;

                switch (code)
                {
                    case "8": cur.Layer = val.Trim(); break;
                    case "2": if (cur.Type == "INSERT") cur.Name = val.Trim(); break;
                    case "10": if (cur.Type == "LWPOLYLINE") { cur.Poly = cur.Poly ?? new List<double[]>(); cur.Poly.Add(new[] { ParseD(val), 0.0 }); } else cur.X = ParseD(val); break;
                    case "20": if (cur.Type == "LWPOLYLINE" && cur.Poly != null && cur.Poly.Count > 0) cur.Poly[cur.Poly.Count - 1][1] = ParseD(val); else cur.Y = ParseD(val); break;
                    case "11": cur.X2 = ParseD(val); break;
                    case "21": cur.Y2 = ParseD(val); break;
                    case "40": cur.H = ParseD(val); break;
                    case "41": if (cur.Type == "INSERT") cur.Sx = ParseD(val); break;
                    case "42": if (cur.Type == "INSERT") cur.Sy = ParseD(val); break;
                    case "50": if (cur.Type == "INSERT") cur.Rot = ParseD(val); break;
                    case "1": mtext.Append(val); break;
                    case "3": if (cur.Type == "MTEXT") mtext.Append(val); break;
                }
            }
            if (cur != null) { if (cur.Type == "MTEXT" || cur.Type == "TEXT") cur.Text = CleanMText(mtext.ToString()); target.Add(cur); }

            // expand inserts
            foreach (var r in model) Emit(dump, r, 0, 0, 0, 0, 1, 1, blocks, stats);
            if (stats.Truncated) stats.Notes.Add("الرسم كبير جدًا — التوسيع اتوقف عند " + MaxEntities + " عنصر");
            if (stats.Inserts > 0)
                stats.Notes.Add("اتفك " + stats.BlocksExpanded + " بلوك من " + stats.Inserts + " (البلوكات اللي مش موجودة في الملف بتتخطى)");
            if (stats.Tables > 0)
                stats.Notes.Add("فيه " + stats.Tables + " جدول ACAD_TABLE — مش مقروء في النسخة دي");
            return dump;
        }

        private static void Emit(EntityDump dump, Raw r, int depth, double ox, double oy, double rot, double sx, double sy,
            Dictionary<string, List<Raw>> blocks, ReadStats stats)
        {
            if (dump.Texts.Count + dump.Lines.Count > MaxEntities) { stats.Truncated = true; return; }
            if (r.Type == "INSERT")
            {
                List<Raw> def;
                if (depth > 4 || !blocks.TryGetValue(r.Name, out def)) return;
                stats.BlocksExpanded++;
                double rad = (r.Rot + rot) * Math.PI / 180.0;
                double cs = Math.Cos(rad), sn = Math.Sin(rad);
                double nsx = sx * r.Sx, nsy = sy * r.Sy;
                // insert point of the nested block, expressed in the parent's coordinates
                double px = r.X * sx, py = r.Y * sy;
                double nx = ox + px * Math.Cos(rot * Math.PI / 180.0) - py * Math.Sin(rot * Math.PI / 180.0);
                double ny = oy + px * Math.Sin(rot * Math.PI / 180.0) + py * Math.Cos(rot * Math.PI / 180.0);
                foreach (var e in def) Emit(dump, e, depth + 1, nx, ny, r.Rot + rot, nsx, nsy, blocks, stats);
                return;
            }

            double T(double x, double y, out double yy)
            {
                double rad = rot * Math.PI / 180.0;
                double cs = Math.Cos(rad), sn = Math.Sin(rad);
                double xr = x * cs - y * sn;
                double yr = x * sn + y * cs;
                yy = oy + yr;
                return ox + xr;
            }

            if (r.Type == "TEXT" || r.Type == "MTEXT")
            {
                if (string.IsNullOrWhiteSpace(r.Text)) return;
                double yy;
                double xx = T(r.X, r.Y, out yy);
                dump.Texts.Add(new TextItem { Text = r.Text, X = xx, Y = yy, Height = Math.Abs(r.H * sy), Layer = r.Layer, Type = r.Type });
            }
            else if (r.Type == "LINE")
            {
                double y1, y2;
                double x1 = T(r.X, r.Y, out y1);
                double x2 = T(r.X2, r.Y2, out y2);
                dump.Lines.Add(new LineItem { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Layer = r.Layer });
            }
            else if (r.Type == "LWPOLYLINE" && r.Poly != null)
            {
                for (int k = 0; k + 1 < r.Poly.Count; k++)
                {
                    double ya, yb;
                    double xa = T(r.Poly[k][0], r.Poly[k][1], out ya);
                    double xb = T(r.Poly[k + 1][0], r.Poly[k + 1][1], out yb);
                    dump.Lines.Add(new LineItem { X1 = xa, Y1 = ya, X2 = xb, Y2 = yb, Layer = r.Layer });
                }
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
