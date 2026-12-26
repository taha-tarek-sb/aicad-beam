using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AiCad.Core;

namespace AiCad.AutoCad
{
    /// <summary>
    /// The AutoCAD side is a thin adapter: it reads TEXT/MTEXT/TABLE/LINE geometry out of the
    /// drawing into AiCad.Core's neutral model, and writes the shop drawing back as native
    /// entities. All parsing, bar-schedule maths and layout live in AiCad.Core, which is
    /// tested head-less (tests/AiCad.Tests and tools/dxf_probe.py).
    /// </summary>
    public static class BeamAgentCommands
    {
        [CommandMethod("AICADBEAM")]
        public static void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            EntityDump dump = ReadDrawing(doc, db);
            if (dump.Texts.Count == 0)
            {
                ed.WriteMessage("\n[AICAD] مفيش نصوص في الرسم — تأكد إنك في اللوحة الصح.");
                return;
            }

            string sidecar = SidecarPath(db);
            bool existed;
            Convention conv = Io.LoadConvention(sidecar, out existed);
            if (!existed)
            {
                conv = AskConvention(ed);
                Io.SaveConvention(sidecar, conv, db.Filename);
                ed.WriteMessage("\n[AICAD] اتسجلت إعدادات اللوحة في: " + sidecar);
            }

            AnalysisResult res = Analyzer.Run(dump, conv, sidecar, true);
            PrintReport(ed, res);
            if (res.Beams.Count == 0) return;

            PromptPointResult pr = ed.GetPoint("\nاضغط نقطة الركن العلوي الأيسر للشوب دروينج: ");
            if (pr.Status != PromptStatus.OK) return;

            ObjectIdCollection ids = DrawResult(doc, db, res, pr.Value);
            ed.WriteMessage("\n[AICAD] اترسم " + ids.Count + " عنصر. استخدم UNDO لو عايز ترجع.");
        }

