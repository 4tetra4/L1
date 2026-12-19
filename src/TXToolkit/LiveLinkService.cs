using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Microsoft.Win32;
using TXToolkit.Core;
using TXToolkit.Ribbon;
using TXToolkit.UI;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;
using BulgeVertex = TXToolkit.Core.BulgeVertex;

namespace TXToolkit;

// AI:central singleton orchestrator; all mutations restore layer locks strictly BEFORE tr.Commit(); UNDO/REDO triggers read-only reload on Idle; selection runs read-only via OpenCloseTransaction
public sealed class LiveLinkService
{
    public static LiveLinkService Instance { get; } = new();

    private readonly ReferencesPaletteHost _refsHost = new();
    private readonly FloorsPaletteHost _floorsHost = new();
    private readonly ZonesPaletteHost _zonesHost = new();
    private readonly ManualAddressPaletteHost _manualHost = new();
    private readonly ConfiguratorWindow _configWin = new();

    private sealed class DocHook
    {
        public required Document Doc { get; init; }
        public required Database Db { get; init; }
        public required EventHandler SelectionChanged { get; init; }
        public required CommandEventHandler CommandWillStart { get; init; }
        public required CommandEventHandler CommandEnded { get; init; }
        public required ObjectEventHandler ObjectModified { get; init; }
        public required ObjectErasedEventHandler ObjectErased { get; init; }
        public required DocumentBeginCloseEventHandler BeginClose { get; init; }
    }

    private readonly Dictionary<Document, DocHook> _hooks = new();
    private readonly HashSet<Document> _afterUndoDocs = new();
    private readonly HashSet<Document> _recountDocs = new();
    private readonly HashSet<Document> _floorLblDocs = new();
    private readonly HashSet<Document> _regenLblDocs = new();
    private Document? _selectionDirtyDoc;
    private string? _lastAutoOpenedZoneId;

    private int _activeCommandDepth;
    private bool _drawingFloor;
    private bool _drawingZone;
    private bool _switchingZoneMode;
    private bool _inUndoCommand;
    private bool _suppressDbEvents;
    private bool _inManualPlaceLoop;
    private bool _switchingManualKind;
    private int _manualSessionCount;

    // AI:pending parameters passed from docked palettes to interactive CAD commands
    internal string? PendingPickRuleId;
    internal string? PendingFloorBuildingId;
    internal string? PendingFloorName;
    internal string? PendingRedrawFloorId;
    internal bool PendingZonePolyline;
    internal string? PendingZoneDescription;
    internal string? LiveZoneDescription;
    internal string? PendingAddBoundaryZoneId;
    internal ManualAddressKind PendingManualKind = ManualAddressKind.Gear;

    private bool IsAnyToolActive => _activeCommandDepth > 0 || _floorsHost.IsOpen || _zonesHost.IsOpen || _refsHost.IsOpen || _manualHost.IsOpen;
    private bool ShouldShowFloors => _floorsHost.IsOpen || _zonesHost.IsOpen || _drawingFloor || _drawingZone;

    private static bool IsDocAlive(Document? doc) => doc != null && !doc.IsDisposed && doc.Database != null && !doc.Database.IsDisposed;

