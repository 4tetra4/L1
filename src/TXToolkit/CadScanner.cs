using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using TXToolkit.Core;
using AcadPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace TXToolkit;

public sealed record ZonePolygonInfo(string ZoneId, string BoundaryId, string FloorId, List<Pt2> Polygon, BBox2 Bounds, double Area);

public static class CadScanner
{
    public static Dictionary<string, int> DiscoverCandidateReferences(Database db)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using var tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        foreach (ObjectId oid in ms)
        {
            if (oid.IsErased || oid.IsEffectivelyErased) continue;
            if (tr.GetObject(oid, OpenMode.ForRead, false) is not Entity ent) continue;
            if (ent is not (DBText or MText or BlockReference)) continue;
            if (ReferenceClassifier.IsExcludedLayer(ent.Layer)) continue;
            if (CadStorage.GetTag(ent) != null) continue;
            if (ent is BlockReference br)
            {
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsFromOverlayReference) continue;
            }
            var tokens = CadHelpers.ExtractEntityRefTokens(ent, tr);
            var seenHere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tok in tokens)
            {
                if (ReferenceClassifier.IsCandidateRef(tok, out var norm) && seenHere.Add(norm))
                    counts[norm] = counts.GetValueOrDefault(norm) + 1;
            }
        }
        tr.Commit();
        return counts;
    }

    public static List<DetectedDevice> ScanAllDevices(Database db, Transaction tr, ProjectState state, out Dictionary<string, int> countsByRuleId)
    {
        countsByRuleId = state.References.ToDictionary(r => r.Id, _ => 0);
        var devices = new List<DetectedDevice>();
        var genSensors = new List<DetectedDevice>();
        var rawCandidates = new List<DetectedDevice>();

        var handleToRule = new Dictionary<string, ReferenceRule>(StringComparer.OrdinalIgnoreCase);
        var blockToRule = new Dictionary<string, ReferenceRule>(StringComparer.OrdinalIgnoreCase);
        var textToRule = new Dictionary<string, ReferenceRule>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in state.References)
        {
            if (string.IsNullOrWhiteSpace(r.Ref)) continue;
            foreach (var h in r.MatchedHandles) handleToRule.TryAdd(h, r);
            foreach (var bn in r.MatchedBlockNames) blockToRule.TryAdd(bn, r);
            if (r.AutoMatchText) textToRule.TryAdd(ReferenceClassifier.CleanText(r.Ref), r);
        }

        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

        foreach (ObjectId oid in ms)
        {
            if (oid.IsErased || oid.IsEffectivelyErased) continue;
            if (tr.GetObject(oid, OpenMode.ForRead, false) is not Entity ent) continue;
            string handle = CadStorage.HandleStr(ent);

            if (CadStorage.TryGetTagParts(ent, out var parts))
            {
                switch (parts[1])
                {
                    case "PB4":
                        devices.Add(new DetectedDevice
                        {
                            Handle = handle,
                            Position = CadHelpers.GetEntityAnchor(ent),
                            Ref = "PB4",
                            Kind = ReferenceKind.Pb4,
                            DaliQty = 1
                        });
                        break;
                    case "SENSOR" when parts.Length >= 7:
                        double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double mh);
                        if (mh <= 0) mh = state.Settings.DefaultMountingHeightM;
                        double rot = ent is BlockReference sbr ? sbr.Rotation : 0;
                        genSensors.Add(new DetectedDevice
                        {
                            Handle = handle,
                            Position = CadHelpers.GetEntityAnchor(ent),
                            Ref = "PIR",
                            Kind = ReferenceKind.Sensor,
                            DaliQty = 1,
                            SensorTypeId = parts[3],
                            SensorProfileId = parts[4],
                            MountingHeightM = mh,
                            IsGeneratedSensor = true,
                            SourceHandle = parts[6],
                            RotationRad = rot
                        });
                        break;
                    case "MANADDR" when parts.Length >= 6:
                        int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ord);
                        devices.Add(new DetectedDevice
                        {
                            Handle = handle,
                            Position = CadHelpers.GetEntityAnchor(ent),
                            Kind = ReferenceKind.Luminaire,
                            IsManualAddress = true,
                            ManualKind = parts[3] == "E" ? ManualAddressKind.Emergency : ManualAddressKind.Gear,
                            ManualZoneId = parts[4],
                            ManualOrder = ord
                        });
                        break;
                }
                continue;
            }

            if (ent is not (DBText or MText or BlockReference)) continue;
            ReferenceRule? matched = null;
            if (handleToRule.TryGetValue(handle, out var hr)) matched = hr;
            else if (ent is BlockReference br)
            {
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsFromOverlayReference) continue;
                var bname = CadHelpers.GetEffectiveBlockName(br, tr);
                if (blockToRule.TryGetValue(bname, out var bnr)) matched = bnr;
            }

            if (matched == null && !ReferenceClassifier.IsExcludedLayer(ent.Layer))
            {
                foreach (var tok in CadHelpers.ExtractEntityRefTokens(ent, tr))
                {
                    if (textToRule.TryGetValue(tok, out var trule)) { matched = trule; break; }
                }
            }

            if (matched == null) continue;
            countsByRuleId[matched.Id] = countsByRuleId.GetValueOrDefault(matched.Id) + 1;

            bool countsInDali = matched.Kind switch
            {
                ReferenceKind.Luminaire => (matched.IsDali && matched.DaliQty > 0) || (matched.IsDst && state.Settings.EmergencyMode == EmergencyMode.Dali),
                ReferenceKind.Sensor => true,
                ReferenceKind.Pb4 => true,
                _ => false
            };
            if (!countsInDali) continue;

            rawCandidates.Add(new DetectedDevice
            {
                Handle = handle,
                Position = CadHelpers.GetEntityAnchor(ent),
                Ref = matched.Ref,
                Kind = matched.Kind,
                DaliQty = matched.Kind == ReferenceKind.Luminaire ? (matched.IsDali ? Math.Max(0, matched.DaliQty) : 0) : 1,
                HasDst = matched.Kind == ReferenceKind.Luminaire && matched.IsDst,
                SensorTypeId = matched.SensorTypeId,
                SensorProfileId = matched.SensorProfileId,
                MountingHeightM = state.Settings.DefaultMountingHeightM,
                RotationRad = ent is BlockReference rbr ? rbr.Rotation : 0
            });
        }

        // AI:prevent double-counting raw PIR ref replaced by a generated sensor block; still count user-copied sensor blocks
        var rawSensorByHandle = rawCandidates.Where(d => d.Kind == ReferenceKind.Sensor).ToDictionary(d => d.Handle);
        var suppressedRaw = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var gs in genSensors)
        {
            if (!string.IsNullOrEmpty(gs.SourceHandle) &&
                rawSensorByHandle.TryGetValue(gs.SourceHandle, out var raw) &&
                !suppressedRaw.Contains(gs.SourceHandle) &&
                gs.Position.DistTo(raw.Position) <= 500.0)
            {
                suppressedRaw.Add(gs.SourceHandle);
                gs.Ref = raw.Ref;
            }
            devices.Add(gs);
        }
        foreach (var rc in rawCandidates)
        {
            if (rc.Kind == ReferenceKind.Sensor && suppressedRaw.Contains(rc.Handle)) continue;
            devices.Add(rc);
        }
        return devices;
    }

    public static List<DetectedDevice> ScanRawSensors(Database db, Transaction tr, ProjectState state)
    {
        var all = ScanAllDevices(db, tr, state, out _);
        return all.Where(d => d.Kind == ReferenceKind.Sensor && !d.IsGeneratedSensor).ToList();
    }

    public static List<ZonePolygonInfo> LoadZonePolygons(Database db, Transaction tr, ProjectState state)
    {
        var result = new List<ZonePolygonInfo>();
        foreach (var z in state.Zones)
        {
            foreach (var bd in z.Boundaries)
            {
                if (!CadStorage.TryGetObjectId(db, bd.PolylineHandle, out var oid)) continue;
                if (tr.GetObject(oid, OpenMode.ForRead, false) is not AcadPolyline pl) continue;
                var poly = CadHelpers.PolylineToPolygon(pl);
                if (poly.Count < 3) continue;
                result.Add(new ZonePolygonInfo(z.Id, bd.Id, bd.FloorId, poly, Geometry2D.GetBounds(poly), Geometry2D.PolygonArea(poly)));
            }
        }
        return result;
    }

    public static List<(string FloorId, BBox2 Bounds)> LoadFloorBounds(Database db, Transaction tr, ProjectState state)
    {
        var list = new List<(string, BBox2)>();
        foreach (var b in state.Buildings)
        {
            foreach (var f in b.Floors)
            {
                if (!CadStorage.TryGetObjectId(db, f.BoundaryHandle, out var oid)) continue;
                if (tr.GetObject(oid, OpenMode.ForRead, false) is not AcadPolyline pl) continue;
                list.Add((f.Id, CadHelpers.PolylineBounds(pl)));
            }
        }
        return list;
    }

    public static Dictionary<string, List<DetectedDevice>> AssignDevicesToZones(
        IReadOnlyList<DetectedDevice> devices,
        IReadOnlyList<ZonePolygonInfo> zonePolys)
    {
        var map = new Dictionary<string, List<DetectedDevice>>();
        // AI:order smallest area first so nested/overlapping zones prefer innermost zone, never double-counting
        var ordered = zonePolys.OrderBy(z => z.Area).ToList();
        foreach (var d in devices)
        {
            string? zId = null;
            if (d.IsManualAddress && !string.IsNullOrEmpty(d.ManualZoneId))
            {
                if (ordered.Any(z => z.ZoneId == d.ManualZoneId))
                    zId = d.ManualZoneId;
            }
            if (zId == null)
            {
                foreach (var zp in ordered)
                {
                    if (!zp.Bounds.Contains(d.Position, 1e-2)) continue;
                    if (Geometry2D.PointInPolygon(d.Position, zp.Polygon, 1e-2))
                    {
                        zId = zp.ZoneId;
                        break;
                    }
                }
            }
            if (zId == null) continue;
            if (!map.TryGetValue(zId, out var list)) { list = new(); map[zId] = list; }
            list.Add(d);
        }
        return map;
    }

    public static ZoneCounts CountDevicesInPolygons(
        IReadOnlyList<DetectedDevice> allDevices,
        IReadOnlyList<List<Pt2>> polygons,
        EmergencyMode emMode,
        string? existingZoneId = null)
    {
        var boxes = polygons.Select(Geometry2D.GetBounds).ToList();
        var inside = new List<DetectedDevice>();
        foreach (var d in allDevices)
        {
            if (d.IsManualAddress && existingZoneId != null && d.ManualZoneId == existingZoneId)
            {
                inside.Add(d);
                continue;
            }
            for (int i = 0; i < polygons.Count; i++)
            {
                if (boxes[i].Contains(d.Position, 1e-2) && Geometry2D.PointInPolygon(d.Position, polygons[i], 1e-2))
                {
                    inside.Add(d);
                    break;
                }
            }
        }
        return LiveLinkCalculator.ComputeCounts(inside, emMode);
    }

    public static List<ObjectId> GetSelectedGeneratedSensors(Database db, Transaction tr, ObjectId[] selection)
    {
        var list = new List<ObjectId>();
        foreach (var id in selection)
        {
            if (id.IsNull || id.IsErased || id.IsEffectivelyErased) continue;
            var obj = tr.GetObject(id, OpenMode.ForRead, false);
            if (obj is BlockReference && CadStorage.TryGetTagParts(obj, out var parts) && parts[1] == "SENSOR")
                list.Add(id);
        }
        return list;
    }

    public static string? FindZoneIdAtPoint(Pt2 pt, IReadOnlyList<ZonePolygonInfo> zonePolys)
    {
        foreach (var zp in zonePolys.OrderBy(z => z.Area))
        {
            if (zp.Bounds.Contains(pt, 1e-2) && Geometry2D.PointInPolygon(pt, zp.Polygon, 1e-2))
                return zp.ZoneId;
        }
        return null;
    }
}
