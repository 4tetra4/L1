using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using TXToolkit.Core;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;
using BulgeVertex = TXToolkit.Core.BulgeVertex;

namespace TXToolkit;

public static class CadBlocks
{
    public static ObjectId EnsurePb4Block(Database db, Transaction tr)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        BlockTableRecord btr;
        ObjectId btrId;
        if (bt.Has(Constants.BlockPb4))
        {
            btrId = bt[Constants.BlockPb4];
            btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            // AI:upgrade legacy 120x120 PB4 block definitions in place to 200x200
            bool needsUpgrade = true;
            try
            {
                var ext = new Extents3d();
                foreach (ObjectId oid in btr)
                {
                    if (oid.IsErased) continue;
                    if (tr.GetObject(oid, OpenMode.ForRead, false) is Entity ent)
                        ext.AddExtents(ent.GeometricExtents);
                }
                if (ext.MaxPoint.X - ext.MinPoint.X >= Constants.Pb4SizeMm - 5.0)
                    needsUpgrade = false;
            }
            catch { needsUpgrade = true; }
            if (!needsUpgrade) return btrId;
            btr.UpgradeOpen();
            var oldIds = new List<ObjectId>();
            foreach (ObjectId oid in btr) oldIds.Add(oid);
            foreach (var oid in oldIds) CadHelpers.SafeErase(tr, oid);
        }
        else
        {
            btr = new BlockTableRecord { Name = Constants.BlockPb4, Origin = Point3d.Origin };
            bt.UpgradeOpen();
            btrId = bt.Add(btr);
            tr.AddNewlyCreatedDBObject(btr, true);
        }

        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        var bgColor = CadHelpers.Aci(Constants.AciPb4);
        var pl = CadHelpers.CreateRoundedRectPolyline(new Pt2(0, 0), Constants.Pb4SizeMm, Constants.Pb4SizeMm, Constants.Pb4CornerRadiusMm, "0", bgColor, 0);
        var plId = btr.AppendEntity(pl);
        tr.AddNewlyCreatedDBObject(pl, true);

        CadHelpers.CreateSolidHatch(plId, "0", bgColor, btr, tr);

        var txt = new DBText
        {
            TextString = "PB4",
            Height = Constants.Pb4TextHeightMm,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            Justify = AttachmentPoint.MiddleCenter,
            AlignmentPoint = Point3d.Origin,
            Position = Point3d.Origin
        };
        txt.AdjustAlignment(db);
        var txtId = btr.AppendEntity(txt);
        tr.AddNewlyCreatedDBObject(txt, true);