        [CommandMethod("AICADBEAMSETUP")]
        public static void Setup()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Convention conv = AskConvention(doc.Editor);
            string sidecar = SidecarPath(doc.Database);
            Io.SaveConvention(sidecar, conv, doc.Database.Filename);
            doc.Editor.WriteMessage("\n[AICAD] الإعدادات اتحفظت: " + sidecar);
        }

        [CommandMethod("AICADBEAMCHECK")]
        public static void Check()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            EntityDump dump = ReadDrawing(doc, doc.Database);
            bool existed;
            Convention conv = Io.LoadConvention(SidecarPath(doc.Database), out existed);
            AnalysisResult res = Analyzer.Run(dump, conv, SidecarPath(doc.Database), true);
            PrintReport(doc.Editor, res);
        }

        private static string SidecarPath(Database db)
        {
            string file = db.Filename;
            if (string.IsNullOrEmpty(file)) file = Path.Combine(Path.GetTempPath(), "drawing.dwg");
            return Io.SidecarPath(file);
        }

        private static Convention AskConvention(Editor ed)
        {
            var conv = new Convention();

            var opt = new PromptKeywordOptions("\nمقاسات الكمرات من الجدول [T] ولا من البلان بالـtags [P]?");
            opt.Keywords.Add("T"); opt.Keywords.Add("P");
            opt.Keywords.Default = "T"; opt.AllowNone = true;
            var r = ed.GetKeywords(opt);
            if (r.Status == PromptStatus.OK) conv.DimensionsSource = r.StringResult == "P" ? "plan" : "table";

            opt = new PromptKeywordOptions("\nالتسليح من الجدول [T] ولا محسوب من الأحمال [C]?");
            opt.Keywords.Add("T"); opt.Keywords.Add("C");
            opt.Keywords.Default = "T"; opt.AllowNone = true;
            r = ed.GetKeywords(opt);
            if (r.Status == PromptStatus.OK) conv.ReinforcementSource = r.StringResult == "C" ? "computed" : "table";

            opt = new PromptKeywordOptions("\nوحدة المقاسات في الجدول: تلقائي [A] / سم [C] / مم [M]?");
            opt.Keywords.Add("A"); opt.Keywords.Add("C"); opt.Keywords.Add("M");
            opt.Keywords.Default = "A"; opt.AllowNone = true;
            r = ed.GetKeywords(opt);
            if (r.Status == PromptStatus.OK)
                conv.Units = r.StringResult == "C" ? "cm" : r.StringResult == "M" ? "mm" : "auto";

            var pdo = new PromptDoubleOptions("\nبحر الكمرة الافتراضي لو مش مكتوب (مم):");
            pdo.DefaultValue = conv.DefaultSpanMm; pdo.AllowNone = true;
            var pd = ed.GetDouble(pdo);
            if (pd.Status == PromptStatus.OK) conv.DefaultSpanMm = pd.Value;

            opt = new PromptKeywordOptions("\nالنص العربي في الشوب دروينج: منطقي [L] ولا معكوس لعرض أوتوكاد [V]?");
            opt.Keywords.Add("L"); opt.Keywords.Add("V");
            opt.Keywords.Default = "L"; opt.AllowNone = true;
            r = ed.GetKeywords(opt);
            if (r.Status == PromptStatus.OK) conv.ArabicText = r.StringResult == "V" ? "visual" : "logical";

            return conv;
        }

        private static EntityDump ReadDrawing(Document doc, Database db)
        {
            var dump = new EntityDump { File = Path.GetFileName(db.Filename ?? "drawing.dwg") };
            var ids = new List<ObjectId>();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId btrId in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (!btr.IsLayout) continue;
                    foreach (ObjectId id in btr) ids.Add(id);
                }
                foreach (ObjectId id in ids)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    if (ent != null) ReadEntity(tr, ent, dump, 0);
                }
                tr.Commit();
            }
            return dump;
        }

        private static void ReadEntity(Transaction tr, Entity ent, EntityDump dump, int depth)
        {
            if (depth > 2) return;
            if (ent is DBText dt)
            {
                dump.Texts.Add(new TextItem
                {
                    Text = dt.TextString, X = dt.Position.X, Y = dt.Position.Y,
                    Height = dt.Height, Rotation = dt.Rotation, Layer = dt.Layer, Type = "TEXT"
                });
            }
            else if (ent is MText mt)
            {
                dump.Texts.Add(new TextItem
                {
                    Text = mt.Text, X = mt.Location.X, Y = mt.Location.Y,
                    Height = mt.TextHeight, Rotation = mt.Rotation, Layer = mt.Layer, Type = "MTEXT"
                });
            }
            else if (ent is Line ln)
            {
                dump.Lines.Add(new LineItem
                {
                    X1 = ln.StartPoint.X, Y1 = ln.StartPoint.Y,
                    X2 = ln.EndPoint.X, Y2 = ln.EndPoint.Y, Layer = ln.Layer
                });
            }
            else if (ent is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices - 1; i++)
                {
                    Point3d a = pl.GetPoint3dAt(i), b = pl.GetPoint3dAt(i + 1);
                    dump.Lines.Add(new LineItem { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Layer = pl.Layer });
                }
            }
            else if (ent is Autodesk.AutoCAD.DatabaseServices.Table tbl)
            {
                // A real ACAD_TABLE keeps its cells as text; convert each cell to a positioned
                // text so the same table reader works for TABLE, TEXT and MTEXT schedules.
                double y = tbl.Position.Y;
                for (int r = 0; r < tbl.Rows.Count; r++)
                {
                    double x = tbl.Position.X;
                    double rowH = tbl.Rows[r].Height;
                    for (int c = 0; c < tbl.Columns.Count; c++)
                    {
                        double colW = tbl.Columns[c].Width;
                        string text = tbl.Cells[r, c].TextString;
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            dump.Texts.Add(new TextItem
                            {
                                Text = text, X = x + colW * 0.1, Y = y - rowH * 0.75,
                                Height = Math.Max(10.0, rowH * 0.35), Layer = tbl.Layer, Type = "TABLE"
                            });
                        }
                        x += colW;
                    }
                    y -= rowH;
                }
            }
            else if (ent is BlockReference br)
            {
                foreach (ObjectId attId in br.AttributeCollection)
                {
                    var att = tr.GetObject(attId, OpenMode.ForRead, false) as AttributeReference;
                    if (att == null || string.IsNullOrWhiteSpace(att.TextString)) continue;
                    dump.Texts.Add(new TextItem
                    {
                        Text = att.TextString, X = att.Position.X, Y = att.Position.Y,
                        Height = att.Height, Layer = att.Layer, Type = "ATTRIB"
                    });
                }
                var btr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead, false) as BlockTableRecord;
                if (btr != null)
                {
                    foreach (ObjectId id in btr)
                    {
                        var nested = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                        if (nested != null) ReadEntity(tr, nested, dump, depth + 1);
                    }
                }
            }
        }

        private static ObjectIdCollection DrawResult(Document doc, Database db, AnalysisResult res, Point3d origin)
        {
            var created = new ObjectIdCollection();
            double ox = origin.X - res.Bounds[0];
            double oy = origin.Y - res.Bounds[3];

            using (DocumentLock dl = doc.LockDocument())
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var space = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                ObjectId layerId = EnsureLayer(tr, db, "AICAD");

                foreach (DrawEnt e in res.Drawing)
                {
                    Entity ent = null;
                    if (e.Kind == "line")
                    {
                        ent = new Line(new Point3d(e.X1 + ox, e.Y1 + oy, 0), new Point3d(e.X2 + ox, e.Y2 + oy, 0));
                    }
                    else if (e.Kind == "polyline")
                    {
                        var pl = new Polyline();
                        for (int i = 0; i < e.Points.Count; i++)
                            pl.AddVertexAt(i, new Point2d(e.Points[i][0] + ox, e.Points[i][1] + oy), 0, 0, 0);
                        ent = pl;
                    }
                    else if (e.Kind == "circle")
                    {
                        ent = new Circle(new Point3d(e.X1 + ox, e.Y1 + oy, 0), Vector3d.ZAxis, e.Radius);
                    }
                    else if (e.Kind == "text")
                    {
                        var t = new DBText
                        {
                            TextString = e.Text,
                            Height = e.Height,
                            Position = new Point3d(e.X1 + ox, e.Y1 + oy, 0)
                        };
                        if (e.Align == "center") { t.HorizontalMode = TextHorizontalMode.TextCenter; t.AlignmentPoint = t.Position; }
                        else if (e.Align == "right") { t.HorizontalMode = TextHorizontalMode.TextRight; t.AlignmentPoint = t.Position; }
                        ent = t;
                    }
                    if (ent == null) continue;
                    ent.LayerId = layerId;
                    created.Add(space.AppendEntity(ent));
                    tr.AddNewlyCreatedDBObject(ent, true);
                }
                tr.Commit();
            }
            return created;
        }

        private static ObjectId EnsureLayer(Transaction tr, Database db, string name)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name)) return lt[name];
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord { Name = name };
            ObjectId id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
            return id;
        }

        private static void PrintReport(Editor ed, AnalysisResult res)
        {
            var sb = new StringBuilder();
            sb.Append("\n[AICAD] الحالة: ").Append(res.Status);
            sb.Append(" · كمرات: ").Append(res.Beams.Count);
            sb.Append(" · وزن الحديد: ").Append(Format.Kg(res.TotalWeightKg)).Append(" كجم");
            foreach (string w in res.Warnings) sb.Append("\n  ! ").Append(w);
            if (res.PendingQuestions.Count > 0)
            {
                sb.Append("\n[AICAD] أول مرة على اللوحة دي — الأسئلة:");
                foreach (string q in res.PendingQuestions) sb.Append("\n  - ").Append(q);
            }
            ed.WriteMessage(sb.ToString());
        }
    }
}
