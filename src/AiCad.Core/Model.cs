using System;
using System.Collections.Generic;
using System.Globalization;

namespace AiCad.Core
{
    public sealed class TextItem
    {
        public string Text = "";
        public double X;
        public double Y;
        public double Height = 25;
        public double Rotation;
        public string Layer = "";
        public string Type = "TEXT";
    }

    public sealed class LineItem
    {
        public double X1, Y1, X2, Y2;
        public string Layer = "";
    }

    public sealed class EntityDump
    {
        public string File = "";
        public int Units = 4; // DXF $INSUNITS: 4 = mm
        public List<TextItem> Texts = new List<TextItem>();
        public List<LineItem> Lines = new List<LineItem>();
    }

    public sealed class BarGroup
    {
        public int Count;
        public double DiaMm;
        public string Raw = "";
        public override string ToString() { return Count.ToString(CultureInfo.InvariantCulture) + "T" + Format.Dia(DiaMm); }
    }

    public sealed class StirrupSpec
    {
        public double DiaMm = 8;
        public double SpacingMm = 150;
        public string Raw = "";
        public bool Parsed;
        public override string ToString() { return "T" + Format.Dia(DiaMm) + "@" + Format.Num(SpacingMm / 10.0); }
    }

    public sealed class BeamRow
    {
        public int Index;
        public string Mark = "";
        public double WidthMm;
        public double DepthMm;
        public double SpanMm;          // 0 = unknown
        public bool SpanFromTable;
        public List<BarGroup> Top = new List<BarGroup>();
        public List<BarGroup> Bottom = new List<BarGroup>();
        public StirrupSpec Stirrup = new StirrupSpec();
        public string Notes = "";
        public int SourceRow = -1;
        public List<string> CellTexts = new List<string>();
        public List<string> Warnings = new List<string>();
    }

    public sealed class BbsRow
    {
        public string Beam = "";
        public string Position = "";   // علوي / سفلي / كانة
        public string ShapeCode = "";
        public string ShapeName = "";
        public int Count;
        public double DiaMm;
        public double CutLengthMm;
        public double TotalLengthM;
        public double WeightKg;
        public string Member = "";     // e.g. "B1 top 2T16"
    }

    public sealed class DrawEnt
    {
        public string Kind = "line"; // line | polyline | circle | text
        public double X1, Y1, X2, Y2;
        public double Radius;
        public List<double[]> Points = new List<double[]>();
        public string Text = "";
        public double Height = 25;
        public string Layer = "AICAD";
        public string Align = "left"; // left | center | right
    }

    public sealed class ScheduleCell
    {
        public string Text = "";
        public double X, Y, Height;
    }

    public sealed class ScheduleTable
    {
        public int HeaderRowIndex = -1;
        public double HeaderY;
        public List<List<ScheduleCell>> Rows = new List<List<ScheduleCell>>();
        public Dictionary<string, int> ColumnIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<string> HeaderTexts = new List<string>();
        public List<double> HeaderX = new List<double>();
        public List<string> DetectedRoles = new List<string>();
    }

    public sealed class Convention
    {
        public int Version = 1;
        public string DimensionsSource = "table";       // table | plan
        public string ReinforcementSource = "table";    // table | computed
        public string Units = "auto";                   // auto | cm | mm
        public double DefaultSpanMm = 6000;
        public double CoverMm = 25;
        public double AnchorageFactor = 40;             // × bar diameter
        public string ArabicText = "logical";           // logical | visual
        public string DefaultStirrup = "T8@15";
        public double EndCoverMm = 25;
        public string Project = "";

        public JsonValue ToJson()
        {
            var o = JsonValue.NewObject();
            o.Set("version", Version);
            o.Set("dimensionsSource", DimensionsSource);
            o.Set("reinforcementSource", ReinforcementSource);
            o.Set("units", Units);
            o.Set("defaultSpanMm", DefaultSpanMm);
            o.Set("coverMm", CoverMm);
            o.Set("anchorageFactor", AnchorageFactor);
            o.Set("arabicText", ArabicText);
            o.Set("defaultStirrup", DefaultStirrup);
            o.Set("endCoverMm", EndCoverMm);
            o.Set("project", Project);
            return o;
        }

        public static Convention FromJson(JsonValue v)
        {
            var c = new Convention();
            if (v == null || v.Kind != JsonKind.Object) return c;
            if (v.Has("dimensionsSource")) c.DimensionsSource = v["dimensionsSource"].AsString(c.DimensionsSource);
            if (v.Has("reinforcementSource")) c.ReinforcementSource = v["reinforcementSource"].AsString(c.ReinforcementSource);
            if (v.Has("units")) c.Units = v["units"].AsString(c.Units);
            if (v.Has("defaultSpanMm")) c.DefaultSpanMm = v["defaultSpanMm"].AsDouble(c.DefaultSpanMm);
            if (v.Has("coverMm")) c.CoverMm = v["coverMm"].AsDouble(c.CoverMm);
            if (v.Has("anchorageFactor")) c.AnchorageFactor = v["anchorageFactor"].AsDouble(c.AnchorageFactor);
            if (v.Has("arabicText")) c.ArabicText = v["arabicText"].AsString(c.ArabicText);
            if (v.Has("defaultStirrup")) c.DefaultStirrup = v["defaultStirrup"].AsString(c.DefaultStirrup);
            if (v.Has("endCoverMm")) c.EndCoverMm = v["endCoverMm"].AsDouble(c.EndCoverMm);
            if (v.Has("project")) c.Project = v["project"].AsString(c.Project);
            if (v.Has("version")) c.Version = (int)v["version"].AsDouble(1);
            return c;
        }

        /// <summary>Questions the tool must ask once per file when no sidecar exists.</summary>
        public static List<string> FirstRunQuestions()
        {
            var q = new List<string>();
            q.Add("المقاسات (العرض/العمق) تتقرأ من جدول الكمرات ولا من البلان بالـtags؟");
            q.Add("التسليح موجود في الجدول ولا محسوب من الأحمال؟");
            q.Add("وحدة المقاسات في الجدول: سم ولا مم؟");
            q.Add("بحر الكمرة لو مش مكتوب في الجدول: كام مم؟");
            q.Add("النص العربي في الرسم يتكتب منطقي ولا معكوس لعرض أوتوكاد؟");
            return q;
        }
    }

    public sealed class AnalysisResult
    {
        public string File = "";
        public string Status = "ok"; // ok | needs-convention | error
        public string SettingsPath = "";
        public List<string> PendingQuestions = new List<string>();
        public List<BeamRow> Beams = new List<BeamRow>();
        public List<BbsRow> Bbs = new List<BbsRow>();
        public List<string> Warnings = new List<string>();
        public List<string> Log = new List<string>();
        public double TotalWeightKg;
        public double TotalBarPieces;
        public double TotalSteelLengthM;
        public List<DrawEnt> Drawing = new List<DrawEnt>();
        public double[] Bounds = new double[] { 0, 0, 0, 0 };
        public int TextCount;
        public int LineCount;
        public bool UsedSyntheticData;
    }

    public static class Format
    {
        public static string Num(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9) return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        public static string Dia(double d)
        {
            return Num(d);
        }

        public static string Kg(double v)
        {
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