        CadHelpers.MoveToTop(btr, tr, txtId);
        return btrId;
    }

    public static ObjectId EnsureCircleLabelBlock(Database db, Transaction tr, string blockName, AcadColor fillColor)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (bt.Has(blockName)) return bt[blockName];
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        var btr = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin };
        bt.UpgradeOpen();
        var btrId = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);

        var circ = new Circle(Point3d.Origin, Vector3d.ZAxis, Constants.LabelCircleRadiusMm)
        {
            Layer = "0",
            Color = fillColor
        };
        var cId = btr.AppendEntity(circ);
        tr.AddNewlyCreatedDBObject(circ, true);
        CadHelpers.CreateSolidHatch(cId, "0", fillColor, btr, tr);

        var att = new AttributeDefinition
        {
            Tag = "ADDR",
            Prompt = "DALI Address",
            TextString = "1",
            Height = 36.0,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            Justify = AttachmentPoint.MiddleCenter,
            AlignmentPoint = Point3d.Origin,
            Position = Point3d.Origin,
            LockPositionInBlock = true
        };
        att.AdjustAlignment(db);
        var attId = btr.AppendEntity(att);
        tr.AddNewlyCreatedDBObject(att, true);
        CadHelpers.MoveToTop(btr, tr, attId);
        return btrId;
    }

    public static ObjectId EnsureSensorLabelBlock(Database db, Transaction tr)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (bt.Has(Constants.BlockLblSensor)) return bt[Constants.BlockLblSensor];
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        var btr = new BlockTableRecord { Name = Constants.BlockLblSensor, Origin = Point3d.Origin };
        bt.UpgradeOpen();
        var btrId = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);

        var fill = CadHelpers.Aci(Constants.AciSensor);
        var pl = CadHelpers.CreateRoundedRectPolyline(new Pt2(0, 0), Constants.SensorLabelWidthMm, Constants.SensorLabelHeightMm, Constants.SensorLabelCornerMm, "0", fill);
        var plId = btr.AppendEntity(pl);
        tr.AddNewlyCreatedDBObject(pl, true);
        CadHelpers.CreateSolidHatch(plId, "0", fill, btr, tr);

        var a1 = new AttributeDefinition
        {
            Tag = "LINE1",
            Prompt = "Address and mA",
            TextString = "1, 10mA",
            Height = 30.0,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            Justify = AttachmentPoint.MiddleCenter,
            AlignmentPoint = new Point3d(0, 26, 0),
            Position = new Point3d(0, 26, 0),
            LockPositionInBlock = true
        };
        a1.AdjustAlignment(db);
        var a1Id = btr.AppendEntity(a1);
        tr.AddNewlyCreatedDBObject(a1, true);

        var a2 = new AttributeDefinition
        {
            Tag = "LINE2",
            Prompt = "Mounting height",
            TextString = "MH: 3,0m",
            Height = 28.0,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            Justify = AttachmentPoint.MiddleCenter,
            AlignmentPoint = new Point3d(0, -26, 0),
            Position = new Point3d(0, -26, 0),
            LockPositionInBlock = true
        };
        a2.AdjustAlignment(db);
        var a2Id = btr.AppendEntity(a2);
        tr.AddNewlyCreatedDBObject(a2, true);

        CadHelpers.MoveToTop(btr, tr, a1Id, a2Id);
        return btrId;
    }

    // AI:mirrors oM.sensor + sM in TX Toolkit.html WITHOUT the E-Line trunking rectangle (round sensor centered at 0,0)
    public static ObjectId EnsureSensorCoverageBlock(Database db, Transaction tr, CoverageProfile profile, double mountingHeightM)
    {
        string blockName = SensorCoverage.BuildBlockName(profile, mountingHeightM);
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (bt.Has(blockName))
        {
            var existingId = bt[blockName];
            UpgradeSensorBlockRefHeight(tr, existingId);
            return existingId;
        }

        CadHelpers.EnsureAllManagedLayers(db, tr);
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        var btr = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin };
        bt.UpgradeOpen();
        var btrId = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);

        var bodyColor = CadHelpers.Aci(Constants.AciSensor);
        var outer = new Circle(Point3d.Origin, Vector3d.ZAxis, Constants.SensorBodyOuterRadiusMm) { Layer = Constants.DefaultLayer, Color = bodyColor };
        var inner = new Circle(Point3d.Origin, Vector3d.ZAxis, Constants.SensorBodyInnerRadiusMm) { Layer = Constants.DefaultLayer, Color = bodyColor };
        btr.AppendEntity(outer); tr.AddNewlyCreatedDBObject(outer, true);
        btr.AppendEntity(inner); tr.AddNewlyCreatedDBObject(inner, true);

        var refAtt = new AttributeDefinition
        {
            Tag = "REF",
            Prompt = "Sensor ref",
            TextString = "",
            Height = 100.0,
            TextStyleId = styleId,
            Layer = Constants.DefaultLayer,
            Color = CadHelpers.Aci(Constants.AciWhite),
            Position = new Point3d(65, 65, 0),
            LockPositionInBlock = true
        };
        btr.AppendEntity(refAtt); tr.AddNewlyCreatedDBObject(refAtt, true);

        var cov = SensorCoverage.Compute(profile, mountingHeightM);
        if (cov != null)
        {
            void AddRing(CoverageAxis axis, AcadColor clr)
            {
                double longMm = axis.LongM * 1000.0;
                double shortMm = axis.ShortM * 1000.0;
                if (profile.Shape == CoverageShape.Round)
                {
                    var c = new Circle(Point3d.Origin, Vector3d.ZAxis, longMm * 0.5) { Layer = Constants.PirCoverageLayer, Color = clr };
                    btr.AppendEntity(c); tr.AddNewlyCreatedDBObject(c, true);
                }
                else if (profile.Shape == CoverageShape.Ellipse)
                {
                    double ratio = Math.Clamp(shortMm / Math.Max(1.0, longMm), 0.01, 1.0);
                    var el = new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(longMm * 0.5, 0, 0), ratio, 0, Math.PI * 2.0)
                    {
                        Layer = Constants.PirCoverageLayer,
                        Color = clr
                    };
                    btr.AppendEntity(el); tr.AddNewlyCreatedDBObject(el, true);
                }
                else
                {
                    double cr = Geometry2D.RoundedCornerRatio * Math.Min(longMm, shortMm);
                    var pl = CadHelpers.CreateRoundedRectPolyline(new Pt2(0, 0), longMm, shortMm, cr, Constants.PirCoverageLayer, clr, 0);
                    btr.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                }
            }

            var tanColor = profile.Shape == CoverageShape.Square
                ? CadHelpers.Rgb(Constants.RgbSquareTan)
                : CadHelpers.Aci(Constants.AciCoverageTan);
            AddRing(cov.Tangential, tanColor);
            if (cov.Radial != null)
                AddRing(cov.Radial, CadHelpers.Aci(Constants.AciCoverageRadial));
        }

        return btrId;
    }

    // AI:upgrades legacy v1/v2 PIR REF attribute height (40 -> 100 mm) on existing block definitions and placed inserts
    public static void UpgradeSensorBlockRefHeight(Transaction tr, ObjectId btrId)
    {
        try
        {
            if (btrId.IsNull || btrId.IsErased) return;
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            foreach (ObjectId oid in btr)
            {
                if (oid.IsErased) continue;
                if (tr.GetObject(oid, OpenMode.ForRead) is AttributeDefinition ad &&
                    ad.Tag.Equals("REF", StringComparison.OrdinalIgnoreCase) && ad.Height < 99.0)
                {
                    ad.UpgradeOpen();
                    ad.Height = 100.0;
                    ad.Position = new Point3d(65, 65, 0);
                }
            }
        }
        catch { }
    }

    public static void UpgradeSensorInstanceRefHeight(Database db, Transaction tr, BlockReference br)
    {
        try
        {
            UpgradeSensorBlockRefHeight(tr, br.BlockTableRecord);
            foreach (ObjectId aid in br.AttributeCollection)
            {
                if (aid.IsErased) continue;
                if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar &&
                    ar.Tag.Equals("REF", StringComparison.OrdinalIgnoreCase) && ar.Height < 99.0)
                {
                    ar.UpgradeOpen();
                    ar.Height = 100.0;
                    ar.AdjustAlignment(db);
                }
            }
        }
        catch { }
    }

    public static BlockReference InsertBlockWithAttributes(
        Database db, Transaction tr, BlockTableRecord owner, ObjectId btrId, Point3d pos, double rotation,
        string layer, Dictionary<string, string>? attrs = null)
    {
        var br = new BlockReference(pos, btrId) { Layer = layer, Rotation = rotation };
        owner.AppendEntity(br);
        tr.AddNewlyCreatedDBObject(br, true);

        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
        foreach (ObjectId oid in btr)
        {
            if (tr.GetObject(oid, OpenMode.ForRead) is not AttributeDefinition attDef || attDef.Constant) continue;
            var attRef = new AttributeReference();
            attRef.SetAttributeFromBlock(attDef, br.BlockTransform);
            if (attrs != null && attrs.TryGetValue(attDef.Tag, out var val))
                attRef.TextString = val;
            attRef.AdjustAlignment(db);
            br.AttributeCollection.AppendAttribute(attRef);
            tr.AddNewlyCreatedDBObject(attRef, true);
        }
        return br;
    }

    public static void SetBlockAttribute(BlockReference br, Transaction tr, Database db, string tag, string value)
    {
        foreach (ObjectId aid in br.AttributeCollection)
        {
            if (aid.IsErased) continue;
            var att = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
            if (!att.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) continue;
            att.UpgradeOpen();
            att.TextString = value;
            att.AdjustAlignment(db);
        }
    }

    public static string GetBlockAttribute(BlockReference br, Transaction tr, string tag)
    {
        foreach (ObjectId aid in br.AttributeCollection)
        {
            if (aid.IsErased) continue;
            var att = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
            if (att.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) return att.TextString;
        }
        return "";
    }

    public static void CreateZoneLabel(
        Database db, Transaction tr, BlockTableRecord ms, ZoneModel zone,
        IReadOnlyList<Pt2> boundaryPoly, string? controlFloorNameIfDifferent,
        int maxMa, int designAddr, int designMa,
        string? hardwareRouting = null)
    {
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        var bb = Geometry2D.GetBounds(boundaryPoly);
        // AI:keep circuit ID prominent while shrinking body metrics so tag stays compact; size box from MText.ActualWidth/ActualHeight after append to prevent overhang
        double titleH = Math.Clamp(Math.Min(bb.Width, bb.Height) * 0.040, 120.0, 300.0);
        double bodyH = titleH * 0.56;
        double padX = bodyH * 1.1;
        double padTop = bodyH * 0.85;
        double padBot = bodyH * 1.05;
        double accentW = titleH * 0.30;
        double inset = Math.Max(180.0, titleH * 0.75);

        bool gearOver = zone.Counts.Gear > Catalog.MaxAddressesPerLine;
        bool inOver = zone.Counts.Controls > Catalog.MaxAddressesPerLine;
        bool maOver = zone.Counts.CurrentMa > maxMa;
        bool over = gearOver || inOver || maOver;
        bool near = !over && (zone.Counts.Gear > designAddr || zone.Counts.Controls > designAddr || zone.Counts.CurrentMa > designMa ||
                              zone.Counts.Gear > Catalog.MaxAddressesPerLine * 0.9 || zone.Counts.Controls > Catalog.MaxAddressesPerLine * 0.9 || zone.Counts.CurrentMa > maxMa * 0.9);

        var anchor = Geometry2D.FindTopLeftInteriorPoint(boundaryPoly, inset, inset);
        var zoneClr = CadHelpers.ZoneColor(zone.ColorIndex);
        string tag = StorageCodec.MakeLabelTag("ZONE", zone.Id, zone.Id);

        static string Fmt(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        string titleText = MTextEscape(zone.Name);
        var titleSuffix = new List<string>();
        if (!string.IsNullOrWhiteSpace(zone.Description)) titleSuffix.Add(zone.Description.Trim());
        if (!string.IsNullOrEmpty(controlFloorNameIfDifferent)) titleSuffix.Add($"({controlFloorNameIfDifferent})");
        string suffixInline = titleSuffix.Count > 0
            ? $" {{\\fArial|b0|i0|c0|p34;\\H{Fmt(titleH * 0.52)};\\C253;{MTextEscape(string.Join(" ", titleSuffix))}}}"
            : "";

        string GearColor() => gearOver ? "\\C1;" : (zone.Counts.Gear > designAddr || zone.Counts.Gear > Catalog.MaxAddressesPerLine * 0.9) ? "\\C40;" : "";
        string InColor() => inOver ? "\\C1;" : (zone.Counts.Controls > designAddr || zone.Counts.Controls > Catalog.MaxAddressesPerLine * 0.9) ? "\\C40;" : "";
        string MaColor() => maOver ? "\\C1;" : (zone.Counts.CurrentMa > designMa || zone.Counts.CurrentMa > maxMa * 0.9) ? "\\C40;" : "";

        var lines = new List<string>
        {
            $"{{\\fArial|b1|i0|c0|p34;\\H{Fmt(titleH)};{titleText}}}{suffixInline}",
            $"{{\\fArial|b0|i0|c0|p34;\\H{Fmt(bodyH)};{GearColor()}Gear: {zone.Counts.Gear} / 64}}",
            $"{{\\fArial|b0|i0|c0|p34;\\H{Fmt(bodyH)};{InColor()}Input: {zone.Counts.Controls} / 64}}",
            $"{{\\fArial|b0|i0|c0|p34;\\H{Fmt(bodyH)};{MaColor()}Load: {zone.Counts.CurrentMa} / {maxMa} mA}}"
        };
        if (!string.IsNullOrWhiteSpace(hardwareRouting))
            lines.Add($"{{\\fArial|b0|i0|c0|p34;\\H{Fmt(bodyH * 0.94)};\\C141;{MTextEscape(hardwareRouting)}}}");
        if (over)
            lines.Add($"{{\\fArial|b1|i0|c0|p34;\\H{Fmt(bodyH * 0.92)};\\C1;OVER LIMIT (max 64 / {maxMa} mA)}}");
        else if (near)
            lines.Add($"{{\\fArial|b1|i0|c0|p34;\\H{Fmt(bodyH * 0.92)};\\C40;NEAR LIMIT}}");

        // AI:group tag elements inside an anonymous block so moving/selecting a zone tag moves box + text atomically
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
        var btr = new BlockTableRecord { Name = "*U", Origin = Point3d.Origin };
        var btrId = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);

        double maxTextW = Math.Max(titleH * 15.0, Math.Max(bodyH * 24.0, (hardwareRouting?.Length ?? 0) * bodyH * 0.72));
        var mtMeasure = new MText
        {
            Location = new Point3d(accentW + padX, -padTop, 0),
            TextHeight = bodyH,
            Width = maxTextW,
            LineSpacingStyle = LineSpacingStyle.AtLeast,
            LineSpacingFactor = 0.96,
            Attachment = AttachmentPoint.TopLeft,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            BackgroundFill = false,
            Contents = string.Join("\\P", lines)
        };
        btr.AppendEntity(mtMeasure);
        tr.AddNewlyCreatedDBObject(mtMeasure, true);

        double actualW = 0, actualH = 0;
        try { actualW = mtMeasure.ActualWidth; actualH = mtMeasure.ActualHeight; } catch { }
        try
        {
            var ext = mtMeasure.GeometricExtents;
            actualW = Math.Max(actualW, ext.MaxPoint.X - ext.MinPoint.X);
            actualH = Math.Max(actualH, ext.MaxPoint.Y - ext.MinPoint.Y);
        }
        catch { }
        double fallbackH = titleH * 1.40 + (lines.Count - 1) * bodyH * 1.62;
        double fallbackW = Math.Max(
            (zone.Name.Length + 1.5) * titleH * 0.72 + (titleSuffix.Count > 0 ? string.Join(" ", titleSuffix).Length * titleH * 0.34 : 0),
            Math.Max(bodyH * 17.5, (hardwareRouting?.Length ?? 0) * bodyH * 0.62));
        actualW = Math.Max(actualW, fallbackW * 0.92);
        actualH = Math.Max(actualH, fallbackH * 0.92);

        // AI:erase probe MText and re-append final MText LAST after hatches so native creation order always draws text on top regardless of SORTENTS/DRAWORDERCTL
        mtMeasure.Erase(true);

        double boxW = accentW + padX + actualW + padX * 1.15;
        double boxH = padTop + actualH + padBot;

        var frame = CadHelpers.CreateRectPolyline(
            new Pt2(0, -boxH),
            new Pt2(boxW, 0),
            "0", over ? CadHelpers.Aci(1) : CadHelpers.Rgb(Constants.RgbZoneFrame), Math.Max(10.0, bodyH * 0.14));
        var frameId = btr.AppendEntity(frame);
        tr.AddNewlyCreatedDBObject(frame, true);

        var bgHatch = CadHelpers.CreateSolidHatch(frameId, "0", CadHelpers.Rgb(Constants.RgbZoneMaskBg), btr, tr);

        var accent = CadHelpers.CreateRectPolyline(
            new Pt2(0, -boxH),
            new Pt2(accentW, 0),
            "0", zoneClr, 0);
        var accentId = btr.AppendEntity(accent);
        tr.AddNewlyCreatedDBObject(accent, true);
        var accentHatch = CadHelpers.CreateSolidHatch(accentId, "0", zoneClr, btr, tr);

        var mt = new MText
        {
            Location = new Point3d(accentW + padX, -padTop, 0),
            TextHeight = bodyH,
            Width = Math.Max(maxTextW, actualW + bodyH),
            LineSpacingStyle = LineSpacingStyle.AtLeast,
            LineSpacingFactor = 0.96,
            Attachment = AttachmentPoint.TopLeft,
            TextStyleId = styleId,
            Layer = "0",
            Color = CadHelpers.Rgb(Constants.RgbWhite),
            BackgroundFill = false,
            Contents = string.Join("\\P", lines)
        };
        var mtId = btr.AppendEntity(mt);
        tr.AddNewlyCreatedDBObject(mt, true);

        if (bgHatch != null) CadHelpers.MoveToBottom(btr, tr, bgHatch.ObjectId);
        if (accentHatch != null) CadHelpers.MoveToTop(btr, tr, accentHatch.ObjectId);
        CadHelpers.MoveToTop(btr, tr, accentId);
        CadHelpers.MoveToTop(btr, tr, frameId);
        CadHelpers.MoveToTop(btr, tr, mtId);

        var br = new BlockReference(new Point3d(anchor.X, anchor.Y, 0), btrId) { Layer = Constants.DefaultLayer };
        var brId = ms.AppendEntity(br);
        tr.AddNewlyCreatedDBObject(br, true);
        CadStorage.SetTag(br, tr, db, tag);
        CadHelpers.MoveToTop(ms, tr, brId);
    }

    public static ObjectId CreateOrUpdateWiringBlock(Database db, Transaction tr, SchematicModel model)
    {
        CadHelpers.EnsureAllManagedLayers(db, tr);
        CadHelpers.EnsureLinetype(db, tr, Constants.Cat6LinetypeName);
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);

        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        string name = $"{Constants.BlockWiring}_{DateTime.Now:HHmmss}";
        if (bt.Has(name)) name = $"{Constants.BlockWiring}_{Guid.NewGuid():N}"[..32];

        bt.UpgradeOpen();
        var btr = new BlockTableRecord { Name = name, Origin = Point3d.Origin };
        var btrId = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);

        foreach (var pl in model.Polylines)
        {
            var verts = pl.Points.Select(p => new BulgeVertex(p.X, p.Y)).ToList();
            var e = CadHelpers.CreatePolyline(verts, pl.Closed, Constants.DefaultLayer, CadHelpers.Aci(pl.AciColor), pl.Width);
            e.Linetype = pl.Linetype;
            if (pl.Linetype == Constants.Cat6LinetypeName) e.Plinegen = true;
            btr.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true);
        }
        foreach (var c in model.Circles)
        {
            var e = new Circle(new Point3d(c.Center.X, c.Center.Y, 0), Vector3d.ZAxis, c.Radius)
            {
                Layer = Constants.DefaultLayer,
                Color = CadHelpers.Aci(c.AciColor)
            };
            btr.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true);
        }
        foreach (var t in model.Texts)
        {
            var e = new DBText
            {
                Position = new Point3d(t.Position.X, t.Position.Y, 0),
                TextString = t.Value,
                Height = t.Height,
                TextStyleId = styleId,
                Layer = Constants.DefaultLayer,
                Color = CadHelpers.Aci(t.AciColor)
            };
            btr.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true);
        }
        return btrId;
    }

    public static MText CreateFloorLabel(Database db, Transaction tr, BlockTableRecord ms, FloorModel floor, BBox2 bb)
    {
        CadHelpers.EnableTransparencyDisplay();
        var styleId = CadHelpers.EnsureArialTextStyle(db, tr);
        double h = Math.Clamp(bb.Width * 0.045, 400.0, 2800.0);
        var mt = new MText
        {
            Location = new Point3d(bb.MinX + h * 0.35, bb.MaxY - h * 0.35, 0),
            TextHeight = h,
            Attachment = AttachmentPoint.TopLeft,
            TextStyleId = styleId,
            Layer = Constants.FloorsLayer,
            Color = CadHelpers.Aci(Constants.AciFloor),
            Transparency = new Autodesk.AutoCAD.Colors.Transparency(Constants.FloorLabelAlpha),
            Contents = MTextEscape(string.IsNullOrWhiteSpace(floor.Name) ? "Floor" : floor.Name)
        };
        ms.AppendEntity(mt);
        tr.AddNewlyCreatedDBObject(mt, true);
        CadStorage.SetTag(mt, tr, db, StorageCodec.MakeFloorLabelTag(floor.Id));
        return mt;
    }

    private static string MTextEscape(string s) =>
        s.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}");
}
