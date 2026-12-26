using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AiCad.Core
{
    public static class Io
    {
        public static EntityDump DumpFromJson(JsonValue v)
        {
            var d = new EntityDump();
            if (v == null) return d;
            d.File = v["file"].AsString("");
            d.Units = (int)v["units"].AsDouble(4);
            foreach (var t in v["texts"].Items)
            {
                d.Texts.Add(new TextItem
                {
                    Text = t["text"].AsString(""),
                    X = t["x"].AsDouble(),
                    Y = t["y"].AsDouble(),
                    Height = t["h"].AsDouble(25),
                    Rotation = t["rot"].AsDouble(),
                    Layer = t["layer"].AsString(""),
                    Type = t["type"].AsString("TEXT")
                });
            }
            foreach (var l in v["lines"].Items)
            {
                d.Lines.Add(new LineItem
                {
                    X1 = l["x1"].AsDouble(), Y1 = l["y1"].AsDouble(),
                    X2 = l["x2"].AsDouble(), Y2 = l["y2"].AsDouble(),
                    Layer = l["layer"].AsString("")
                });
            }
            return d;
        }

        public static EntityDump ReadDump(string path)
        {
            return DumpFromJson(JsonValue.Parse(File.ReadAllText(path)));
        }

        public static JsonValue ResultToJson(AnalysisResult r)
        {
            var o = JsonValue.NewObject();
            o.Set("file", r.File);
            o.Set("status", r.Status);
            o.Set("settingsPath", r.SettingsPath);
            o.Set("textCount", r.TextCount);
            o.Set("lineCount", r.LineCount);
            var q = JsonValue.NewArray(); foreach (var s in r.PendingQuestions) q.Add(s); o.Set("pendingQuestions", q);
            var w = JsonValue.NewArray(); foreach (var s in r.Warnings) w.Add(s); o.Set("warnings", w);
            var lg = JsonValue.NewArray(); foreach (var s in r.Log) lg.Add(s); o.Set("log", lg);

            var beams = JsonValue.NewArray();
            foreach (var b in r.Beams)
            {
                var bo = JsonValue.NewObject();
                bo.Set("index", b.Index);
                bo.Set("mark", b.Mark);
                bo.Set("widthMm", b.WidthMm);
                bo.Set("depthMm", b.DepthMm);
                bo.Set("spanMm", b.SpanMm);
                bo.Set("spanFromTable", b.SpanFromTable);
                bo.Set("top", BarsJson(b.Top));
                bo.Set("bottom", BarsJson(b.Bottom));
                var st = JsonValue.NewObject();
                st.Set("diaMm", b.Stirrup.DiaMm); st.Set("spacingMm", b.Stirrup.SpacingMm); st.Set("parsed", b.Stirrup.Parsed);
                bo.Set("stirrup", st);
                bo.Set("notes", b.Notes);
                var bw = JsonValue.NewArray(); foreach (var s in b.Warnings) bw.Add(s); bo.Set("warnings", bw);
                beams.Add(bo);
            }
            o.Set("beams", beams);

            var bbs = JsonValue.NewArray();
            foreach (var b in r.Bbs)
            {
                var bo = JsonValue.NewObject();
                bo.Set("beam", b.Beam); bo.Set("position", b.Position);
                bo.Set("shapeCode", b.ShapeCode); bo.Set("shapeName", b.ShapeName);
                bo.Set("count", b.Count); bo.Set("diaMm", b.DiaMm);
                bo.Set("cutLengthMm", b.CutLengthMm); bo.Set("totalLengthM", b.TotalLengthM);
                bo.Set("weightKg", b.WeightKg); bo.Set("member", b.Member);
                bbs.Add(bo);
            }
            o.Set("bbs", bbs);

            var tot = JsonValue.NewObject();
            tot.Set("weightKg", r.TotalWeightKg);
            tot.Set("lengthM", r.TotalSteelLengthM);
            tot.Set("pieces", r.TotalBarPieces);
            o.Set("totals", tot);

            var dr = JsonValue.NewObject();
            var bnd = JsonValue.NewArray(); foreach (var v in r.Bounds) bnd.Add(v); dr.Set("bounds", bnd);
            var ents = JsonValue.NewArray();
            foreach (var e in r.Drawing)
            {
                var eo = JsonValue.NewObject();
                eo.Set("kind", e.Kind);
                if (e.Kind == "line") { eo.Set("x1", e.X1); eo.Set("y1", e.Y1); eo.Set("x2", e.X2); eo.Set("y2", e.Y2); }
                else if (e.Kind == "polyline")
                {
                    var pts = JsonValue.NewArray();
                    foreach (var p in e.Points) { var pa = JsonValue.NewArray(); pa.Add(p[0]); pa.Add(p[1]); pts.Add(pa); }
                    eo.Set("points", pts);
                }
                else if (e.Kind == "circle") { eo.Set("x", e.X1); eo.Set("y", e.Y1); eo.Set("r", e.Radius); }
                else { eo.Set("x", e.X1); eo.Set("y", e.Y1); eo.Set("text", e.Text); eo.Set("height", e.Height); eo.Set("align", e.Align); }
                ents.Add(eo);
            }
            dr.Set("entities", ents);
            o.Set("drawing", dr);
            return o;
        }

        private static JsonValue BarsJson(List<BarGroup> groups)
        {
            var a = JsonValue.NewArray();
            foreach (var g in groups)
            {
                var o = JsonValue.NewObject();
                o.Set("count", g.Count); o.Set("diaMm", g.DiaMm); o.Set("raw", g.Raw);
                a.Add(o);
            }
            return a;
        }

        public static Convention LoadConvention(string path, out bool existed)
        {
            existed = false;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new Convention();
            try
            {
                var c = Convention.FromJson(JsonValue.Parse(File.ReadAllText(path)));
                existed = true;
                return c;
            }
            catch (Exception)
            {
                return new Convention();
            }
        }

        public static void SaveConvention(string path, Convention c, string drawingFile)
        {
            var o = c.ToJson();
            o.Set("drawingFile", drawingFile ?? "");
            o.Set("savedAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, o.ToJson(true));
        }

        public static string SidecarPath(string drawingPath)
        {
            if (string.IsNullOrEmpty(drawingPath)) return "drawing.aicad.json";
            return drawingPath + ".aicad.json";
        }
    }
}