    public void AttachDocument(Document? doc)
    {
        if (!IsDocAlive(doc) || _hooks.ContainsKey(doc!)) return;
        var d = doc!;
        var db = d.Database;

        EventHandler onSel = (_, _) =>
        {
            if (_suppressDbEvents || _drawingZone || _drawingFloor || _inUndoCommand || _activeCommandDepth > 0) return;
            if (!IsDocAlive(d)) return;
            _selectionDirtyDoc = d;
            var disp = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            disp.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_selectionDirtyDoc != d) return;
                _selectionDirtyDoc = null;
                ProcessSelectionChangeSafe(d);
            }));
        };

        CommandEventHandler onCmdStart = (_, e) =>
        {
            var cmd = NormalizeCmd(e.GlobalCommandName);
            if (IsUndoOrRedo(cmd)) _inUndoCommand = true;
        };

        CommandEventHandler onCmdEnd = (_, e) =>
        {
            var cmd = NormalizeCmd(e.GlobalCommandName);
            if (IsUndoOrRedo(cmd))
            {
                _inUndoCommand = false;
                _afterUndoDocs.Add(d);
                _recountDocs.Remove(d);
                _floorLblDocs.Remove(d);
                _regenLblDocs.Remove(d);
            }
        };

        ObjectEventHandler onMod = (_, e) =>
        {
            if (_suppressDbEvents || _inUndoCommand || !IsDocAlive(d)) return;
            var obj = e.DBObject;
            if (obj == null || obj.IsDisposed || obj.IsUndoing || obj.IsErased) return;
            if (obj is not (AcadPolyline or BlockReference or DBText or MText)) return;
            if (!CadStorage.TryGetTagParts(obj, out var parts)) return;
            // AI:ignore TXTK|LBL|* so moving a generated tag never triggers recount/regeneration
            if (parts[1] is "ZONE" or "PB4" or "SENSOR" or "MANADDR")
            {
                _recountDocs.Add(d);
                _regenLblDocs.Add(d);
            }
            else if (parts[1] == "FLOOR")
            {
                _floorLblDocs.Add(d);
                _recountDocs.Add(d);
                _regenLblDocs.Add(d);
            }
        };

        ObjectErasedEventHandler onErase = (_, e) =>
        {
            if (_suppressDbEvents || _inUndoCommand || !IsDocAlive(d)) return;
            var obj = e.DBObject;
            if (obj == null || obj.IsDisposed || obj.IsUndoing) return;
            if (!CadStorage.TryGetTagParts(obj, out var parts)) return;
            if (parts[1] is "ZONE" or "FLOOR" or "PB4" or "SENSOR" or "MANADDR")
            {
                _recountDocs.Add(d);
                _regenLblDocs.Add(d);
                if (parts[1] == "FLOOR") _floorLblDocs.Add(d);
            }
        };

        DocumentBeginCloseEventHandler onClose = (_, _) => DetachDocument(d);

        var hook = new DocHook
        {
            Doc = d,
            Db = db,
            SelectionChanged = onSel,
            CommandWillStart = onCmdStart,
            CommandEnded = onCmdEnd,
            ObjectModified = onMod,
            ObjectErased = onErase,
            BeginClose = onClose
        };
        _hooks[d] = hook;

        d.ImpliedSelectionChanged += onSel;
        d.CommandWillStart += onCmdStart;
        d.CommandEnded += onCmdEnd;
        d.CommandCancelled += onCmdEnd;
        d.CommandFailed += onCmdEnd;
        d.BeginDocumentClose += onClose;
        db.ObjectModified += onMod;
        db.ObjectErased += onErase;

        SyncDocumentChrome(d);
    }

    private void DetachDocument(Document doc)
    {
        _afterUndoDocs.Remove(doc);
        _recountDocs.Remove(doc);
        _floorLblDocs.Remove(doc);
        _regenLblDocs.Remove(doc);
        if (_selectionDirtyDoc == doc) _selectionDirtyDoc = null;

        if (!_hooks.Remove(doc, out var h)) return;
        try { if (!h.Doc.IsDisposed) h.Doc.ImpliedSelectionChanged -= h.SelectionChanged; } catch { }
        try { if (!h.Doc.IsDisposed) h.Doc.CommandWillStart -= h.CommandWillStart; } catch { }
        try { if (!h.Doc.IsDisposed) h.Doc.CommandEnded -= h.CommandEnded; } catch { }
        try { if (!h.Doc.IsDisposed) h.Doc.CommandCancelled -= h.CommandEnded; } catch { }
        try { if (!h.Doc.IsDisposed) h.Doc.CommandFailed -= h.CommandEnded; } catch { }
        try { if (!h.Doc.IsDisposed) h.Doc.BeginDocumentClose -= h.BeginClose; } catch { }
        try { if (!h.Db.IsDisposed) h.Db.ObjectModified -= h.ObjectModified; } catch { }
        try { if (!h.Db.IsDisposed) h.Db.ObjectErased -= h.ObjectErased; } catch { }
    }

    public void OnDocumentActivated(Document? doc)
    {
        _lastAutoOpenedZoneId = null;
        if (!IsDocAlive(doc))
        {
            RibbonBuilder.SetLoadScopeVisible(false);
            return;
        }
        AttachDocument(doc);
        SyncDocumentChrome(doc!);
    }

    public void OnIdle()
    {
        if (_activeCommandDepth > 0 || _suppressDbEvents || _inUndoCommand) return;
        var doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (!IsDocAlive(doc)) return;
        try
        {
            if (!doc!.Editor.IsQuiescent) return;
        }
        catch { return; }

        if (_selectionDirtyDoc == doc)
        {
            _selectionDirtyDoc = null;
            ProcessSelectionChangeSafe(doc);
        }

        if (_afterUndoDocs.Remove(doc))
        {
            // AI:read-only reload after UNDO/REDO; never call SaveProject or mutate DB here or AutoCAD undo stack corrupts
            _recountDocs.Remove(doc);
            _floorLblDocs.Remove(doc);
            _regenLblDocs.Remove(doc);
            try
            {
                var state = CadStorage.LoadProject(doc.Database, reconcile: true);
                SyncDocumentChromeReadOnly(doc, state);
                RefreshOpenWindows(doc, state);
                UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
            }
            catch { }
            return;
        }

        bool doRecount = _recountDocs.Remove(doc);
        bool doFloorLbl = _floorLblDocs.Remove(doc);
        bool doRegenLbl = _regenLblDocs.Remove(doc);
        if (doRecount || doFloorLbl || doRegenLbl)
            RefreshAfterExternalEdit(doc, doFloorLbl, doRegenLbl);
    }

    private static string NormalizeCmd(string? raw) => (raw ?? "").Trim().TrimStart('_', '.', '\'').ToUpperInvariant();
    private static bool IsUndoOrRedo(string cmd) => cmd is "U" or "UNDO" or "REDO" or "MREDO";

    private void SyncDocumentChrome(Document doc)
    {
        try
        {
            var state = CadStorage.LoadProject(doc.Database, reconcile: false);
            SyncDocumentChromeReadOnly(doc, state);
            if (_activeCommandDepth == 0 && doc.Editor.IsQuiescent)
                ApplyLayerStates(doc, state);
            UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
            if (_configWin.IsOpen) _configWin.PushState(state);
        }
        catch { }
    }

    private static void SyncDocumentChromeReadOnly(Document doc, ProjectState state)
    {
        RibbonBuilder.SetAutoLockChecked(state.AutoLock);
        bool covVisible = true;
        try
        {
            using var tr = doc.Database.TransactionManager.StartOpenCloseTransaction();
            covVisible = !CadHelpers.IsLayerOff(doc.Database, tr, Constants.PirCoverageLayer);
            tr.Commit();
        }
        catch { }
        RibbonBuilder.SetCoverageVisibleChecked(covVisible);
    }

    private void ProcessSelectionChangeSafe(Document doc)
    {
        if (_suppressDbEvents || _drawingZone || _drawingFloor || _inUndoCommand || _activeCommandDepth > 0) return;
        if (!IsDocAlive(doc) || AcadApp.DocumentManager.MdiActiveDocument != doc) return;
        try
        {
            if (!doc.Editor.IsQuiescent) return;
            var state = CadStorage.LoadProject(doc.Database, reconcile: false);
            UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: true);
        }
        catch { }
    }

    private void RefreshAfterExternalEdit(Document doc, bool updateFloorLabels, bool regenLabels)
    {
        if (!IsDocAlive(doc)) return;
        try
        {
            ProjectState? updated = null;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                _suppressDbEvents = true;
                try
                {
                    var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                    var state = CadStorage.LoadProject(doc.Database, tr, reconcile: true);
                    bool hasData = state.SetupCompleted || state.Zones.Count > 0 || state.References.Count > 0 || state.Buildings.Any(b => b.Floors.Count > 0);
                    if (hasData)
                    {
                        if (updateFloorLabels) RefreshFloorLabels(doc.Database, tr, state);
                        if (state.Zones.Count > 0 || state.References.Count > 0)
                        {
                            RecalculateAllZones(doc.Database, tr, state);
                            SyncZonePolylineColors(doc.Database, tr, state);
                            if (regenLabels && state.Zones.Count > 0)
                                RegenerateLabelsInTransaction(doc.Database, tr, state);
                        }
                        else if (regenLabels)
                        {
                            CadHelpers.EraseByTagPrefix(doc.Database, tr, "TXTK|LBL|");
                        }
                        CadStorage.SaveProject(doc.Database, tr, state);
                        updated = state;
                    }
                    // AI:MUST restore layer locks strictly BEFORE tr.Commit() - calling it in finally after Commit crashes AutoCAD
                    CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                    tr.Commit();
                }
                finally { _suppressDbEvents = false; }
            }

            if (updated != null)
            {
                RefreshOpenWindows(doc, updated);
                UpdateLoadScopeFromSelection(doc, updated, allowAutoOpenZones: false);
            }
        }
        catch { }
    }

    private IDisposable EnterCommand(Document doc, bool drawingFloor = false, bool drawingZone = false)
    {
        _activeCommandDepth++;
        if (drawingFloor) _drawingFloor = true;
        if (drawingZone) _drawingZone = true;
        if (IsDocAlive(doc))
        {
            try { ApplyLayerStates(doc, CadStorage.LoadProject(doc.Database, reconcile: false)); } catch { }
            CadHelpers.ReturnFocusToDrawing(doc);
        }
        return new ScopeExit(() =>
        {
            _activeCommandDepth = Math.Max(0, _activeCommandDepth - 1);
            if (drawingFloor) _drawingFloor = false;
            if (drawingZone) _drawingZone = false;
            var cur = AcadApp.DocumentManager.MdiActiveDocument;
            if (IsDocAlive(cur) && _activeCommandDepth == 0)
            {
                try { ApplyLayerStates(cur!, CadStorage.LoadProject(cur!.Database, reconcile: false)); } catch { }
            }
        });
    }

    private sealed class ScopeExit(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    private void CloseOtherPalettes(object? except)
    {
        if (except != _refsHost && _refsHost.IsOpen) _refsHost.ForceClose(invokeCallback: true);
        if (except != _floorsHost && _floorsHost.IsOpen) _floorsHost.ForceClose(invokeCallback: false);
        if (except != _zonesHost && _zonesHost.IsOpen) _zonesHost.ForceClose(invokeCallback: false);
        if (except != _manualHost && _manualHost.IsOpen) _manualHost.ForceClose(invokeCallback: false);
    }

    private void ApplyLayerStates(Document doc, ProjectState state)
    {
        if (!IsDocAlive(doc)) return;
        try
        {
            bool shouldLock = state.AutoLock && !IsAnyToolActive;
            bool needFloorChange = false;
            bool needLockChange = false;

            using (var rtr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)rtr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                if (lt.Has(Constants.FloorsLayer))
                {
                    var flRec = (LayerTableRecord)rtr.GetObject(lt[Constants.FloorsLayer], OpenMode.ForRead);
                    if (flRec.IsOff != !ShouldShowFloors) needFloorChange = true;
                }
                foreach (var ln in Constants.ManagedLayers)
                {
                    if (!lt.Has(ln)) continue;
                    var rec = (LayerTableRecord)rtr.GetObject(lt[ln], OpenMode.ForRead);
                    if (rec.IsLocked != shouldLock) { needLockChange = true; break; }
                }
                rtr.Commit();
            }

            if (!needFloorChange && !needLockChange) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                _suppressDbEvents = true;
                try
                {
                    if (needFloorChange) CadHelpers.SetLayerOff(doc.Database, tr, Constants.FloorsLayer, !ShouldShowFloors);
                    if (needLockChange) CadHelpers.SetManagedLayersLocked(doc.Database, tr, shouldLock);
                    tr.Commit();
                }
                finally { _suppressDbEvents = false; }
            }
            if (needFloorChange)
            {
                try { doc.Editor.Regen(); } catch { }
            }
        }
        catch { }
    }

    private void UpdateLoadScopeFromSelection(Document doc, ProjectState state, bool allowAutoOpenZones = false)
    {
        if (!IsDocAlive(doc)) return;
        try
        {
            var res = doc.Editor.SelectImplied();
            string? zoneId = null;
            if (res.Status == PromptStatus.OK && res.Value != null)
            {
                using var tr = doc.Database.TransactionManager.StartOpenCloseTransaction();
                foreach (ObjectId oid in res.Value.GetObjectIds())
                {
                    if (oid.IsNull || !oid.IsValid || oid.IsErased || oid.IsEffectivelyErased) continue;
                    var obj = tr.GetObject(oid, OpenMode.ForRead, false);
                    if (!CadStorage.TryGetTagParts(obj, out var parts)) continue;
                    if (parts[1] == "ZONE" && parts.Length >= 3)
                    {
                        zoneId = parts[2];
                        break;
                    }
                    if (parts[1] == "LBL" && parts.Length >= 4 && parts[2] == "ZONE")
                    {
                        zoneId = parts[3];
                        break;
                    }
                }
                tr.Commit();
            }

            if (zoneId != null)
            {
                var z = state.Zones.FirstOrDefault(x => x.Id == zoneId);
                if (z != null)
                {
                    var fn = FindFloorName(state, z.ControlFloorId);
                    LoadScopeViewModel.Instance.Update($"{z.Name} · {fn}", z.Counts.Gear, z.Counts.Controls, z.Counts.CurrentMa, state.Settings, z.ColorIndex);
                    RibbonBuilder.SetLoadScopeVisible(true);

                    if (allowAutoOpenZones && !_refsHost.IsOpen && !_floorsHost.IsOpen && !_manualHost.IsOpen)
                    {
                        if (_zonesHost.IsOpen)
                        {
                            if (_lastAutoOpenedZoneId != zoneId)
                            {
                                _lastAutoOpenedZoneId = zoneId;
                                var plan = LiveLinkCalculator.Calculate(state);
                                _zonesHost.Refresh(state, plan, BuildZonesCallbacks(doc), focusZoneId: zoneId);
                            }
                        }
                        else if (_lastAutoOpenedZoneId != zoneId)
                        {
                            _lastAutoOpenedZoneId = zoneId;
                            OpenZonesFocused(doc, state, zoneId);
                        }
                    }
                    return;
                }
            }
            else
            {
                _lastAutoOpenedZoneId = null;
            }
            RibbonBuilder.SetLoadScopeVisible(_zonesHost.IsOpen && state.Zones.Count > 0);
        }
        catch { }
    }

    // AI:enforces Step 1 (Setup) -> Step 2 (References) workflow gate
    public bool EnsureReadyForTool(Document doc, bool requireRefs = true)
    {
        var state = CadStorage.LoadProject(doc.Database);
        if (!state.SetupCompleted)
        {
            if (!RunSetup(doc)) return false;
            state = CadStorage.LoadProject(doc.Database);
            if (requireRefs && !state.ReferencesCompleted)
            {
                OpenReferences(doc);
                return false;
            }
        }
        if (requireRefs && !state.ReferencesCompleted)
        {
            OpenReferences(doc);
            return false;
        }
        return true;
    }

    public bool RunSetup(Document doc)
    {
        using var cmdScope = EnterCommand(doc);
        var state = CadStorage.LoadProject(doc.Database);
        bool wasCompleted = state.SetupCompleted;
        bool isMm = CadHelpers.IsMillimeters(doc.Database);
        var dlg = new SetupWindow();
        if (!dlg.Show(state, isMm, CadHelpers.UnitsDisplayName(doc.Database.Insunits)))
            return false;

        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                if (dlg.SwitchToMm) doc.Database.Insunits = UnitsValue.Millimeters;
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                LiveLinkCalculator.EnsureStructure(state);
                LiveLinkCalculator.ReassignZoneNamesAndColors(state);
                if (state.Zones.Count > 0)
                {
                    RecalculateAllZones(doc.Database, tr, state);
                    SyncZonePolylineColors(doc.Database, tr, state);
                    RegenerateLabelsInTransaction(doc.Database, tr, state);
                }
                CadStorage.SaveProject(doc.Database, tr, state);
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }
        RefreshOpenWindows(doc, state);
        if (!wasCompleted && !state.ReferencesCompleted)
            OpenReferences(doc);
        return true;
    }

    public void OpenReferences(Document doc)
    {
        var state = CadStorage.LoadProject(doc.Database);
        if (!state.SetupCompleted)
        {
            if (!RunSetup(doc)) return;
            state = CadStorage.LoadProject(doc.Database);
        }

        CloseOtherPalettes(_refsHost);
        if (state.References.Count == 0)
            PopulateDiscoveredReferences(doc.Database, state);
        else
            UpdateReferenceCounts(doc.Database, state);

        ReferenceClassifier.SortAlphabetically(state.References);

        _refsHost.Open(doc, state,
            onSaveAndClose: markDone =>
            {
                if (!IsDocAlive(doc)) return;
                try
                {
                    using (doc.LockDocument())
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        _suppressDbEvents = true;
                        try
                        {
                            var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                            var fresh = CadStorage.LoadProject(doc.Database, tr);
                            fresh.Settings.EmergencyMode = state.Settings.EmergencyMode;
                            fresh.References = state.References;
                            if (markDone) fresh.ReferencesCompleted = true;
                            RecalculateAllZones(doc.Database, tr, fresh);
                            if (fresh.Zones.Count > 0)
                                RegenerateLabelsInTransaction(doc.Database, tr, fresh);
                            CadStorage.SaveProject(doc.Database, tr, fresh);
                            CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                            tr.Commit();
                            state = fresh;
                        }
                        finally { _suppressDbEvents = false; }
                    }
                    ApplyLayerStates(doc, state);
                    RefreshOpenWindows(doc, state);
                    UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
                }
                catch { }
            },
            onPick: rule =>
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var fresh = CadStorage.LoadProject(doc.Database, tr);
                    fresh.Settings.EmergencyMode = state.Settings.EmergencyMode;
                    fresh.References = state.References;
                    CadStorage.SaveProject(doc.Database, tr, fresh);
                    tr.Commit();
                }
                PendingPickRuleId = rule.Id;
                CadHelpers.SendCommandToViewport(doc, "_.TXLL_PICKREF");
            },
            onRescan: () =>
            {
                PopulateDiscoveredReferences(doc.Database, state);
                ReferenceClassifier.SortAlphabetically(state.References);
                _refsHost.RefreshCounts(state);
            });
        ApplyLayerStates(doc, state);
    }

    public void RunPickForReference(Document doc)
    {
        var ruleId = PendingPickRuleId;
        PendingPickRuleId = null;
        if (string.IsNullOrEmpty(ruleId)) return;

        using var cmdScope = EnterCommand(doc);
        var state = CadStorage.LoadProject(doc.Database);
        var rule = state.References.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return;

        var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT,INSERT") });
        var opts = new PromptSelectionOptions
        {
            MessageForAdding = $"\nSelect text, blocks, or block references to count toward '{rule.Ref}': "
        };
        var sel = doc.Editor.GetSelection(opts, filter);
        if (sel.Status == PromptStatus.OK && sel.Value != null)
        {
            var pickedBlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pickedHandles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId oid in sel.Value.GetObjectIds())
                {
                    if (oid.IsErased) continue;
                    var ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (ent == null || CadStorage.GetTag(ent) != null) continue;
                    pickedHandles.Add(CadStorage.HandleStr(ent));
                    if (ent is BlockReference br)
                    {
                        var bn = CadHelpers.GetEffectiveBlockName(br, tr);
                        if (!bn.StartsWith('*')) pickedBlocks.Add(bn);
                    }
                }
                tr.Commit();
            }

            bool matchAllOfBlock = false;
            if (pickedBlocks.Count > 0)
            {
                matchAllOfBlock = PromptDialog.Confirm("Match block references",
                    $"Match ALL instances of block(s): {string.Join(", ", pickedBlocks)} across the drawing?\n(Choose 'Selected only' to count only the {pickedHandles.Count} selected object(s).)",
                    "Match all instances", "Selected only");
            }

            if (matchAllOfBlock)
            {
                foreach (var bn in pickedBlocks)
                    if (!rule.MatchedBlockNames.Contains(bn, StringComparer.OrdinalIgnoreCase))
                        rule.MatchedBlockNames.Add(bn);
            }
            else
            {
                foreach (var h in pickedHandles)
                    if (!rule.MatchedHandles.Contains(h, StringComparer.OrdinalIgnoreCase))
                        rule.MatchedHandles.Add(h);
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                CadStorage.SaveProject(doc.Database, tr, state);
                tr.Commit();
            }
        }

        UpdateReferenceCounts(doc.Database, state);
        if (_refsHost.IsOpen) _refsHost.RefreshCounts(state);
        else OpenReferences(doc);
    }

    private static void PopulateDiscoveredReferences(Database db, ProjectState state)
    {
        var found = CadScanner.DiscoverCandidateReferences(db);
        var existing = state.References.ToDictionary(r => r.Ref, StringComparer.OrdinalIgnoreCase);
        foreach (var (tok, cnt) in found)
        {
            if (existing.TryGetValue(tok, out var ex))
                ex.LastSeenCount = cnt;
            else
            {
                var r = ReferenceClassifier.Classify(tok, state.Settings.EmergencyMode);
                r.LastSeenCount = cnt;
                state.References.Add(r);
            }
        }
        UpdateReferenceCounts(db, state);
    }

    private static void UpdateReferenceCounts(Database db, ProjectState state)
    {
        using var tr = db.TransactionManager.StartOpenCloseTransaction();
        CadScanner.ScanAllDevices(db, tr, state, out var counts);
        foreach (var r in state.References)
            r.LastSeenCount = counts.GetValueOrDefault(r.Id);
        tr.Commit();
    }

    public void OpenFloors(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        CloseOtherPalettes(_floorsHost);
        var state = CadStorage.LoadProject(doc.Database);
        bool hadNoFloors = !state.Buildings.Any(b => b.Floors.Count > 0);
        _floorsHost.Open(doc, state, BuildFloorsCallbacks(doc), onClosed: () =>
        {
            if (IsDocAlive(doc)) ApplyLayerStates(doc, CadStorage.LoadProject(doc.Database, reconcile: false));
        }, expandNewFloor: hadNoFloors);
        ApplyLayerStates(doc, state);
    }

    private FloorsCallbacks BuildFloorsCallbacks(Document doc) => new()
    {
        OnAddFloor = (b, name) =>
        {
            PendingFloorBuildingId = b.Id;
            PendingFloorName = name;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_ADDFLOOR");
        },
        OnRenameFloor = (f, newName) => MutateAndSave(doc, (s, _) =>
        {
            var fl = s.Buildings.SelectMany(x => x.Floors).FirstOrDefault(x => x.Id == f.Id);
            if (fl != null && !string.IsNullOrWhiteSpace(newName)) fl.Name = newName;
        }, refreshFloorLabels: true, regenerateLabels: true),
        OnRenameBuilding = (b, newName) => MutateAndSave(doc, (s, _) =>
        {
            var bl = s.Buildings.FirstOrDefault(x => x.Id == b.Id);
            if (bl != null) bl.Name = newName;
        }),
        OnRedrawFloor = f =>
        {
            PendingRedrawFloorId = f.Id;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_REDRAWFLOOR");
        },
        OnSetMainFloor = (b, f) => MutateAndSave(doc, (s, _) =>
        {
            var bl = s.Buildings.FirstOrDefault(x => x.Id == b.Id);
            if (bl != null) bl.MainFloorId = f.Id;
            if (!s.Settings.SeparateBuildings) s.MainFloorId = f.Id;
        }, regenerateLabels: true),
        OnSaveFloorOverride = (bId, fId, servedFrom, useGw, localHw) => MutateAndSave(doc, (s, _) =>
        {
            var fl = s.Buildings.FirstOrDefault(x => x.Id == bId)?.Floors.FirstOrDefault(x => x.Id == fId);
            if (fl == null) return;
            fl.ServedFromFloorId = servedFrom;
            fl.UseGateways = useGw;
            fl.LocalHardware = localHw;
        }, regenerateLabels: true),
        OnDeleteFloor = (b, f) => DeleteFloor(doc, b.Id, f.Id)
    };

    public void RunAddFloorCommand(Document doc)
    {
        var bId = PendingFloorBuildingId;
        var name = PendingFloorName;
        PendingFloorBuildingId = null;
        PendingFloorName = null;
        if (string.IsNullOrEmpty(bId) || string.IsNullOrEmpty(name)) return;

        using var cmdScope = EnterCommand(doc, drawingFloor: true);
        if (!TryPickRectangle(doc.Editor, $"Specify first corner of '{name}' bounding box:", $"Specify opposite corner of '{name}':", Constants.AciFloor, out var p0, out var p1))
            return;

        ProjectState state;
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                CadHelpers.SetLayerOff(doc.Database, tr, Constants.FloorsLayer, false);
                state = CadStorage.LoadProject(doc.Database, tr);
                var b = state.Buildings.FirstOrDefault(x => x.Id == bId) ?? state.Buildings[0];
                var floor = new FloorModel { Id = ProjectState.NewId("floor"), Name = name };
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = CadHelpers.CreateRectPolyline(p0, p1, Constants.FloorsLayer, CadHelpers.Aci(Constants.AciFloor), Constants.FloorLineWidthMm);
                pl.Linetype = Constants.Cat6LinetypeName;
                pl.Plinegen = true;
                ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                CadStorage.SetTag(pl, tr, doc.Database, StorageCodec.MakeFloorTag(floor.Id));

                var lbl = CadBlocks.CreateFloorLabel(doc.Database, tr, ms, floor, CadHelpers.PolylineBounds(pl));
                floor.BoundaryHandle = CadStorage.HandleStr(pl);
                floor.LabelHandle = CadStorage.HandleStr(lbl);
                b.Floors.Add(floor);
                if (string.IsNullOrEmpty(b.MainFloorId)) b.MainFloorId = floor.Id;
                if (string.IsNullOrEmpty(state.MainFloorId)) state.MainFloorId = floor.Id;

                LiveLinkCalculator.ReassignZoneNamesAndColors(state);
                if (state.Zones.Count > 0)
                {
                    RecalculateAllZones(doc.Database, tr, state);
                    RegenerateLabelsInTransaction(doc.Database, tr, state);
                }
                CadStorage.SaveProject(doc.Database, tr, state);
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }
        RefreshOpenWindows(doc, state);
    }

    public void RunRedrawFloorCommand(Document doc)
    {
        var fId = PendingRedrawFloorId;
        PendingRedrawFloorId = null;
        if (string.IsNullOrEmpty(fId)) return;

        using var cmdScope = EnterCommand(doc, drawingFloor: true);
        var state = CadStorage.LoadProject(doc.Database);
        var floor = state.Buildings.SelectMany(b => b.Floors).FirstOrDefault(f => f.Id == fId);
        if (floor == null) return;

        if (!TryPickRectangle(doc.Editor, $"Specify new first corner for '{floor.Name}':", "Specify opposite corner:", Constants.AciFloor, out var p0, out var p1))
            return;

        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                state = CadStorage.LoadProject(doc.Database, tr);
                floor = state.Buildings.SelectMany(b => b.Floors).FirstOrDefault(f => f.Id == fId);
                if (floor == null) return;
                if (CadStorage.TryGetObjectId(doc.Database, floor.BoundaryHandle, out var oldB)) CadHelpers.SafeErase(tr, oldB);
                if (CadStorage.TryGetObjectId(doc.Database, floor.LabelHandle, out var oldL)) CadHelpers.SafeErase(tr, oldL);

                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var pl = CadHelpers.CreateRectPolyline(p0, p1, Constants.FloorsLayer, CadHelpers.Aci(Constants.AciFloor), Constants.FloorLineWidthMm);
                pl.Linetype = Constants.Cat6LinetypeName; pl.Plinegen = true;
                ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                CadStorage.SetTag(pl, tr, doc.Database, StorageCodec.MakeFloorTag(floor.Id));
                var lbl = CadBlocks.CreateFloorLabel(doc.Database, tr, ms, floor, CadHelpers.PolylineBounds(pl));
                floor.BoundaryHandle = CadStorage.HandleStr(pl);
                floor.LabelHandle = CadStorage.HandleStr(lbl);
                if (state.Zones.Count > 0)
                {
                    RecalculateAllZones(doc.Database, tr, state);
                    RegenerateLabelsInTransaction(doc.Database, tr, state);
                }
                CadStorage.SaveProject(doc.Database, tr, state);
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }
        RefreshOpenWindows(doc, state);
    }

    private void DeleteFloor(Document doc, string bId, string fId)
    {
        MutateAndSave(doc, (s, tr) =>
        {
            var b = s.Buildings.FirstOrDefault(x => x.Id == bId);
            var f = b?.Floors.FirstOrDefault(x => x.Id == fId);
            if (b == null || f == null) return;
            if (CadStorage.TryGetObjectId(doc.Database, f.BoundaryHandle, out var ob)) CadHelpers.SafeErase(tr, ob);
            if (CadStorage.TryGetObjectId(doc.Database, f.LabelHandle, out var ol)) CadHelpers.SafeErase(tr, ol);
            foreach (var z in s.Zones.Where(z => z.ControlFloorId == fId).ToList())
            {
                foreach (var bd in z.Boundaries)
                    if (CadStorage.TryGetObjectId(doc.Database, bd.PolylineHandle, out var zb)) CadHelpers.SafeErase(tr, zb);
                CadHelpers.EraseByTagPrefix(doc.Database, tr, $"TXTK|LBL|ZONE|{z.Id}");
                s.Zones.Remove(z);
            }
            b.Floors.Remove(f);
            foreach (var other in b.Floors)
                if (other.ServedFromFloorId == fId) other.ServedFromFloorId = null;
        }, syncZoneColors: true, regenerateLabels: true);
    }

    private static void RefreshFloorLabels(Database db, Transaction tr, ProjectState state)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        foreach (var f in state.Buildings.SelectMany(b => b.Floors))
        {
            if (!CadStorage.TryGetObjectId(db, f.BoundaryHandle, out var bid)) continue;
            if (tr.GetObject(bid, OpenMode.ForRead, false) is not AcadPolyline pl) continue;
            var bb = CadHelpers.PolylineBounds(pl);
            if (CadStorage.TryGetObjectId(db, f.LabelHandle, out var lid)) CadHelpers.SafeErase(tr, lid);
            var lbl = CadBlocks.CreateFloorLabel(db, tr, ms, f, bb);
            f.LabelHandle = CadStorage.HandleStr(lbl);
        }
    }

    public void OpenZones(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        var state = CadStorage.LoadProject(doc.Database);
        if (!state.Buildings.Any(b => b.Floors.Count > 0))
        {
            PromptDialog.Info("Define floors first",
                "At least one floor must be defined before creating zones.\nZones are assigned to floors and auto-named per floor (A1, A2, B1...).\n\nOpening Floors now.");
            OpenFloors(doc);
            return;
        }

        CloseOtherPalettes(_zonesHost);
        state = RecountAndLoad(doc);
        var plan = LiveLinkCalculator.Calculate(state);
        bool startDrawing = state.Zones.Count == 0;
        _zonesHost.Open(doc, state, plan, BuildZonesCallbacks(doc), onClosed: () =>
        {
            if (!IsDocAlive(doc)) return;
            _switchingZoneMode = false;
            LiveZoneDescription = PendingZoneDescription = null;
            if (_drawingZone) CadHelpers.SendCommand(doc, "\x03\x03", activate: false);
            var st = CadStorage.LoadProject(doc.Database, reconcile: false);
            ApplyLayerStates(doc, st);
            UpdateLoadScopeFromSelection(doc, st, allowAutoOpenZones: false);
        }, expandNew: startDrawing);
        ApplyLayerStates(doc, state);
        UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
        if (startDrawing)
        {
            PendingZonePolyline = false;
            PendingZoneDescription = LiveZoneDescription = "";
            PendingAddBoundaryZoneId = null;
            _zonesHost.SuspendAutoClose = true;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_DRAWZONE");
        }
    }

    private void OpenZonesFocused(Document doc, ProjectState state, string zoneId)
    {
        var plan = LiveLinkCalculator.Calculate(state);
        _zonesHost.Open(doc, state, plan, BuildZonesCallbacks(doc), onClosed: () =>
        {
            if (!IsDocAlive(doc)) return;
            _switchingZoneMode = false;
            LiveZoneDescription = PendingZoneDescription = null;
            if (_drawingZone) CadHelpers.SendCommand(doc, "\x03\x03", activate: false);
            var st = CadStorage.LoadProject(doc.Database, reconcile: false);
            ApplyLayerStates(doc, st);
            UpdateLoadScopeFromSelection(doc, st, allowAutoOpenZones: false);
        }, focusZoneId: zoneId, preserveDwgFocus: true, expandNew: false);
        ApplyLayerStates(doc, state);
    }

    private ZonesCallbacks BuildZonesCallbacks(Document doc) => new()
    {
        OnStartNewZone = (isPoly, desc) =>
        {
            if (!IsDocAlive(doc)) return;
            PendingZonePolyline = isPoly;
            PendingZoneDescription = desc;
            LiveZoneDescription = desc;
            PendingAddBoundaryZoneId = null;
            _switchingZoneMode = _drawingZone;
            _zonesHost.SuspendAutoClose = true;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_DRAWZONE", cancelCurrent: _drawingZone);
        },
        OnDraftDescriptionChanged = desc =>
        {
            PendingZoneDescription = desc;
            LiveZoneDescription = desc;
        },
        OnCancelNewZone = () =>
        {
            _switchingZoneMode = false;
            PendingZoneDescription = LiveZoneDescription = null;
            if (IsDocAlive(doc) && _drawingZone)
                CadHelpers.SendCommand(doc, "\x03\x03", activate: false);
        },
        OnFocusDrawing = () =>
        {
            if (!IsDocAlive(doc)) return;
            if (_drawingZone) CadHelpers.ReturnFocusToDrawing(doc);
            else
            {
                _zonesHost.SuspendAutoClose = true;
                CadHelpers.SendCommandToViewport(doc, "_.TXLL_DRAWZONE");
            }
        },
        OnAddBoundary = (z, isPoly) =>
        {
            if (!IsDocAlive(doc)) return;
            PendingZonePolyline = isPoly;
            PendingZoneDescription = LiveZoneDescription = null;
            PendingAddBoundaryZoneId = z.Id;
            _switchingZoneMode = false;
            _zonesHost.SuspendAutoClose = true;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_DRAWZONE", cancelCurrent: _drawingZone);
        },
        OnSelectZone = z =>
        {
            if (_drawingZone)
            {
                _switchingZoneMode = false;
                PendingZoneDescription = LiveZoneDescription = null;
                CadHelpers.SendCommand(doc, "\x03\x03", activate: false);
                _zonesHost.CloseNewZoneCard();
            }
            SelectAndZoomZone(doc, z.Id);
        },
        OnSaveZoneDesc = (z, desc) => MutateAndSave(doc, (s, _) =>
        {
            var zm = s.Zones.FirstOrDefault(x => x.Id == z.Id);
            if (zm != null) zm.Description = desc;
        }, regenerateLabels: true),
        OnSetControlFloor = (z, floorId) => MutateAndSave(doc, (s, _) =>
        {
            var zm = s.Zones.FirstOrDefault(x => x.Id == z.Id);
            if (zm != null) zm.ControlFloorId = floorId;
            LiveLinkCalculator.ReassignZoneNamesAndColors(s);
        }, syncZoneColors: true, regenerateLabels: true),
        OnDeleteZone = z => DeleteZone(doc, z.Id)
    };

    public void RunDrawZoneCommand(Document doc)
    {
        bool asPoly = PendingZonePolyline;
        string? newDesc = PendingZoneDescription;
        string? appendZoneId = PendingAddBoundaryZoneId;
        PendingZonePolyline = false;
        PendingZoneDescription = null;
        PendingAddBoundaryZoneId = null;
        _switchingZoneMode = false;
        _zonesHost.SuspendAutoClose = false;

        using var cmdScope = EnterCommand(doc, drawingZone: true);
        List<DetectedDevice> cachedDevices;
        List<(string FloorId, BBox2 Bounds)> floorBounds;
        ProjectState state;
        List<List<Pt2>> existingSiblings = new();
        ZoneModel? existingZone = null;

        using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
        {
            state = CadStorage.LoadProject(doc.Database, tr);
            if (!state.Buildings.Any(b => b.Floors.Count > 0))
            {
                tr.Commit();
                PromptDialog.Info("Define floors first", "Define at least one floor before drawing zones.");
                OpenFloors(doc);
                return;
            }
            cachedDevices = CadScanner.ScanAllDevices(doc.Database, tr, state, out _);
            floorBounds = CadScanner.LoadFloorBounds(doc.Database, tr, state);
            if (appendZoneId != null)
            {
                existingZone = state.Zones.FirstOrDefault(z => z.Id == appendZoneId);
                if (existingZone != null)
                {
                    foreach (var bd in existingZone.Boundaries)
                        if (CadStorage.TryGetObjectId(doc.Database, bd.PolylineHandle, out var oid) &&
                            tr.GetObject(oid, OpenMode.ForRead, false) is AcadPolyline epl)
                            existingSiblings.Add(CadHelpers.PolylineToPolygon(epl));
                }
            }
            tr.Commit();
        }

        int maxMa = LiveLinkCalculator.GetMaxCurrentMa(state.Settings);
        RibbonBuilder.SetLoadScopeVisible(true);

        short LiveUpdate(List<Pt2> candidatePoly)
        {
            var polys = new List<List<Pt2>>(existingSiblings) { candidatePoly };
            var counts = CadScanner.CountDevicesInPolygons(cachedDevices, polys, state.Settings.EmergencyMode, existingZone?.Id);
            string zLabel;
            int clrIdx;
            if (existingZone != null)
            {
                zLabel = $"{existingZone.Name} (+area)";
                clrIdx = existingZone.ColorIndex;
            }
            else
            {
                var fid = Geometry2D.FindBestContainingFloor(candidatePoly, floorBounds) ?? state.Buildings.First(b => b.Floors.Count > 0).Floors[0].Id;
                zLabel = $"{LiveLinkCalculator.GetNextZoneName(state, fid)} · {FindFloorName(state, fid)}";
                clrIdx = state.Zones.Count;
            }
            LoadScopeViewModel.Instance.Update(zLabel, counts.Gear, counts.Controls, counts.CurrentMa, state.Settings, clrIdx);
            if (counts.Gear > Catalog.MaxAddressesPerLine || counts.Controls > Catalog.MaxAddressesPerLine || counts.CurrentMa > maxMa) return 1;
            if (counts.Gear > Catalog.MaxAddressesPerLine * 0.9 || counts.Controls > Catalog.MaxAddressesPerLine * 0.9 || counts.CurrentMa > maxMa * 0.9) return 40;
            return 3;
        }

        List<Pt2>? drawnPts = asPoly
            ? PickPolygonWithLiveScope(doc.Editor, LiveUpdate)
            : PickRectOrSwitchToPoly(doc.Editor, LiveUpdate);

        if (drawnPts == null || drawnPts.Count < 3 || Geometry2D.PolygonArea(drawnPts) < 100.0)
        {
            if (!_switchingZoneMode && appendZoneId == null)
            {
                LiveZoneDescription = null;
                _zonesHost.CloseNewZoneCard();
            }
            UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
            return;
        }

        string detectedFloorId = Geometry2D.FindBestContainingFloor(drawnPts, floorBounds)
            ?? state.Buildings.First(b => b.Floors.Count > 0).Floors[0].Id;

        string createdZoneId;
        var spannedFloors = new HashSet<string>();

        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                state = CadStorage.LoadProject(doc.Database, tr);
                var zone = appendZoneId != null ? state.Zones.FirstOrDefault(z => z.Id == appendZoneId) : null;
                if (zone == null)
                {
                    string finalDesc = (LiveZoneDescription ?? newDesc ?? "").Trim();
                    zone = new ZoneModel
                    {
                        Id = ProjectState.NewId("zone"),
                        Description = finalDesc,
                        ControlFloorId = detectedFloorId,
                        ColorIndex = state.Zones.Count
                    };
                    state.Zones.Add(zone);
                    LiveZoneDescription = null;
                }
                createdZoneId = zone.Id;
                var boundaryId = ProjectState.NewId("zb");

                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var verts = drawnPts.Select(p => new BulgeVertex(p.X, p.Y)).ToList();
                var pl = CadHelpers.CreatePolyline(verts, true, Constants.DefaultLayer, CadHelpers.ZoneColor(zone.ColorIndex), Constants.ZoneLineWidthMm);
                ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                CadStorage.SetTag(pl, tr, doc.Database, StorageCodec.MakeZoneTag(zone.Id, boundaryId));

                zone.Boundaries.Add(new ZoneBoundaryModel
                {
                    Id = boundaryId,
                    PolylineHandle = CadStorage.HandleStr(pl),
                    FloorId = detectedFloorId
                });

                LiveLinkCalculator.ReassignZoneNamesAndColors(state);
                SyncZonePolylineColors(doc.Database, tr, state);
                RecalculateAllZones(doc.Database, tr, state);
                RegenerateLabelsInTransaction(doc.Database, tr, state);
                CadStorage.SaveProject(doc.Database, tr, state);

                foreach (var bd in zone.Boundaries)
                    if (!string.IsNullOrEmpty(bd.FloorId)) spannedFloors.Add(bd.FloorId);

                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }

        if (spannedFloors.Count > 1)
            PromptAndSetZoneControlFloor(doc, createdZoneId, spannedFloors.ToList());

        state = CadStorage.LoadProject(doc.Database);
        RefreshOpenWindows(doc, state, focusZoneId: createdZoneId, collapseNewZone: appendZoneId == null);
        var cz = state.Zones.FirstOrDefault(z => z.Id == createdZoneId);
        if (cz != null)
        {
            LoadScopeViewModel.Instance.Update($"{cz.Name} · {FindFloorName(state, cz.ControlFloorId)}", cz.Counts.Gear, cz.Counts.Controls, cz.Counts.CurrentMa, state.Settings, cz.ColorIndex);
            RibbonBuilder.SetLoadScopeVisible(true);
        }
    }

    private void PromptAndSetZoneControlFloor(Document doc, string zoneId, List<string>? restrictFloorIds)
    {
        var state = CadStorage.LoadProject(doc.Database);
        var zone = state.Zones.FirstOrDefault(z => z.Id == zoneId);
        if (zone == null) return;
        var allFloors = state.Buildings.SelectMany(b => b.Floors).ToList();
        var candidates = restrictFloorIds != null && restrictFloorIds.Count > 0
            ? allFloors.Where(f => restrictFloorIds.Contains(f.Id)).ToList()
            : allFloors;
        if (candidates.Count <= 1) return;

        var chosen = PromptDialog.Choice($"Controlling floor for {zone.Name}",
            $"Zone {zone.Name} spans multiple floors. Choose which floor controls this DALI circuit (it will be assigned to that floor in the configurator):",
            candidates.Select(f => (f.Id, string.IsNullOrWhiteSpace(f.Name) ? "Floor" : f.Name,
                f.Id == zone.ControlFloorId ? "Current controlling floor" : (string?)null)).ToList(),
            zone.ControlFloorId);
        if (string.IsNullOrEmpty(chosen) || chosen == zone.ControlFloorId) return;

        MutateAndSave(doc, (s, _) =>
        {
            var zm = s.Zones.FirstOrDefault(z => z.Id == zoneId);
            if (zm != null) zm.ControlFloorId = chosen;
            LiveLinkCalculator.ReassignZoneNamesAndColors(s);
        }, syncZoneColors: true, regenerateLabels: true);
    }

    private void DeleteZone(Document doc, string zoneId)
    {
        MutateAndSave(doc, (s, tr) =>
        {
            var z = s.Zones.FirstOrDefault(x => x.Id == zoneId);
            if (z != null)
            {
                foreach (var bd in z.Boundaries)
                    if (CadStorage.TryGetObjectId(doc.Database, bd.PolylineHandle, out var oid))
                        CadHelpers.SafeErase(tr, oid);
                s.Zones.Remove(z);
            }
            LiveLinkCalculator.ReassignZoneNamesAndColors(s);
            CadHelpers.EraseByTagPrefix(doc.Database, tr, $"TXTK|LBL|ZONE|{zoneId}");
        }, syncZoneColors: true, regenerateLabels: true);
    }

    private void SelectAndZoomZone(Document doc, string zoneId)
    {
        try
        {
            ProjectState state;
            var ids = new List<ObjectId>();
            var allPts = new List<Pt2>();
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                state = CadStorage.LoadProject(doc.Database, tr, reconcile: false);
                var z = state.Zones.FirstOrDefault(x => x.Id == zoneId);
                if (z == null) return;
                foreach (var bd in z.Boundaries)
                {
                    if (CadStorage.TryGetObjectId(doc.Database, bd.PolylineHandle, out var oid) &&
                        tr.GetObject(oid, OpenMode.ForRead, false) is AcadPolyline pl)
                    {
                        ids.Add(oid);
                        allPts.AddRange(CadHelpers.PolylineToPolygon(pl));
                    }
                }
                tr.Commit();
            }
            _lastAutoOpenedZoneId = zoneId;
            if (ids.Count > 0) doc.Editor.SetImpliedSelection(ids.ToArray());
            if (allPts.Count > 0) CadHelpers.ZoomToBounds(doc.Editor, Geometry2D.GetBounds(allPts), 1.25);
            var zm = state.Zones.FirstOrDefault(x => x.Id == zoneId);
            if (zm != null)
            {
                LoadScopeViewModel.Instance.Update($"{zm.Name} · {FindFloorName(state, zm.ControlFloorId)}", zm.Counts.Gear, zm.Counts.Controls, zm.Counts.CurrentMa, state.Settings, zm.ColorIndex);
                RibbonBuilder.SetLoadScopeVisible(true);
            }
            CadHelpers.ReturnFocusToDrawing(doc);
        }
        catch { }
    }

    public void RunPb4Placement(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);

        ObjectId pb4BtrId;
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
            pb4BtrId = CadBlocks.EnsurePb4Block(doc.Database, tr);
            tr.Commit();
        }

        int placed = 0;
        while (true)
        {
            using var preview = new BlockReference(Point3d.Origin, pb4BtrId);
            var jig = new BlockPlaceJig(preview, "Click to place PB4 block (ESC to finish):");
            var res = doc.Editor.Drag(jig);
            if (res.Status != PromptStatus.OK) break;

            ProjectState state;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                _suppressDbEvents = true;
                try
                {
                    var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var br = CadBlocks.InsertBlockWithAttributes(doc.Database, tr, ms, pb4BtrId, jig.Position, 0, Constants.DefaultLayer);
                    CadStorage.SetTag(br, tr, doc.Database, StorageCodec.MakePb4Tag(ProjectState.NewId("pb4")));
                    state = CadStorage.LoadProject(doc.Database, tr);
                    RecalculateAllZones(doc.Database, tr, state);
                    if (state.Zones.Count > 0)
                        RegenerateLabelsInTransaction(doc.Database, tr, state);
                    CadStorage.SaveProject(doc.Database, tr, state);
                    CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                    tr.Commit();
                    placed++;
                }
                finally { _suppressDbEvents = false; }
            }
            RefreshOpenWindows(doc, state);
        }
        if (placed > 0) doc.Editor.WriteMessage($"\nPlaced {placed} PB4 block(s).");
    }

    public void OpenManualAddress(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        try
        {
            CloseOtherPalettes(_manualHost);
            PendingManualKind = ManualAddressKind.Gear;
            _manualSessionCount = 0;
            _switchingManualKind = false;

            _manualHost.Open(doc, PendingManualKind,
                onSelectKind: kind =>
                {
                    if (!IsDocAlive(doc)) return;
                    PendingManualKind = kind;
                    _switchingManualKind = true;
                    _manualHost.SuspendAutoClose = true;
                    CadHelpers.SendCommandToViewport(doc, "_.TXLL_MANADDR_PLACE", cancelCurrent: _inManualPlaceLoop);
                },
                onClosed: () =>
                {
                    _switchingManualKind = false;
                    if (IsDocAlive(doc))
                    {
                        if (_inManualPlaceLoop)
                            CadHelpers.SendCommand(doc, "\x03\x03", activate: false);
                        ApplyLayerStates(doc, CadStorage.LoadProject(doc.Database, reconcile: false));
                    }
                });

            ApplyLayerStates(doc, CadStorage.LoadProject(doc.Database, reconcile: false));
            _manualHost.SuspendAutoClose = true;
            CadHelpers.SendCommandToViewport(doc, "_.TXLL_MANADDR_PLACE");
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            PromptDialog.Info("Manual address error", $"Could not open Manual address palette:\n{inner.Message}\n\n{inner.GetType().Name}");
        }
    }

    public void RunManualAddressPlacement(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        if (!_manualHost.IsOpen)
        {
            OpenManualAddress(doc);
            return;
        }

        _switchingManualKind = false;
        _manualHost.SuspendAutoClose = false;
        var kind = PendingManualKind;
        _inManualPlaceLoop = true;
        _manualHost.SetStatus(kind, _manualSessionCount);

        try
        {
            using var cmdScope = EnterCommand(doc);
            ObjectId btrId;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                btrId = kind == ManualAddressKind.Emergency
                    ? CadBlocks.EnsureCircleLabelBlock(doc.Database, tr, Constants.BlockLblEm, CadHelpers.Rgb(Constants.RgbEmergency))
                    : CadBlocks.EnsureCircleLabelBlock(doc.Database, tr, Constants.BlockLblGear, CadHelpers.Aci(Constants.AciGear));
                tr.Commit();
            }

            while (true)
            {
                using var preview = new BlockReference(Point3d.Origin, btrId);
                string kindLbl = kind == ManualAddressKind.Emergency ? "Emergency (DST)" : "DALI Gear";
                var jig = new BlockPlaceJig(preview, $"Click inside a zone to place manual {kindLbl} address (ESC to finish):");
                var res = doc.Editor.Drag(jig);
                if (res.Status != PromptStatus.OK) break;

                ProjectState? updatedState = null;
                string? targetZoneId = null;
                int placedAddr = 0;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    _suppressDbEvents = true;
                    try
                    {
                        var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                        var state = CadStorage.LoadProject(doc.Database, tr);
                        var zPolys = CadScanner.LoadZonePolygons(doc.Database, tr, state);
                        var zId = CadScanner.FindZoneIdAtPoint(new Pt2(jig.Position.X, jig.Position.Y), zPolys);
                        if (zId == null)
                        {
                            CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                            tr.Commit();
                            if (state.Zones.Count == 0)
                            {
                                PromptDialog.Info("No zones", "Draw a zone first so manual addresses can be assigned to a DALI circuit.");
                                break;
                            }
                            var pick = PromptDialog.Choice("Outside zone", "The clicked point is outside all zones. Assign this manual address to which zone?",
                                state.Zones.Select(z => (z.Id, z.Name, (string?)FindFloorName(state, z.ControlFloorId))).ToList());
                            if (string.IsNullOrEmpty(pick)) continue;
                            zId = pick;
                            // Re-open transaction to insert
                            using var tr2 = doc.Database.TransactionManager.StartTransaction();
                            var prev2 = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr2);
                            state = CadStorage.LoadProject(doc.Database, tr2);
                            placedAddr = InsertManualAddressInTx(doc.Database, tr2, state, btrId, jig.Position, kind, zId);
                            RecalculateAllZones(doc.Database, tr2, state);
                            RegenerateLabelsInTransaction(doc.Database, tr2, state);
                            CadStorage.SaveProject(doc.Database, tr2, state);
                            CadHelpers.RestoreLayerLocks(doc.Database, tr2, prev2);
                            tr2.Commit();
                            updatedState = state;
                            targetZoneId = zId;
                        }
                        else
                        {
                            placedAddr = InsertManualAddressInTx(doc.Database, tr, state, btrId, jig.Position, kind, zId);
                            RecalculateAllZones(doc.Database, tr, state);
                            RegenerateLabelsInTransaction(doc.Database, tr, state);
                            CadStorage.SaveProject(doc.Database, tr, state);
                            CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                            tr.Commit();
                            updatedState = state;
                            targetZoneId = zId;
                        }
                    }
                    finally { _suppressDbEvents = false; }
                }

                if (updatedState != null && targetZoneId != null)
                {
                    _manualSessionCount++;
                    var z = updatedState.Zones.FirstOrDefault(x => x.Id == targetZoneId);
                    string zName = z?.Name ?? "";
                    _manualHost.SetStatus(kind, _manualSessionCount, $"Placed {kindLbl} #{placedAddr} in {zName} - click next.");
                    if (z != null)
                    {
                        LoadScopeViewModel.Instance.Update($"{z.Name} · {FindFloorName(updatedState, z.ControlFloorId)}", z.Counts.Gear, z.Counts.Controls, z.Counts.CurrentMa, updatedState.Settings, z.ColorIndex);
                        RibbonBuilder.SetLoadScopeVisible(true);
                    }
                    RefreshOpenWindows(doc, updatedState);
                }
            }
        }
        finally
        {
            _inManualPlaceLoop = false;
            if (!_switchingManualKind && _manualHost.IsOpen)
                _manualHost.SetStatus(null, _manualSessionCount);
        }
    }

    private static int InsertManualAddressInTx(Database db, Transaction tr, ProjectState state, ObjectId btrId, Point3d pos, ManualAddressKind kind, string zId)
    {
        var zPolys = CadScanner.LoadZonePolygons(db, tr, state);
        var allDevices = CadScanner.ScanAllDevices(db, tr, state, out _);
        var byZone = CadScanner.AssignDevicesToZones(allDevices, zPolys);
        var zDevs = byZone.GetValueOrDefault(zId) ?? new();
        var planned = ZoneLabelPlanner.PlanZone(zId, zDevs, state.Settings.EmergencyMode);
        int nextAddr = ZoneLabelPlanner.NextAvailableGearAddress(
            planned.Where(p => p.Kind is DeviceLabelKind.Gear or DeviceLabelKind.Emergency).Select(p => p.Address));
        int nextOrd = zDevs.Where(d => d.IsManualAddress).Select(d => d.ManualOrder).DefaultIfEmpty(0).Max() + 1;

        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        var br = CadBlocks.InsertBlockWithAttributes(db, tr, ms, btrId, pos, 0, Constants.DefaultLayer,
            new Dictionary<string, string> { ["ADDR"] = nextAddr.ToString() });
        CadStorage.SetTag(br, tr, db, StorageCodec.MakeManualAddrTag(ProjectState.NewId("ma"), kind, zId, nextOrd));
        return nextAddr;
    }

    public void RunSensorCoverage(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);

        var sel = doc.Editor.SelectImplied();
        var selIds = sel.Status == PromptStatus.OK && sel.Value != null ? sel.Value.GetObjectIds() : Array.Empty<ObjectId>();

        List<ObjectId> selectedSensors;
        using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
        {
            selectedSensors = CadScanner.GetSelectedGeneratedSensors(doc.Database, tr, selIds);
            tr.Commit();
        }

        if (selectedSensors.Count > 0)
        {
            EditSelectedSensors(doc, selectedSensors);
            return;
        }

        int created = 0;
        ProjectState? updated = null;
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                var state = CadStorage.LoadProject(doc.Database, tr);
                var rawSensors = CadScanner.ScanRawSensors(doc.Database, tr, state);
                if (rawSensors.Count == 0)
                {
                    CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                    tr.Commit();
                    PromptDialog.Info("Sensor coverage",
                        "No ungenerated PIR / sensor references were found.\nTo change mounting height or sensor type, select one or more generated sensor blocks first, then click Sensor coverage.");
                    return;
                }

                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                foreach (var rs in rawSensors)
                {
                    var profile = Catalog.GetProfile(rs.SensorProfileId, rs.SensorTypeId);
                    double mh = rs.MountingHeightM > 0 ? rs.MountingHeightM : state.Settings.DefaultMountingHeightM;
                    var btrId = CadBlocks.EnsureSensorCoverageBlock(doc.Database, tr, profile, mh);
                    var br = CadBlocks.InsertBlockWithAttributes(doc.Database, tr, ms, btrId,
                        new Point3d(rs.Position.X, rs.Position.Y, 0), rs.RotationRad, Constants.DefaultLayer,
                        new Dictionary<string, string> { ["REF"] = rs.Ref });
                    CadStorage.SetTag(br, tr, doc.Database,
                        StorageCodec.MakeSensorTag(ProjectState.NewId("sen"), rs.SensorTypeId, profile.Id, mh, rs.Handle));
                    created++;
                }
                RecalculateAllZones(doc.Database, tr, state);
                if (state.Zones.Count > 0)
                    RegenerateLabelsInTransaction(doc.Database, tr, state);
                CadStorage.SaveProject(doc.Database, tr, state);
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
                updated = state;
            }
            finally { _suppressDbEvents = false; }
        }
        if (updated != null)
        {
            SyncDocumentChromeReadOnly(doc, updated);
            RefreshOpenWindows(doc, updated);
        }
        doc.Editor.WriteMessage($"\nGenerated {created} sensor coverage block(s) (Blue: radial | Grey: tangential).");
    }

    private void EditSelectedSensors(Document doc, List<ObjectId> sensorIds)
    {
        var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var profiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var heights = new HashSet<string>();
        double? lastH = null;

        using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
        {
            foreach (var id in sensorIds)
            {
                if (id.IsNull || id.IsErased) continue;
                var obj = tr.GetObject(id, OpenMode.ForRead);
                if (!CadStorage.TryGetTagParts(obj, out var p) || p.Length < 7) continue;
                types.Add(p[3]);
                profiles.Add(p[4]);
                heights.Add(p[5]);
                if (double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double h)) lastH = h;
            }
            tr.Commit();
        }

        var edit = SensorEditWindow.Prompt(
            sensorIds.Count,
            types.Count == 1 ? types.First() : null,
            profiles.Count == 1 ? profiles.First() : null,
            heights.Count == 1 ? lastH : null);
        if (edit == null) return;

        MutateAndSave(doc, (state, tr) =>
        {
            var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

            foreach (var id in sensorIds)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForWrite, false, true) is not BlockReference oldBr) continue;
                if (!CadStorage.TryGetTagParts(oldBr, out var p) || p.Length < 7) continue;
                string sId = p[2];
                string sType = edit.SensorTypeId ?? p[3];
                string sProf = edit.ProfileId ?? (edit.SensorTypeId != null ? Catalog.GetSensor(sType).DefaultProfileId : p[4]);
                double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double oldH);
                double sMh = edit.MountingHeightM ?? (oldH > 0 ? oldH : state.Settings.DefaultMountingHeightM);
                string srcHandle = p[6];
                string refVal = CadBlocks.GetBlockAttribute(oldBr, tr, "REF");
                var pos = oldBr.Position;
                var rot = oldBr.Rotation;

                var profile = Catalog.GetProfile(sProf, sType);
                var btrId = CadBlocks.EnsureSensorCoverageBlock(doc.Database, tr, profile, sMh);
                oldBr.Erase(true);

                var newBr = CadBlocks.InsertBlockWithAttributes(doc.Database, tr, ms, btrId, pos, rot, Constants.DefaultLayer,
                    new Dictionary<string, string> { ["REF"] = refVal });
                CadStorage.SetTag(newBr, tr, doc.Database,
                    StorageCodec.MakeSensorTag(sId, sType, profile.Id, sMh, srcHandle));
            }
        }, regenerateLabels: true);
    }

    public void RunLabelRegeneration(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);

        ProjectState state;
        int devLabels;
        PlanResult plan;
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                CadHelpers.EnsureAllManagedLayers(doc.Database, tr);
                state = CadStorage.LoadProject(doc.Database, tr);
                RecalculateAllZones(doc.Database, tr, state);
                SyncZonePolylineColors(doc.Database, tr, state);
                (devLabels, plan) = RegenerateLabelsInTransaction(doc.Database, tr, state);
                CadStorage.SaveProject(doc.Database, tr, state);
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }
        RefreshOpenWindows(doc, state);
        UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
        doc.Editor.WriteMessage($"\nUpdated labels for {state.Zones.Count} zone(s) and {devLabels} device label(s). Total addresses: {plan.TotalAddresses}.");
    }

    private static (int DevLabels, PlanResult Plan) RegenerateLabelsInTransaction(Database db, Transaction tr, ProjectState state)
    {
        CadHelpers.EnsureAllManagedLayers(db, tr);
        var allDevices = CadScanner.ScanAllDevices(db, tr, state, out _);
        if (allDevices.Any(d => d.Kind == ReferenceKind.Pb4))
            CadBlocks.EnsurePb4Block(db, tr);

        var zPolys = CadScanner.LoadZonePolygons(db, tr, state);
        var byZone = CadScanner.AssignDevicesToZones(allDevices, zPolys);

        // Remove old generated labels only (keep TXTK|MANADDR|...)
        CadHelpers.EraseByTagPrefix(db, tr, "TXTK|LBL|");

        foreach (var z in state.Zones)
        {
            var zDevs = byZone.GetValueOrDefault(z.Id) ?? new();
            z.Counts = LiveLinkCalculator.ComputeCounts(zDevs, state.Settings.EmergencyMode);
        }
        var plan = LiveLinkCalculator.Calculate(state);
        var circuitByArea = plan.Circuits.GroupBy(c => c.AreaId).ToDictionary(g => g.Key, g => g.First());
        var unitById = plan.Units.ToDictionary(u => u.Id);

        var gearBlk = CadBlocks.EnsureCircleLabelBlock(db, tr, Constants.BlockLblGear, CadHelpers.Aci(Constants.AciGear));
        var emBlk = CadBlocks.EnsureCircleLabelBlock(db, tr, Constants.BlockLblEm, CadHelpers.Rgb(Constants.RgbEmergency));
        var pb4Blk = CadBlocks.EnsureCircleLabelBlock(db, tr, Constants.BlockLblPb4, CadHelpers.Aci(Constants.AciPb4));
        var senBlk = CadBlocks.EnsureSensorLabelBlock(db, tr);

        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        // AI:upgrade any legacy v1/v2 PIR REF attribute height (40 -> 100 mm)
        foreach (ObjectId oid in ms)
        {
            if (oid.IsErased) continue;
            if (tr.GetObject(oid, OpenMode.ForRead) is BlockReference sbr &&
                CadStorage.TryGetTagParts(sbr, out var sp) && sp.Length >= 2 && sp[1] == "SENSOR")
                CadBlocks.UpgradeSensorInstanceRefHeight(db, tr, sbr);
        }
        var (designAddr, designMa, maxMa) = LiveLinkCalculator.GetDesignLimits(state.Settings);

        int devLabels = 0;
        foreach (var z in state.Zones)
        {
            var zDevs = byZone.GetValueOrDefault(z.Id) ?? new();
            var planned = ZoneLabelPlanner.PlanZone(z.Id, zDevs, state.Settings.EmergencyMode);
            foreach (var pl in planned)
            {
                if (pl.IsManualUpdate)
                {
                    if (CadStorage.TryGetObjectId(db, pl.SourceHandle, out var mid) &&
                        tr.GetObject(mid, OpenMode.ForRead, false, true) is BlockReference mbr)
                        CadBlocks.SetBlockAttribute(mbr, tr, db, "ADDR", pl.Address.ToString());
                    continue;
                }

                var pos = new Point3d(pl.Position.X, pl.Position.Y, 0);
                BlockReference br;
                string tagKind;
                switch (pl.Kind)
                {
                    case DeviceLabelKind.Gear:
                        br = CadBlocks.InsertBlockWithAttributes(db, tr, ms, gearBlk, pos, 0, Constants.DefaultLayer,
                            new() { ["ADDR"] = pl.Address.ToString() });
                        tagKind = "GEAR";
                        break;
                    case DeviceLabelKind.Emergency:
                        br = CadBlocks.InsertBlockWithAttributes(db, tr, ms, emBlk, pos, 0, Constants.DefaultLayer,
                            new() { ["ADDR"] = pl.Address.ToString() });
                        tagKind = "EM";
                        break;
                    case DeviceLabelKind.Pb4:
                        br = CadBlocks.InsertBlockWithAttributes(db, tr, ms, pb4Blk, pos, 0, Constants.DefaultLayer,
                            new() { ["ADDR"] = pl.Address.ToString() });
                        tagKind = "PB4";
                        break;
                    default:
                        br = CadBlocks.InsertBlockWithAttributes(db, tr, ms, senBlk, pos, 0, Constants.DefaultLayer,
                            new()
                            {
                                ["LINE1"] = $"#{pl.Address}, {pl.CurrentMa}mA",
                                ["LINE2"] = $"MH: {SensorCoverage.FormatHeightLabel(pl.MountingHeightM)}"
                            });
                        tagKind = "SEN";
                        break;
                }
                CadStorage.SetTag(br, tr, db, StorageCodec.MakeLabelTag(tagKind, z.Id, pl.SourceHandle));
                devLabels++;
            }

            circuitByArea.TryGetValue(z.Id, out var circ);
            HardwareUnit? unit = circ != null && !string.IsNullOrEmpty(circ.HardwareId) ? unitById.GetValueOrDefault(circ.HardwareId) : null;
            string routing = LiveLinkCalculator.FormatHardwareRouting(circ, unit);
            string ctrlFloorName = FindFloorName(state, z.ControlFloorId);

            foreach (var zp in zPolys.Where(x => x.ZoneId == z.Id))
            {
                string? note = !string.IsNullOrEmpty(zp.FloorId) && zp.FloorId != z.ControlFloorId ? $"from {ctrlFloorName}" : null;
                CadBlocks.CreateZoneLabel(db, tr, ms, z, zp.Polygon, note, maxMa, designAddr, designMa, routing);
            }
        }
        return (devLabels, plan);
    }

    public void OpenConfigurator(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        AssemblyResolver.EnsureInitialized();
        AssemblyResolver.HookCoreAssembly();
        var state = RecountAndLoad(doc);
        _configWin.Show(state,
            onStateChanged: dto => MutateAndSave(doc, (s, _) =>
            {
                LiveLinkCalculator.ApplyHtmlEdits(s, dto);
                LiveLinkCalculator.ReassignZoneNamesAndColors(s);
            }, refreshFloorLabels: true, syncZoneColors: true, regenerateLabels: true, skipConfigPush: true),
            onCircuitClicked: areaId => SelectAndZoomZone(doc, areaId),
            onExportExcel: () => CadHelpers.SendCommand(doc, "_.TXLL_EXCEL"),
            onExportLlp: () => CadHelpers.SendCommand(doc, "_.TXLL_LLP"));
    }

    public void RunExcelExport(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);
        AssemblyResolver.EnsureInitialized();
        AssemblyResolver.HookCoreAssembly();

        var state = RecountAndLoad(doc);
        var plan = LiveLinkCalculator.Calculate(state);
        if (!plan.Valid && !PromptDialog.Confirm("Export a draft?",
                "One or more zones exceed the selected system or design capacity. Export anyway as a draft?", "Export draft"))
            return;

        var sfd = new SaveFileDialog
        {
            Title = "Export LiveLink Planner to Excel",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = ExcelExporter.SuggestedFileName(state, "LiveLink Planner", "xlsx")
        };
        if (sfd.ShowDialog() != true) return;
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(state);
            AssemblyResolver.ExportExcelIsolated(json, sfd.FileName);
            doc.Editor.WriteMessage($"\nExported Excel schedule: {sfd.FileName}");
            PromptDialog.Info("Excel exported", $"Saved LiveLink schedule to:\n{sfd.FileName}");
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException != null ? $"\nInner: {ex.InnerException.Message}" : "";
            PromptDialog.Info("Export failed", $"Could not write Excel file:\n{ex.Message}{inner}\n\nPlugin folder: {AssemblyResolver.PluginDir}");
        }
    }

    public void RunLlpExport(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);
        var state = RecountAndLoad(doc);

        var sfd = new SaveFileDialog
        {
            Title = "Export LiveLink Planner Project (.llp)",
            Filter = "LiveLink Planner Project (*.llp)|*.llp|All files (*.*)|*.*",
            FileName = ExcelExporter.SuggestedFileName(state, "LiveLink Planner", "llp")
        };
        if (sfd.ShowDialog() != true) return;
        try
        {
            var json = LiveLinkCalculator.ExportLlpJson(state);
            File.WriteAllText(sfd.FileName, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            doc.Editor.WriteMessage($"\nExported LiveLink Planner project: {sfd.FileName}");
            PromptDialog.Info("Project exported", $"Saved .llp project for browser LiveLink Planner:\n{sfd.FileName}");
        }
        catch (Exception ex)
        {
            PromptDialog.Info("Export failed", $"Could not write .llp file:\n{ex.Message}");
        }
    }

    public void RunWiringExport(Document doc)
    {
        if (!EnsureReadyForTool(doc)) return;
        using var cmdScope = EnterCommand(doc);
        var state = RecountAndLoad(doc);
        if (state.Settings.System != ControlSystem.Premium)
        {
            PromptDialog.Info("LiveLink Premium only",
                "Wiring diagram export is available for LiveLink Premium systems only (matching the LiveLink Planner).");
            return;
        }
        var plan = LiveLinkCalculator.Calculate(state);
        if (plan.Circuits.Count == 0)
        {
            PromptDialog.Info("No circuits", "Draw at least one zone before exporting a wiring schematic.");
            return;
        }
        if (!plan.Valid && !PromptDialog.Confirm("Export a draft?",
                "One or more zones exceed the selected system capacity. The schematic will include a draft warning. Continue?", "Export draft"))
            return;

        var target = WiringExportWindow.Prompt();
        if (target == WiringExportTarget.None) return;

        var model = WiringSchematicBuilder.Build(state, plan);
        if (target == WiringExportTarget.SaveDxf)
        {
            var sfd = new SaveFileDialog
            {
                Title = "Save LiveLink Premium Wiring Schematic",
                Filter = "AutoCAD DXF (*.dxf)|*.dxf",
                FileName = ExcelExporter.SuggestedFileName(state, "LiveLink Wiring schematics", "dxf")
            };
            if (sfd.ShowDialog() != true) return;
            try
            {
                File.WriteAllText(sfd.FileName, WiringSchematicBuilder.ToDxf(model), Encoding.ASCII);
                doc.Editor.WriteMessage($"\nExported wiring schematic DXF: {sfd.FileName}");
                PromptDialog.Info("DXF exported", $"Saved wiring schematic to:\n{sfd.FileName}");
            }
            catch (Exception ex)
            {
                PromptDialog.Info("Export failed", $"Could not write DXF file:\n{ex.Message}");
            }
            return;
        }

        ObjectId btrId;
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            btrId = CadBlocks.CreateOrUpdateWiringBlock(doc.Database, tr, model);
            tr.Commit();
        }
        using var preview = new BlockReference(Point3d.Origin, btrId);
        var jig = new BlockPlaceJig(preview, "Specify insertion point for wiring schematic:");
        if (doc.Editor.Drag(jig).Status != PromptStatus.OK) return;

        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var prevLocks = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var br = new BlockReference(jig.Position, btrId) { Layer = Constants.DefaultLayer };
                ms.AppendEntity(br); tr.AddNewlyCreatedDBObject(br, true);
                CadStorage.SetTag(br, tr, doc.Database, StorageCodec.MakeWiringTag(ProjectState.NewId("wir")));
                CadHelpers.RestoreLayerLocks(doc.Database, tr, prevLocks);
                tr.Commit();
            }
            finally { _suppressDbEvents = false; }
        }
        doc.Editor.WriteMessage("\nPlaced LiveLink Premium wiring schematic on layer 'Lighting controls - TRILUX'.");
    }

    public void SetCoverageVisible(Document doc, bool visible)
    {
        if (!IsDocAlive(doc)) return;
        try
        {
            bool changed = false;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                _suppressDbEvents = true;
                try
                {
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    if (lt.Has(Constants.PirCoverageLayer))
                    {
                        var rec = (LayerTableRecord)tr.GetObject(lt[Constants.PirCoverageLayer], OpenMode.ForRead);
                        if (rec.IsOff != !visible)
                        {
                            rec.UpgradeOpen();
                            rec.IsOff = !visible;
                            changed = true;
                        }
                    }
                    tr.Commit();
                }
                finally { _suppressDbEvents = false; }
            }
            RibbonBuilder.SetCoverageVisibleChecked(visible);
            if (changed) doc.Editor.Regen();
        }
        catch { }
    }

    public void ToggleCoverageVisible(Document doc)
    {
        if (!IsDocAlive(doc)) return;
        bool currentlyOff = false;
        try
        {
            using var tr = doc.Database.TransactionManager.StartOpenCloseTransaction();
            currentlyOff = CadHelpers.IsLayerOff(doc.Database, tr, Constants.PirCoverageLayer);
            tr.Commit();
        }
        catch { }
        SetCoverageVisible(doc, currentlyOff);
    }

    public void SetAutoLock(Document doc, bool enabled)
    {
        if (!IsDocAlive(doc)) return;
        MutateAndSave(doc, (s, _) => s.AutoLock = enabled, skipConfigPush: true);
        RibbonBuilder.SetAutoLockChecked(enabled);
        ApplyLayerStates(doc, CadStorage.LoadProject(doc.Database, reconcile: false));
    }

    private ProjectState RecountAndLoad(Document doc)
    {
        using (doc.LockDocument())
        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            _suppressDbEvents = true;
            try
            {
                var state = CadStorage.LoadProject(doc.Database, tr);
                RecalculateAllZones(doc.Database, tr, state);
                CadStorage.SaveProject(doc.Database, tr, state);
                tr.Commit();
                return state;
            }
            finally { _suppressDbEvents = false; }
        }
    }

    private static void RecalculateAllZones(Database db, Transaction tr, ProjectState state)
    {
        var floorBounds = CadScanner.LoadFloorBounds(db, tr, state);
        var zPolys = CadScanner.LoadZonePolygons(db, tr, state);
        foreach (var zp in zPolys)
        {
            var z = state.Zones.FirstOrDefault(x => x.Id == zp.ZoneId);
            var bd = z?.Boundaries.FirstOrDefault(x => x.Id == zp.BoundaryId);
            if (bd != null && floorBounds.Count > 0)
                bd.FloorId = Geometry2D.FindBestContainingFloor(zp.Polygon, floorBounds) ?? bd.FloorId;
        }
        var allDevices = CadScanner.ScanAllDevices(db, tr, state, out var refCounts);
        foreach (var r in state.References) r.LastSeenCount = refCounts.GetValueOrDefault(r.Id);
        var byZone = CadScanner.AssignDevicesToZones(allDevices, zPolys);
        foreach (var z in state.Zones)
            z.Counts = LiveLinkCalculator.ComputeCounts(byZone.GetValueOrDefault(z.Id) ?? new(), state.Settings.EmergencyMode);
        LiveLinkCalculator.ReassignZoneNamesAndColors(state);
    }

    private static void SyncZonePolylineColors(Database db, Transaction tr, ProjectState state)
    {
        foreach (var z in state.Zones)
        {
            var clr = CadHelpers.ZoneColor(z.ColorIndex);
            foreach (var bd in z.Boundaries)
            {
                if (!CadStorage.TryGetObjectId(db, bd.PolylineHandle, out var oid)) continue;
                if (tr.GetObject(oid, OpenMode.ForWrite, false, true) is AcadPolyline pl)
                {
                    pl.Color = clr;
                    pl.Layer = Constants.DefaultLayer;
                }
            }
        }
    }

    private void MutateAndSave(Document doc, Action<ProjectState, Transaction> mutate,
        bool refreshFloorLabels = false, bool syncZoneColors = false, bool regenerateLabels = false, bool skipConfigPush = false)
    {
        if (!IsDocAlive(doc)) return;
        try
        {
            ProjectState state;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                _suppressDbEvents = true;
                try
                {
                    var prev = CadHelpers.TemporarilyUnlockManagedLayers(doc.Database, tr);
                    state = CadStorage.LoadProject(doc.Database, tr);
                    mutate(state, tr);
                    LiveLinkCalculator.EnsureStructure(state);
                    RecalculateAllZones(doc.Database, tr, state);
                    if (refreshFloorLabels) RefreshFloorLabels(doc.Database, tr, state);
                    if (syncZoneColors) SyncZonePolylineColors(doc.Database, tr, state);
                    if (regenerateLabels)
                    {
                        if (state.Zones.Count > 0) RegenerateLabelsInTransaction(doc.Database, tr, state);
                        else CadHelpers.EraseByTagPrefix(doc.Database, tr, "TXTK|LBL|");
                    }
                    CadStorage.SaveProject(doc.Database, tr, state);
                    CadHelpers.RestoreLayerLocks(doc.Database, tr, prev);
                    tr.Commit();
                }
                finally { _suppressDbEvents = false; }
            }
            RefreshOpenWindows(doc, state, skipConfigPush);
            UpdateLoadScopeFromSelection(doc, state, allowAutoOpenZones: false);
        }
        catch { }
    }

    private void RefreshOpenWindows(Document doc, ProjectState state, bool skipConfigPush = false, string? focusZoneId = null, bool collapseNewZone = false)
    {
        if (_floorsHost.IsOpen) _floorsHost.Refresh(state, BuildFloorsCallbacks(doc));
        if (_zonesHost.IsOpen)
        {
            var plan = LiveLinkCalculator.Calculate(state);
            _zonesHost.Refresh(state, plan, BuildZonesCallbacks(doc), focusZoneId: focusZoneId, collapseNew: collapseNewZone);
        }
        if (!skipConfigPush && _configWin.IsOpen) _configWin.PushState(state);
    }

    private static string FindFloorName(ProjectState state, string floorId)
    {
        foreach (var b in state.Buildings)
        {
            for (int i = 0; i < b.Floors.Count; i++)
                if (b.Floors[i].Id == floorId)
                    return string.IsNullOrWhiteSpace(b.Floors[i].Name) ? $"Floor {i + 1}" : b.Floors[i].Name;
        }
        return "Floor";
    }

    private static bool TryPickRectangle(Editor ed, string p1Msg, string p2Msg, short aci, out Pt2 a, out Pt2 b)
    {
        a = b = default;
        var r1 = ed.GetPoint("\n" + p1Msg);
        if (r1.Status != PromptStatus.OK) return false;
        var jig = new RectJig(r1.Value, p2Msg, aci);
        var r2 = ed.Drag(jig);
        if (r2.Status != PromptStatus.OK) return false;
        a = new Pt2(r1.Value.X, r1.Value.Y);
        b = new Pt2(jig.Corner.X, jig.Corner.Y);
        return Math.Abs(a.X - b.X) > 10 && Math.Abs(a.Y - b.Y) > 10;
    }

    private static List<Pt2>? PickRectOrSwitchToPoly(Editor ed, Func<List<Pt2>, short> liveUpdate)
    {
        var opts = new PromptPointOptions("\nSpecify first corner of zone [Polyline]: ");
        opts.Keywords.Add("Polyline");
        var r1 = ed.GetPoint(opts);
        if (r1.Status == PromptStatus.Keyword) return PickPolygonWithLiveScope(ed, liveUpdate);
        if (r1.Status != PromptStatus.OK) return null;

        RectJig? jig = null;
        jig = new RectJig(r1.Value, "Specify opposite corner [Polyline]:", 3, (p0, p1) =>
        {
            var poly = new List<Pt2> { new(p0.X, p0.Y), new(p1.X, p0.Y), new(p1.X, p1.Y), new(p0.X, p1.Y) };
            jig!.LiveAciColor = liveUpdate(poly);
        }, "Polyline");
        var r2 = ed.Drag(jig);
        if (r2.Status == PromptStatus.Keyword || jig.ChosenKeyword == "Polyline")
            return PickPolygonWithLiveScope(ed, liveUpdate, r1.Value);
        if (r2.Status != PromptStatus.OK) return null;
        var a = r1.Value; var b = jig.Corner;
        var finalPoly = new List<Pt2> { new(a.X, a.Y), new(b.X, a.Y), new(b.X, b.Y), new(a.X, b.Y) };
        liveUpdate(finalPoly);
        return finalPoly;
    }

    private static List<Pt2>? PickPolygonWithLiveScope(Editor ed, Func<List<Pt2>, short> liveUpdate, Point3d? firstPt = null)
    {
        var pts = new List<Point3d>();
        if (firstPt.HasValue) pts.Add(firstPt.Value);
        else
        {
            var r0 = ed.GetPoint("\nSpecify first vertex of zone boundary: ");
            if (r0.Status != PromptStatus.OK) return null;
            pts.Add(r0.Value);
        }

        while (true)
        {
            string prompt = pts.Count >= 3 ? "Specify next vertex [Close/Undo] (Enter to close):"
                          : pts.Count >= 2 ? "Specify next vertex [Undo]:"
                          : "Specify next vertex:";
            var jig = new PolyVertexJig(pts, prompt, 3, poly => liveUpdate(poly));
            var res = ed.Drag(jig);
            if (res.Status == PromptStatus.Cancel) return null;
            if (res.Status == PromptStatus.None && pts.Count >= 3) break;
            if (res.Status == PromptStatus.Keyword)
            {
                if (jig.Keyword == "Close" && pts.Count >= 3) break;
                if (jig.Keyword == "Undo" && pts.Count > 1) pts.RemoveAt(pts.Count - 1);
                continue;
            }
            if (res.Status == PromptStatus.OK)
                pts.Add(jig.Current);
        }
        var outPoly = pts.Select(p => new Pt2(p.X, p.Y)).ToList();
        liveUpdate(outPoly);
        return outPoly;
    }

    public void Shutdown()
    {
        foreach (var d in _hooks.Keys.ToList()) DetachDocument(d);
        _refsHost.ForceClose(false);
        _floorsHost.ForceClose(false);
        _zonesHost.ForceClose(false);
        _manualHost.ForceClose(false);
        _configWin.Close();
    }
}
