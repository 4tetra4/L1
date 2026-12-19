using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Autodesk.AutoCAD.ApplicationServices;
using TXToolkit.Core;

namespace TXToolkit.UI;

public sealed class ZonesCallbacks
{
    public required Action<bool, string> OnStartNewZone { get; init; }
    public required Action<string> OnDraftDescriptionChanged { get; init; }
    public required Action OnCancelNewZone { get; init; }
    public required Action OnFocusDrawing { get; init; }
    public required Action<ZoneModel, bool> OnAddBoundary { get; init; }
    public required Action<ZoneModel> OnSelectZone { get; init; }
    public required Action<ZoneModel, string> OnSaveZoneDesc { get; init; }
    public required Action<ZoneModel, string> OnSetControlFloor { get; init; }
    public required Action<ZoneModel> OnDeleteZone { get; init; }
}

// AI:right-dockable Zones palette; "+ New Zone" both below last zone and at bottom; creation card has Name on top + Draw Rectangle/Polyline at bottom (no Cancel/Draw Zone; rect draw is immediately active; ESC cancels); clicking a zone zooms to it; bin icon deletes
public sealed class ZonesPaletteHost
{
    private readonly DockablePaletteHost<ZonesControl> _host = new(
        () => new ZonesControl(),
        "LiveLink Zones",
        "Zones",
        new Guid("8F2C10B4-7E3A-4D22-B19F-6A0000000003"),
        minWidth: 360,
        defaultWidth: 410,
        extraAllowedCommands: new[]
        {
            "TXLL_ZONES", "TXLL_DRAWZONE",
            "GRIP_STRETCH", "GRIP_MOVE", "GRIP_ROTATE", "GRIP_SCALE", "GRIP_MIRROR",
            "STRETCH", "MOVE", "PEDIT", "SCALE", "ROTATE", "ERASE", "COPY", "SELECT", "DESELECT", "PROPERTIES", "CHPROP"
        });

    public bool IsOpen => _host.IsOpen;
    public bool SuspendAutoClose { get => _host.SuspendAutoClose; set => _host.SuspendAutoClose = value; }

    public void Open(Document doc, ProjectState state, PlanResult plan, ZonesCallbacks cb, Action onClosed, string? focusZoneId = null, bool preserveDwgFocus = false, bool expandNew = false)
    {
        _host.Control.Bind(state, plan, cb, onDone: () => _host.Close(true), focusZoneId: focusZoneId, expandNew: expandNew);
        _host.Show(doc, onClosed, preserveDwgFocus: preserveDwgFocus || expandNew);
    }

    public void Refresh(ProjectState state, PlanResult plan, ZonesCallbacks cb, string? focusZoneId = null, bool collapseNew = false)
    {
        if (!_host.IsOpen) return;
        _host.Control.Bind(state, plan, cb, onDone: () => _host.Close(true), focusZoneId: focusZoneId, expandNew: collapseNew ? false : null);
    }

    public void CloseNewZoneCard()
    {
        if (!_host.IsOpen) return;
        _host.Control.Dispatcher.BeginInvoke(() => _host.Control.CloseNewZoneCard());
    }

    public void ForceClose(bool invokeCallback = false) => _host.Close(invokeCallback);
}

public sealed class ZonesControl : UserControl
{
    private readonly Border _addPanelHost = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _list = new();
    private readonly Dictionary<string, Border> _cardsByZoneId = new();

    private ProjectState? _state;
    private PlanResult? _plan;
    private ZonesCallbacks? _cb;
    private Action? _onDone;

    private bool _showNewCard;
    private bool _newAsPoly;
    private string _draftDesc = "";
    private string? _focusedZoneId;
    private string? _renamingZoneId;
    private string? _floorZoneId;
    private string? _confirmDeleteZoneId;

