using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using TXToolkit.Core;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;
using BulgeVertex = TXToolkit.Core.BulgeVertex;

namespace TXToolkit;

public static class CadHelpers
{
    public static AcadColor Aci(short index) => AcadColor.FromColorIndex(ColorMethod.ByAci, index);
    public static AcadColor Rgb(byte r, byte g, byte b) => AcadColor.FromRgb(r, g, b);
    public static AcadColor Rgb((byte R, byte G, byte B) c) => AcadColor.FromRgb(c.R, c.G, c.B);
    public static AcadColor ZoneColor(int colorIndex)
    {
        var pc = LiveLinkCalculator.GetPillColor(colorIndex);
        // AI:slightly brighter saturation/lightness on CAD canvas for readability on dark & light backgrounds
        var (r, g, b) = LiveLinkCalculator.HslToRgb(pc.Hue, 0.78, 0.50);
        return AcadColor.FromRgb(r, g, b);
    }

    public static ObjectId EnsureLayer(Database db, Transaction tr, string name, short aciColor = 7, string linetype = "Continuous")
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(name)) return lt[name];
        var ltypeId = EnsureLinetype(db, tr, linetype);
        lt.UpgradeOpen();
        var rec = new LayerTableRecord
        {
            Name = name,
            Color = Aci(aciColor),
            LinetypeObjectId = ltypeId,
            IsPlottable = name != Constants.FloorsLayer
        };
        var id = lt.Add(rec);
        tr.AddNewlyCreatedDBObject(rec, true);
        return id;
    }

    public static void EnsureAllManagedLayers(Database db, Transaction tr)
    {
        EnsureLayer(db, tr, Constants.DefaultLayer, Constants.AciWhite);
        EnsureLayer(db, tr, Constants.FloorsLayer, Constants.AciFloor, Constants.Cat6LinetypeName);
        EnsureLayer(db, tr, Constants.PirCoverageLayer, Constants.AciWhite);
    }

    public static bool IsLayerOff(Database db, Transaction tr, string name)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (!lt.Has(name)) return false;
        var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
        return rec.IsOff;
    }

    public static void SetLayerOff(Database db, Transaction tr, string name, bool isOff)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (!lt.Has(name)) return;
        var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
        if (rec.IsOff == isOff) return;
        rec.UpgradeOpen();
        rec.IsOff = isOff;
    }

    public static void SetManagedLayersLocked(Database db, Transaction tr, bool locked)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (var name in Constants.ManagedLayers)
        {
            if (!lt.Has(name)) continue;
            var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
            if (rec.IsLocked == locked) continue;
            rec.UpgradeOpen();
            rec.IsLocked = locked;
        }
    }

    public static Dictionary<string, bool> TemporarilyUnlockManagedLayers(Database db, Transaction tr)
    {
        var prev = new Dictionary<string, bool>();
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (var name in Constants.ManagedLayers)
        {
            if (!lt.Has(name)) continue;
            var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
            prev[name] = rec.IsLocked;
            if (rec.IsLocked) { rec.UpgradeOpen(); rec.IsLocked = false; }
        }
        return prev;
    }

    public static void RestoreLayerLocks(Database db, Transaction tr, Dictionary<string, bool> prev)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (var (name, wasLocked) in prev)
        {
            if (!lt.Has(name)) continue;
            var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
            if (rec.IsLocked != wasLocked) { rec.UpgradeOpen(); rec.IsLocked = wasLocked; }
        }
    }

    public static ObjectId EnsureLinetype(Database db, Transaction tr, string name)
    {
        var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
        if (ltt.Has(name)) return ltt[name];
        if (name.Equals(Constants.Cat6LinetypeName, StringComparison.OrdinalIgnoreCase))
        {
            ltt.UpgradeOpen();
            var rec = new LinetypeTableRecord
            {
                Name = Constants.Cat6LinetypeName,
                AsciiDescription = "CAT6 dashed",
                PatternLength = 5.0,
                NumDashes = 2
            };
            rec.SetDashLengthAt(0, 3.0);
            rec.SetDashLengthAt(1, -2.0);
            var id = ltt.Add(rec);
            tr.AddNewlyCreatedDBObject(rec, true);
            return id;
        }
        try { db.LoadLineTypeFile(name, "acadiso.lin"); } catch { }
        return ltt.Has(name) ? ltt[name] : ltt["Continuous"];
    }

    public static ObjectId EnsureArialTextStyle(Database db, Transaction tr)
    {
        var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
        if (tst.Has(Constants.ArialStyleName)) return tst[Constants.ArialStyleName];
        tst.UpgradeOpen();
        var rec = new TextStyleTableRecord
        {
            Name = Constants.ArialStyleName,
            Font = new FontDescriptor("Arial", false, false, 0, 0)
        };
        var id = tst.Add(rec);
        tr.AddNewlyCreatedDBObject(rec, true);
        return id;
    }

    public static AcadPolyline CreatePolyline(IReadOnlyList<BulgeVertex> verts, bool closed, string layer, AcadColor color, double constantWidth = 0)
    {
        var pl = new AcadPolyline(verts.Count) { Layer = layer, Color = color, Closed = closed };
        for (int i = 0; i < verts.Count; i++)
            pl.AddVertexAt(i, new Point2d(verts[i].X, verts[i].Y), verts[i].Bulge, constantWidth, constantWidth);
        if (constantWidth > 0) pl.ConstantWidth = constantWidth;
        return pl;
    }

    public static AcadPolyline CreateRectPolyline(Pt2 a, Pt2 b, string layer, AcadColor color, double constantWidth = 0)
    {
        double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X);
        double y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
        return CreatePolyline(new[]
        {
            new BulgeVertex(x0, y0),
            new BulgeVertex(x1, y0),
            new BulgeVertex(x1, y1),
            new BulgeVertex(x0, y1)
        }, true, layer, color, constantWidth);
    }

    public static AcadPolyline CreateRoundedRectPolyline(Pt2 center, double width, double height, double cornerRadius, string layer, AcadColor color, double constantWidth = 0) =>
        CreatePolyline(Geometry2D.BuildRoundedRect(center, width, height, cornerRadius), true, layer, color, constantWidth);

    public static Hatch? CreateSolidHatch(ObjectId boundaryLoopId, string layer, AcadColor color, BlockTableRecord owner, Transaction tr)
    {
        try
        {
            var hatch = new Hatch { Layer = layer, Color = color };
            owner.AppendEntity(hatch);
            tr.AddNewlyCreatedDBObject(hatch, true);
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            hatch.Associative = false;
            hatch.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection { boundaryLoopId });
            hatch.EvaluateHatch(true);
            return hatch;
        }
        catch { return null; }
    }

    public static void MoveToTop(BlockTableRecord owner, Transaction tr, params ObjectId[] ids)
    {
        try
        {
            var dot = (DrawOrderTable)tr.GetObject(owner.DrawOrderTableId, OpenMode.ForWrite);
            dot.MoveToTop(new ObjectIdCollection(ids));
        }
        catch { }
    }

    public static void MoveToBottom(BlockTableRecord owner, Transaction tr, params ObjectId[] ids)
    {
        try
        {
            var dot = (DrawOrderTable)tr.GetObject(owner.DrawOrderTableId, OpenMode.ForWrite);
            dot.MoveToBottom(new ObjectIdCollection(ids));
        }
        catch { }
    }

    public static List<Pt2> PolylineToPolygon(AcadPolyline pl)
    {
        var verts = new List<BulgeVertex>(pl.NumberOfVertices);
        for (int i = 0; i < pl.NumberOfVertices; i++)
        {
            var p = pl.GetPoint2dAt(i);
            verts.Add(new BulgeVertex(p.X, p.Y, pl.GetBulgeAt(i)));
        }
        return Geometry2D.TessellateClosedPolyline(verts);
    }

    public static BBox2 PolylineBounds(AcadPolyline pl) => Geometry2D.GetBounds(PolylineToPolygon(pl));

    public static bool IsEntityOnModelSpace(Entity ent, Database db, Transaction tr)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        return ent.OwnerId == bt[BlockTableRecord.ModelSpace];
    }

    public static void ZoomToBounds(Editor ed, BBox2 bb, double padFactor = 1.25)
    {
        try
        {
            if (bb.IsEmpty) return;
            double w = Math.Max(1000, bb.Width) * padFactor;
            double h = Math.Max(1000, bb.Height) * padFactor;
            using var view = ed.GetCurrentView();
            double aspect = view.Height > 1e-6 ? view.Width / view.Height : 1.6;
            view.Height = Math.Max(h, w / aspect);
            view.Width = view.Height * aspect;
            view.CenterPoint = new Point2d(bb.Center.X, bb.Center.Y);
            ed.SetCurrentView(view);
        }
        catch { }
    }

    public static bool IsMillimeters(Database db) => db.Insunits == UnitsValue.Millimeters;

    public static string UnitsDisplayName(UnitsValue u) => u switch
    {
        UnitsValue.Millimeters => "Millimeters (mm)",
        UnitsValue.Centimeters => "Centimeters (cm)",
        UnitsValue.Meters => "Meters (m)",
        UnitsValue.Inches => "Inches (in)",
        UnitsValue.Feet => "Feet (ft)",
        UnitsValue.Undefined => "Unitless (treated as mm)",
        _ => u.ToString()
    };

    public static void SafeErase(Transaction tr, ObjectId id)
    {
        try
        {
            if (id.IsNull || !id.IsValid || id.IsErased || id.IsEffectivelyErased) return;
            var obj = tr.GetObject(id, OpenMode.ForWrite, false, true);
            if (obj != null && !obj.IsDisposed && !obj.IsErased) obj.Erase(true);
        }
        catch { }
    }

    public static void EraseByTagPrefix(Database db, Transaction tr, string tagPrefix)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var toErase = new List<ObjectId>();
        foreach (ObjectId oid in ms)
        {
            if (oid.IsErased || oid.IsEffectivelyErased) continue;
            var obj = tr.GetObject(oid, OpenMode.ForRead, false);
            var tag = CadStorage.GetTag(obj);
            if (tag != null && tag.StartsWith(tagPrefix, StringComparison.Ordinal))
                toErase.Add(oid);
        }
        foreach (var id in toErase) SafeErase(tr, id);
    }

    public static void EnableTransparencyDisplay()
    {
        try
        {
            var cur = Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("TRANSPARENCYDISPLAY");
            if (cur is short s && s == 0)
                Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("TRANSPARENCYDISPLAY", (short)1);
        }
        catch { }
    }

    public static string GetEffectiveBlockName(BlockReference br, Transaction tr)
    {
        var btrId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
        if (btrId.IsNull) return br.Name;
        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
        return btr.Name;
    }

    public static Pt2 GetEntityAnchor(Entity ent)
    {
        switch (ent)
        {
            case BlockReference br:
                return new Pt2(br.Position.X, br.Position.Y);
            case DBText t:
                var tp = t.Justify == AttachmentPoint.BaseLeft ? t.Position : t.AlignmentPoint;
                return new Pt2(tp.X, tp.Y);
            case MText mt:
                return new Pt2(mt.Location.X, mt.Location.Y);
            default:
                try
                {
                    var ext = ent.GeometricExtents;
                    return new Pt2((ext.MinPoint.X + ext.MaxPoint.X) * 0.5, (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5);
                }
                catch { return default; }
        }
    }

    public static List<string> ExtractEntityRefTokens(Entity ent, Transaction tr)
    {
        var list = new List<string>();
        switch (ent)
        {
            case DBText t when !string.IsNullOrWhiteSpace(t.TextString):
                list.Add(ReferenceClassifier.CleanText(t.TextString));
                break;
            case MText mt when !string.IsNullOrWhiteSpace(mt.Text):
                foreach (var line in mt.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var c = ReferenceClassifier.CleanText(line);
                    if (!string.IsNullOrEmpty(c)) list.Add(c);
                }
                break;
            case BlockReference br:
                foreach (ObjectId attId in br.AttributeCollection)
                {
                    if (attId.IsErased) continue;
                    var att = (AttributeReference)tr.GetObject(attId, OpenMode.ForRead);
                    if (string.IsNullOrWhiteSpace(att.TextString)) continue;
                    var tag = att.Tag.ToUpperInvariant();
                    if (tag is "REF" or "TYPE" or "TAG" or "MARK" or "CODE" or "ID" or "FITTING" or "LUMINAIRE" or "REFERENCE" or "NAME" or "LABEL")
                        list.Add(ReferenceClassifier.CleanText(att.TextString));
                }
                var bname = GetEffectiveBlockName(br, tr);
                if (!bname.StartsWith('*'))
                {
                    var cleanName = ReferenceClassifier.CleanText(bname);
                    if (!string.IsNullOrEmpty(cleanName) && ReferenceClassifier.IsCandidateRef(cleanName, out _))
                        list.Add(cleanName);
                }
                break;
        }
        return list;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hWnd);

    // AI:prevents AutoCAD crosshair/Windows-cursor separation after entering text in a docked PaletteSet
    public static void ReturnFocusToDrawing(Document? doc = null)
    {
        try { System.Windows.Input.Keyboard.ClearFocus(); } catch { }
        try { Autodesk.AutoCAD.ApplicationServices.Application.MainWindow.Focus(); } catch { }
        try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
        try
        {
            if (doc != null && !doc.IsDisposed && doc.Window != null && doc.Window.Handle != IntPtr.Zero)
                SetFocus(doc.Window.Handle);
        }
        catch { }
    }

    public static void SendCommand(Document doc, string cmd, bool activate = true)
    {
        if (doc == null || doc.IsDisposed) return;
        string s = cmd.EndsWith(' ') || cmd.EndsWith('\n') ? cmd : cmd + " ";
        doc.SendStringToExecute(s, activate, false, false);
    }

    public static void SendCommandToViewport(Document doc, string cmd, bool cancelCurrent = false)
    {
        if (doc == null || doc.IsDisposed) return;
        ReturnFocusToDrawing(doc);
        string prefix = cancelCurrent ? "\x03\x03" : "";
        SendCommand(doc, prefix + cmd, activate: true);
    }
}
