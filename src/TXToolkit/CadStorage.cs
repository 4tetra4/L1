using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using TXToolkit.Core;

namespace TXToolkit;

// AI:persists ProjectState in NOD/TXTK_LIVELINK/PROJECT_JSON as <=180B ASCII Xrecord chunks; entity tags use RegApp TXTK_LL XData (zero custom AcDb proxies, safe 2018-2027)
public static class CadStorage
{
    public static void EnsureRegApp(Database db, Transaction tr)
    {
        var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (rat.Has(Constants.RegAppName)) return;
        rat.UpgradeOpen();
        var rec = new RegAppTableRecord { Name = Constants.RegAppName };
        rat.Add(rec);
        tr.AddNewlyCreatedDBObject(rec, true);
    }

    public static void SetTag(Entity ent, Transaction tr, Database db, string tag)
    {
        EnsureRegApp(db, tr);
        if (!ent.IsWriteEnabled) ent.UpgradeOpen();
        using var rb = new ResultBuffer(
            new TypedValue((int)DxfCode.ExtendedDataRegAppName, Constants.RegAppName),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, tag));
        ent.XData = rb;
    }

    public static string? GetTag(DBObject? obj)
    {
        try
        {
            if (obj == null || obj.IsDisposed || obj.IsErased || obj.IsUndoing || obj.Database == null) return null;
            if (!obj.IsReadEnabled && !obj.IsWriteEnabled && !obj.IsNotifyEnabled) return null;
            using var rb = obj.GetXDataForApplication(Constants.RegAppName);
            if (rb == null) return null;
            foreach (TypedValue tv in rb)
            {
                if (tv.TypeCode == (int)DxfCode.ExtendedDataAsciiString && tv.Value is string s)
                    return s;
            }
        }
        catch { }
        return null;
    }

    public static bool TryGetTagParts(DBObject obj, out string[] parts) =>
        StorageCodec.TryParseTag(GetTag(obj), out parts);

    public static string HandleStr(DBObject obj) => obj.Handle.Value.ToString("X", CultureInfo.InvariantCulture);

    public static bool TryGetObjectId(Database db, string? handleHex, out ObjectId id)
    {
        id = ObjectId.Null;
        if (string.IsNullOrWhiteSpace(handleHex)) return false;
        if (!long.TryParse(handleHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long val) || val == 0)
            return false;
        return db.TryGetObjectId(new Handle(val), out id) && !id.IsNull && !id.IsErased && !id.IsEffectivelyErased;
    }

    public static ProjectState LoadProject(Database db, bool reconcile = true)
    {
        try
        {
            if (db == null || db.IsDisposed) return ProjectState.CreateDefault();
            using var tr = db.TransactionManager.StartOpenCloseTransaction();
            var state = LoadProject(db, tr, reconcile);
            tr.Commit();
            return state;
        }
        catch { return ProjectState.CreateDefault(); }
    }

    public static ProjectState LoadProject(Database db, Transaction tr, bool reconcile = true)
    {
        if (db == null || db.IsDisposed) return ProjectState.CreateDefault();
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
        if (nod.Contains(Constants.NodDictName))
        {
            var dict = (DBDictionary)tr.GetObject(nod.GetAt(Constants.NodDictName), OpenMode.ForRead);
            if (dict.Contains(Constants.NodProjectKey))
            {
                var xrec = (Xrecord)tr.GetObject(dict.GetAt(Constants.NodProjectKey), OpenMode.ForRead);
                using var rb = xrec.Data;
                if (rb != null)
                {
                    var chunks = new List<string>();
                    foreach (TypedValue tv in rb)
                    {
                        if (tv.TypeCode == (int)DxfCode.Text && tv.Value is string s)
                            chunks.Add(s);
                    }
                    try
                    {
                        var parsed = StorageCodec.DecodeProjectChunks(chunks);
                        if (parsed != null)
                        {
                            if (reconcile) ReconcileHandles(db, tr, parsed);
                            LiveLinkCalculator.EnsureStructure(parsed);
                            return parsed;
                        }
                    }
                    catch { }
                }
            }
        }
        return ProjectState.CreateDefault();
    }

    public static void SaveProject(Database db, Transaction tr, ProjectState state)
    {
        LiveLinkCalculator.EnsureStructure(state);
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
        DBDictionary dict;
        if (nod.Contains(Constants.NodDictName))
        {
            dict = (DBDictionary)tr.GetObject(nod.GetAt(Constants.NodDictName), OpenMode.ForRead);
        }
        else
        {
            nod.UpgradeOpen();
            dict = new DBDictionary();
            nod.SetAt(Constants.NodDictName, dict);
            tr.AddNewlyCreatedDBObject(dict, true);
        }

        Xrecord xrec;
        if (dict.Contains(Constants.NodProjectKey))
        {
            xrec = (Xrecord)tr.GetObject(dict.GetAt(Constants.NodProjectKey), OpenMode.ForWrite);
        }
        else
        {
            if (!dict.IsWriteEnabled) dict.UpgradeOpen();
            xrec = new Xrecord();
            dict.SetAt(Constants.NodProjectKey, xrec);
            tr.AddNewlyCreatedDBObject(xrec, true);
        }

        var chunks = StorageCodec.EncodeProjectChunks(state);
        using var rb = new ResultBuffer();
        foreach (var ch in chunks)
            rb.Add(new TypedValue((int)DxfCode.Text, ch));
        xrec.Data = rb;
    }

    // AI:reconciles saved handles after older-AutoCAD edits (erase/copy) via XData scan
    public static void ReconcileHandles(Database db, Transaction tr, ProjectState state)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

        var liveFloors = new Dictionary<string, string>();
        var liveFloorLbls = new Dictionary<string, string>();
        var liveZoneBounds = new Dictionary<string, List<(string BId, string Handle)>>();

        foreach (ObjectId oid in ms)
        {
            if (oid.IsErased || oid.IsEffectivelyErased) continue;
            var obj = tr.GetObject(oid, OpenMode.ForRead, false);
            if (!TryGetTagParts(obj, out var parts)) continue;
            string h = HandleStr(obj);
            if (parts[1] == "FLOOR" && obj is Polyline) liveFloors[parts[2]] = h;
            else if (parts[1] == "FLOORLBL" && obj is MText or DBText) liveFloorLbls[parts[2]] = h;
            else if (parts[1] == "ZONE" && parts.Length >= 4 && obj is Polyline)
            {
                if (!liveZoneBounds.TryGetValue(parts[2], out var list)) { list = new(); liveZoneBounds[parts[2]] = list; }
                list.Add((parts[3], h));
            }
        }

        foreach (var b in state.Buildings)
        {
            b.Floors.RemoveAll(f => !string.IsNullOrEmpty(f.BoundaryHandle) && !liveFloors.ContainsKey(f.Id) && !TryGetObjectId(db, f.BoundaryHandle, out _));
            foreach (var f in b.Floors)
            {
                if (liveFloors.TryGetValue(f.Id, out var fh)) f.BoundaryHandle = fh;
                if (liveFloorLbls.TryGetValue(f.Id, out var lh)) f.LabelHandle = lh;
            }
        }

        foreach (var z in state.Zones)
        {
            if (liveZoneBounds.TryGetValue(z.Id, out var found))
            {
                var seen = new HashSet<string>();
                var updated = new List<ZoneBoundaryModel>();
                foreach (var (bid, h) in found)
                {
                    var key = h;
                    if (!seen.Add(key)) continue;
                    var existing = z.Boundaries.FirstOrDefault(x => x.PolylineHandle == h || x.Id == bid);
                    updated.Add(new ZoneBoundaryModel
                    {
                        Id = existing != null && updated.All(u => u.Id != existing.Id) ? existing.Id : ProjectState.NewId("zb"),
                        PolylineHandle = h,
                        FloorId = existing?.FloorId ?? z.ControlFloorId
                    });
                }
                z.Boundaries = updated;
            }
            else
            {
                z.Boundaries.RemoveAll(bd => !TryGetObjectId(db, bd.PolylineHandle, out _));
            }
        }
        state.Zones.RemoveAll(z => z.Boundaries.Count == 0);
    }
}