    public ZonesControl()
    {
        var t = AcadTheme.Current;
        Background = t.Bg;
        Foreground = t.Text;
        FontFamily = AcadTheme.UiFont;

        var root = new DockPanel { Margin = new Thickness(12) };

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(AcadTheme.SectionHeader("04", "DALI Circuit Zones"));
        var hint = AcadTheme.Label("One zone = one DALI circuit. Click any zone below to zoom to it, or click a zone boundary/tag on the drawing.", muted: true, size: 10.5);
        hint.Margin = new Thickness(0, 0, 0, 6);
        top.Children.Add(hint);
        top.Children.Add(_addPanelHost);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var bot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var newBtn = AcadTheme.MakeButton("+ New Zone", primary: true);
        newBtn.Click += (_, _) => BeginNewZone();
        DockPanel.SetDock(newBtn, Dock.Left);

        var doneBtn = AcadTheme.MakeButton("Done");
        doneBtn.HorizontalAlignment = HorizontalAlignment.Right;
        doneBtn.Click += (_, _) => _onDone?.Invoke();
        DockPanel.SetDock(doneBtn, Dock.Right);

        bot.Children.Add(newBtn);
        bot.Children.Add(doneBtn);
        DockPanel.SetDock(bot, Dock.Bottom);
        root.Children.Add(bot);

        root.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _list
        });
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_renamingZoneId != null || _floorZoneId != null || _confirmDeleteZoneId != null)
            {
                e.Handled = true;
                _renamingZoneId = _floorZoneId = _confirmDeleteZoneId = null;
                Rebuild(scrollToFocus: false);
            }
            else if (_showNewCard)
            {
                e.Handled = true;
                _showNewCard = false;
                _draftDesc = "";
                Rebuild(scrollToFocus: false);
                _cb?.OnCancelNewZone();
            }
            else if (Keyboard.FocusedElement is not TextBox)
            {
                e.Handled = true;
                _onDone?.Invoke();
            }
        };
    }

    private void BeginNewZone()
    {
        if (_cb == null) return;
        _showNewCard = true;
        _newAsPoly = false;
        _draftDesc = "";
        _renamingZoneId = _floorZoneId = _confirmDeleteZoneId = null;
        Rebuild(scrollToFocus: false);
        _cb.OnStartNewZone(false, "");
    }

    public void CloseNewZoneCard()
    {
        if (!_showNewCard) return;
        _showNewCard = false;
        _draftDesc = "";
        Rebuild(scrollToFocus: false);
    }

    public void Bind(ProjectState state, PlanResult plan, ZonesCallbacks cb, Action onDone, string? focusZoneId = null, bool? expandNew = null)
    {
        _state = state;
        _plan = plan;
        _cb = cb;
        _onDone = onDone;
        bool shouldScroll = focusZoneId != null && focusZoneId != _focusedZoneId;
        if (focusZoneId != null) _focusedZoneId = focusZoneId;
        if (expandNew.HasValue)
        {
            _showNewCard = expandNew.Value;
            if (expandNew.Value) { _newAsPoly = false; _draftDesc = ""; }
            else _draftDesc = "";
        }
        Rebuild(scrollToFocus: shouldScroll || focusZoneId != null);
    }

    private void Rebuild(bool scrollToFocus)
    {
        if (_state == null || _plan == null || _cb == null) return;
        var state = _state;
        var plan = _plan;
        var cb = _cb;
        var t = AcadTheme.Current;

        BuildNewZoneCard(cb, t);
        _list.Children.Clear();
        _cardsByZoneId.Clear();

        int maxMa = LiveLinkCalculator.GetMaxCurrentMa(state.Settings);
        var allFloors = state.Buildings.SelectMany(b => b.Floors).ToList();
        var floorNames = allFloors.ToDictionary(f => f.Id, f => string.IsNullOrWhiteSpace(f.Name) ? "Floor" : f.Name);
        var circuitByArea = plan.Circuits.GroupBy(c => c.AreaId).ToDictionary(g => g.Key, g => g.First());
        var unitById = plan.Units.ToDictionary(u => u.Id);

        if (state.Zones.Count == 0 && !_showNewCard)
        {
            var emp = AcadTheme.Label("No zones drawn yet. Click '+ New Zone' to start drawing.", muted: true, size: 11.5);
            emp.Margin = new Thickness(4, 12, 4, 8);
            _list.Children.Add(emp);
        }

        foreach (var b in state.Buildings)
        {
            foreach (var f in b.Floors)
            {
                var fZones = state.Zones.Where(z => z.ControlFloorId == f.Id).ToList();
                if (fZones.Count == 0) continue;
                var fh = AcadTheme.Label(floorNames.GetValueOrDefault(f.Id, "Floor"), bold: true, muted: true, size: 10.5, uppercase: true);
                fh.Margin = new Thickness(2, 6, 0, 4);
                _list.Children.Add(fh);

                foreach (var zone in fZones)
                {
                    var z = zone;
                    bool isFocused = z.Id == _focusedZoneId;
                    var (pr, pg, pb) = LiveLinkCalculator.HslToRgb(LiveLinkCalculator.GetPillColor(z.ColorIndex).Hue, 0.72, 0.44);
                    var pillBrush = new SolidColorBrush(Color.FromRgb(pr, pg, pb));
                    pillBrush.Freeze();

                    bool over = z.Counts.Gear > Catalog.MaxAddressesPerLine || z.Counts.Controls > Catalog.MaxAddressesPerLine || z.Counts.CurrentMa > maxMa;
                    bool near = !over && (z.Counts.Gear > Catalog.MaxAddressesPerLine * 0.9 || z.Counts.Controls > Catalog.MaxAddressesPerLine * 0.9 || z.Counts.CurrentMa > maxMa * 0.9);
                    int bCount = z.Boundaries.Count;
                    var spannedFloors = z.Boundaries.Select(bd => bd.FloorId).Where(floorNames.ContainsKey).Distinct().ToList();

                    circuitByArea.TryGetValue(z.Id, out var circ);
                    HardwareUnit? unit = circ != null && !string.IsNullOrEmpty(circ.HardwareId) ? unitById.GetValueOrDefault(circ.HardwareId) : null;
                    string routing = LiveLinkCalculator.FormatHardwareRouting(circ, unit);

                    var stack = new StackPanel();
                    var topRow = new DockPanel();

                    var delBtn = AcadTheme.MakeIconButton(AcadTheme.TrashIconData, "Delete zone", danger: true);
                    delBtn.Click += (_, e) =>
                    {
                        e.Handled = true;
                        _confirmDeleteZoneId = _confirmDeleteZoneId == z.Id ? null : z.Id;
                        _renamingZoneId = null;
                        _floorZoneId = null;
                        Rebuild(false);
                    };
                    DockPanel.SetDock(delBtn, Dock.Right);

                    var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    titleRow.Children.Add(new Border
                    {
                        Background = pillBrush,
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(0, 0, 6, 0),
                        Child = new TextBlock { Text = z.Name, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 11 }
                    });
                    if (!string.IsNullOrWhiteSpace(z.Description))
                        titleRow.Children.Add(AcadTheme.Label(z.Description, bold: true, size: 11.5));
                    if (bCount > 1)
                        titleRow.Children.Add(AcadTheme.Label($" ({bCount} areas{(spannedFloors.Count > 1 ? ", multi-floor" : "")})", muted: true, size: 10));

                    topRow.Children.Add(delBtn);
                    topRow.Children.Add(titleRow);
                    stack.Children.Add(topRow);

                    var stats = AcadTheme.Label(
                        $"Gears {z.Counts.Gear}/64  ·  Input {z.Counts.Controls}/64  ·  {z.Counts.CurrentMa}/{maxMa} mA",
                        muted: !over && !near, size: 10.5);
                    if (over) stats.Foreground = t.Full;
                    else if (near) stats.Foreground = t.Near;
                    stats.Margin = new Thickness(0, 3, 0, 0);
                    stack.Children.Add(stats);

                    var hwLbl = AcadTheme.Label(routing, muted: true, size: 10);
                    hwLbl.Margin = new Thickness(0, 1, 0, 4);
                    stack.Children.Add(hwLbl);

                    var acts = new WrapPanel { Orientation = Orientation.Horizontal };
                    void AddAct(string lbl, string tip, Action act)
                    {
                        var bt = AcadTheme.MakeButton(lbl, compact: true);
                        bt.ToolTip = tip;
                        bt.Padding = new Thickness(6, 2, 6, 2);
                        bt.Margin = new Thickness(0, 2, 4, 0);
                        bt.Click += (_, e) => { e.Handled = true; act(); };
                        acts.Children.Add(bt);
                    }
                    AddAct("+Rect", "Add another rectangular area to this zone (e.g. staircase)", () => cb.OnAddBoundary(z, false));
                    AddAct("+Poly", "Add another polygon area to this zone", () => cb.OnAddBoundary(z, true));
                    AddAct("Name", "Edit optional zone description", () => { _renamingZoneId = z.Id; _floorZoneId = null; _confirmDeleteZoneId = null; Rebuild(false); });
                    if (allFloors.Count > 1)
                        AddAct("Floor", "Choose controlling floor", () => { _floorZoneId = _floorZoneId == z.Id ? null : z.Id; _renamingZoneId = null; _confirmDeleteZoneId = null; Rebuild(false); });
                    stack.Children.Add(acts);

                    if (_renamingZoneId == z.Id)
                    {
                        stack.Children.Add(FloorsControl.BuildInlineRenameRow("Optional zone description", z.Description,
                            nn => { _renamingZoneId = null; cb.OnSaveZoneDesc(z, nn); },
                            () => { _renamingZoneId = null; Rebuild(false); }));
                    }
                    else if (_floorZoneId == z.Id)
                    {
                        stack.Children.Add(BuildInlineFloorPicker(allFloors, z, cb));
                    }
                    else if (_confirmDeleteZoneId == z.Id)
                    {
                        stack.Children.Add(FloorsControl.BuildInlineDeleteConfirm($"Delete zone {z.Name}?",
                            () => { _confirmDeleteZoneId = null; cb.OnDeleteZone(z); },
                            () => { _confirmDeleteZoneId = null; Rebuild(false); }, t));
                    }

                    var card = new Border
                    {
                        Background = isFocused ? t.Hover : t.Surface,
                        BorderBrush = isFocused ? t.Accent : (over ? t.Full : t.Border),
                        BorderThickness = new Thickness(isFocused ? 3.5 : 1, isFocused ? 1.5 : 1, isFocused ? 1.5 : 1, isFocused ? 1.5 : 1),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(9, 7, 9, 7),
                        Margin = new Thickness(0, 0, 0, 5),
                        Cursor = Cursors.Hand,
                        ToolTip = "Click to select and zoom to zone",
                        Child = stack
                    };
                    card.MouseLeftButtonUp += (_, e) =>
                    {
                        if (IsInteractiveChild(e.OriginalSource as DependencyObject, card)) return;
                        _focusedZoneId = z.Id;
                        cb.OnSelectZone(z);
                        Rebuild(scrollToFocus: false);
                    };
                    card.MouseEnter += (_, _) => { if (_focusedZoneId != z.Id) card.Background = t.SurfaceAlt; };
                    card.MouseLeave += (_, _) => { if (_focusedZoneId != z.Id) card.Background = t.Surface; };
                    _cardsByZoneId[z.Id] = card;
                    _list.Children.Add(card);
                }
            }
        }

        // Also show "+ New Zone" directly below the last zone (when creation card isn't already open)
        if (!_showNewCard)
        {
            var inlineAdd = AcadTheme.MakeButton("+ New Zone", compact: true);
            inlineAdd.HorizontalAlignment = HorizontalAlignment.Stretch;
            inlineAdd.Margin = new Thickness(2, 6, 2, 4);
            inlineAdd.Padding = new Thickness(10, 6, 10, 6);
            inlineAdd.Click += (_, _) => BeginNewZone();
            _list.Children.Add(inlineAdd);
        }

        if (scrollToFocus && _focusedZoneId != null && _cardsByZoneId.TryGetValue(_focusedZoneId, out var target))
            Dispatcher.BeginInvoke(() => target.BringIntoView());
    }

    private void BuildNewZoneCard(ZonesCallbacks cb, ThemePalette t)
    {
        if (!_showNewCard)
        {
            _addPanelHost.Child = null;
            _addPanelHost.Visibility = Visibility.Collapsed;
            return;
        }
        _addPanelHost.Visibility = Visibility.Visible;

        var sp = new StackPanel();
        sp.Children.Add(AcadTheme.Label("NEW ZONE (AUTO-NAMED BY FLOOR)", bold: true, size: 10, muted: true));

        // Top: optional zone name (synced live while drawing command is active)
        var nameLbl = AcadTheme.Label("Zone name (optional):", muted: true, size: 10);
        nameLbl.Margin = new Thickness(0, 5, 0, 2);
        sp.Children.Add(nameLbl);
        var descTb = AcadTheme.Input(_draftDesc, tooltip: "Optional room/area name (leave blank for circuit ID only)");
        descTb.Margin = new Thickness(0, 0, 0, 8);
        descTb.TextChanged += (_, _) =>
        {
            _draftDesc = descTb.Text;
            cb.OnDraftDescriptionChanged(_draftDesc.Trim());
        };
        descTb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; cb.OnFocusDrawing(); }
        };
        sp.Children.Add(descTb);

        // Bottom: Draw Rectangle & Draw Polyline buttons (no Cancel or Draw Zone button; ESC cancels)
        var btnGrid = new UniformGrid { Rows = 1, Columns = 2 };
        var rectBtn = AcadTheme.MakeButton("Draw Rectangle", primary: !_newAsPoly, compact: true);
        rectBtn.Padding = new Thickness(8, 5, 8, 5);
        rectBtn.Margin = new Thickness(0, 0, 3, 0);
        rectBtn.Click += (_, _) =>
        {
            _newAsPoly = false;
            BuildNewZoneCard(cb, t);
            cb.OnStartNewZone(false, _draftDesc.Trim());
        };
        var polyBtn = AcadTheme.MakeButton("Draw Polyline", primary: _newAsPoly, compact: true);
        polyBtn.Padding = new Thickness(8, 5, 8, 5);
        polyBtn.Margin = new Thickness(3, 0, 0, 0);
        polyBtn.Click += (_, _) =>
        {
            _newAsPoly = true;
            BuildNewZoneCard(cb, t);
            cb.OnStartNewZone(true, _draftDesc.Trim());
        };
        btnGrid.Children.Add(rectBtn);
        btnGrid.Children.Add(polyBtn);
        sp.Children.Add(btnGrid);

        var hint = AcadTheme.Label(
            _newAsPoly ? "Polyline drawing active on canvas. Press ESC to cancel." : "Rectangle drawing active on canvas. Press ESC to cancel.",
            muted: true, size: 9.5);
        hint.Margin = new Thickness(0, 5, 0, 0);
        sp.Children.Add(hint);

        var card = AcadTheme.Card(sp, new Thickness(9, 8, 9, 8));
        card.BorderBrush = t.Accent;
        _addPanelHost.Child = card;
        // AI:do NOT call descTb.Focus() here so AutoCAD keeps viewport focus while the draw command runs
    }

    private UIElement BuildInlineFloorPicker(List<FloorModel> allFloors, ZoneModel z, ZonesCallbacks cb)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var box = AcadTheme.MakeCombo();
        box.Margin = new Thickness(0, 0, 5, 0);
        foreach (var f in allFloors) box.Items.Add(string.IsNullOrWhiteSpace(f.Name) ? "Floor" : f.Name);
        box.SelectedIndex = Math.Max(0, allFloors.FindIndex(f => f.Id == z.ControlFloorId));

        var cancel = AcadTheme.MakeButton("×", compact: true);
        cancel.Click += (_, e) => { e.Handled = true; _floorZoneId = null; Rebuild(false); };
        var apply = AcadTheme.MakeButton("Set", primary: true, compact: true);
        apply.Margin = new Thickness(0, 0, 3, 0);
        apply.Click += (_, e) =>
        {
            e.Handled = true;
            var chosen = box.SelectedIndex >= 0 ? allFloors[box.SelectedIndex].Id : z.ControlFloorId;
            _floorZoneId = null;
            cb.OnSetControlFloor(z, chosen);
        };
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(apply, Dock.Right);
        row.Children.Add(cancel);
        row.Children.Add(apply);
        row.Children.Add(box);
        return row;
    }

    private static bool IsInteractiveChild(DependencyObject? src, DependencyObject stopAt)
    {
        var cur = src;
        while (cur != null && !ReferenceEquals(cur, stopAt))
        {
            if (cur is ButtonBase or TextBoxBase or ComboBox or ComboBoxItem) return true;
            cur = (cur is Visual or Visual3D ? VisualTreeHelper.GetParent(cur) : null) ?? LogicalTreeHelper.GetParent(cur);
        }
        return false;
    }
}
