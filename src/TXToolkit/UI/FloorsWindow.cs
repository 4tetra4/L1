using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Autodesk.AutoCAD.ApplicationServices;
using TXToolkit.Core;

namespace TXToolkit.UI;

public sealed class FloorsCallbacks
{
    public required Action<BuildingModel, string> OnAddFloor { get; init; }
    public required Action<FloorModel, string> OnRenameFloor { get; init; }
    public required Action<BuildingModel, string> OnRenameBuilding { get; init; }
    public required Action<FloorModel> OnRedrawFloor { get; init; }
    public required Action<BuildingModel, FloorModel> OnSetMainFloor { get; init; }
    public required Action<string, string, string?, bool, bool> OnSaveFloorOverride { get; init; }
    public required Action<BuildingModel, FloorModel> OnDeleteFloor { get; init; }
}

// AI:right-dockable Floors palette; click name to rename in place; "Mark on drawing" / "Adjust"; gear & bin icons; settings apply immediately and auto-hide when clicking away
public sealed class FloorsPaletteHost
{
    private readonly DockablePaletteHost<FloorsControl> _host = new(
        () => new FloorsControl(),
        "LiveLink Floors",
        "Floors",
        new Guid("8F2C10B4-7E3A-4D22-B19F-6A0000000002"),
        minWidth: 340,
        defaultWidth: 390,
        extraAllowedCommands: new[]
        {
            "TXLL_FLOORS", "TXLL_ADDFLOOR", "TXLL_REDRAWFLOOR",
            "GRIP_STRETCH", "GRIP_MOVE", "STRETCH", "MOVE", "PEDIT", "SCALE", "ERASE", "SELECT", "DESELECT"
        });

    public bool IsOpen => _host.IsOpen;
    public bool SuspendAutoClose { get => _host.SuspendAutoClose; set => _host.SuspendAutoClose = value; }

    public void Open(Document doc, ProjectState state, FloorsCallbacks cb, Action onClosed, bool expandNewFloor = false)
    {
        _host.Control.Bind(state, cb, onDone: () => _host.Close(true), expandNewFloor: expandNewFloor);
        _host.Show(doc, onClosed);
    }

    public void Refresh(ProjectState state, FloorsCallbacks cb, bool collapseNew = false)
    {
        if (!_host.IsOpen) return;
        _host.Control.Bind(state, cb, onDone: () => _host.Close(true), expandNewFloor: collapseNew ? false : null);
    }

    public void ForceClose(bool invokeCallback = false) => _host.Close(invokeCallback);
}

public sealed class FloorsControl : UserControl
{
    private readonly Border _addPanelHost = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _list = new();
    private ProjectState? _state;
    private FloorsCallbacks? _cb;
    private Action? _onDone;

    private bool _showAddCard;
    private string? _selectedAddBuildingId;
    private string? _renamingFloorId;
    private string? _renamingBuildingId;
    private string? _overrideFloorId;
    private string? _confirmDeleteFloorId;

    private FrameworkElement? _activeOverridePanel;
    private FrameworkElement? _activeOverrideToggle;
    private ComboBox? _activeOverrideCombo;

    public FloorsControl()
    {
        var t = AcadTheme.Current;
        Background = t.Bg;
        Foreground = t.Text;
        FontFamily = AcadTheme.UiFont;
        Focusable = true;

        var root = new DockPanel { Margin = new Thickness(12) };

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(AcadTheme.SectionHeader("03", "Floors"));
        var hint = AcadTheme.Label("Floor boxes are shown while Floors or Zones is open. Click a floor name to rename it in place.", muted: true, size: 10.5);
        hint.Margin = new Thickness(0, 0, 0, 6);
        top.Children.Add(hint);
        top.Children.Add(_addPanelHost);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var bot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var addBtn = AcadTheme.MakeButton("+ Add Floor", primary: true);
        addBtn.Click += (_, _) =>
        {
            _overrideFloorId = null;
            _showAddCard = true;
            Rebuild();
        };
        DockPanel.SetDock(addBtn, Dock.Left);

        var doneBtn = AcadTheme.MakeButton("Done");
        doneBtn.HorizontalAlignment = HorizontalAlignment.Right;
        doneBtn.Click += (_, _) => _onDone?.Invoke();
        DockPanel.SetDock(doneBtn, Dock.Right);

        bot.Children.Add(addBtn);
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

        // AI:auto-hide open floor settings panel when clicking anywhere outside it or leaving palette focus
        PreviewMouseDown += (_, e) =>
        {
            if (_overrideFloorId == null) return;
            if (_activeOverrideCombo?.IsDropDownOpen == true) return;
            var src = e.OriginalSource as DependencyObject;
            if (IsDescendantOf(src, _activeOverridePanel) || IsDescendantOf(src, _activeOverrideToggle)) return;
            _overrideFloorId = null;
            Rebuild();
        };

        IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (_overrideFloorId == null || IsKeyboardFocusWithin) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (_overrideFloorId != null && !IsKeyboardFocusWithin && _activeOverrideCombo?.IsDropDownOpen != true)
                {
                    _overrideFloorId = null;
                    Rebuild();
                }
            });
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_renamingFloorId != null || _renamingBuildingId != null || _overrideFloorId != null || _confirmDeleteFloorId != null)
            {
                e.Handled = true;
                _renamingFloorId = _renamingBuildingId = _overrideFloorId = _confirmDeleteFloorId = null;
                Rebuild();
            }
            else if (_showAddCard && (_state?.Buildings.Any(b => b.Floors.Count > 0) == true))
            {
                e.Handled = true;
                _showAddCard = false;
                Rebuild();
            }
            else if (Keyboard.FocusedElement is not TextBox)
            {
                e.Handled = true;
                _onDone?.Invoke();
            }
        };
    }

    public void Bind(ProjectState state, FloorsCallbacks cb, Action onDone, bool? expandNewFloor = null)
    {
        _state = state;
        _cb = cb;
        _onDone = onDone;
        if (expandNewFloor.HasValue) _showAddCard = expandNewFloor.Value;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_state == null || _cb == null) return;
        var state = _state;
        var cb = _cb;
        var t = AcadTheme.Current;

        _activeOverridePanel = null;
        _activeOverrideToggle = null;
        _activeOverrideCombo = null;

        BuildAddCard(state, cb, t);
        _list.Children.Clear();

        bool multiBldg = state.Buildings.Count > 1;
        bool isWifi = state.Settings.System == ControlSystem.Wifi;

        for (int bi = 0; bi < state.Buildings.Count; bi++)
        {
            var b = state.Buildings[bi];
            if (multiBldg)
            {
                if (_renamingBuildingId == b.Id)
                {
                    _list.Children.Add(BuildInlineRenameRow("Building name", b.Name,
                        nn => { _renamingBuildingId = null; cb.OnRenameBuilding(b, nn); },
                        () => { _renamingBuildingId = null; Rebuild(); }));
                }
                else
                {
                    var bLbl = MakeClickableName(
                        $"BUILDING {LiveLinkCalculator.IndexToLetters(bi)} - {(string.IsNullOrWhiteSpace(b.Name) ? $"Building {bi + 1}" : b.Name)}",
                        "Click to rename building", bold: true, size: 11, muted: true, t,
                        () => { _renamingBuildingId = b.Id; _renamingFloorId = null; _overrideFloorId = null; Rebuild(); });
                    bLbl.Margin = new Thickness(0, bi == 0 ? 0 : 10, 0, 4);
                    _list.Children.Add(bLbl);
                }
            }

            if (b.Floors.Count == 0 && !_showAddCard)
            {
                var emp = AcadTheme.Label("No floors defined yet. Click '+ Add Floor' to add one.", muted: true, size: 11.5);
                emp.Margin = new Thickness(4, 10, 4, 10);
                _list.Children.Add(emp);
            }

            for (int fi = 0; fi < b.Floors.Count; fi++)
            {
                var f = b.Floors[fi];
                bool isMain = !isWifi && (state.Settings.SeparateBuildings ? b.MainFloorId : state.MainFloorId) == f.Id;
                int zCount = state.Zones.Count(z => z.ControlFloorId == f.Id);

                var cardStack = new StackPanel();
                var row = new DockPanel();

                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var adjBtn = AcadTheme.MakeButton("Adjust", compact: true);
                adjBtn.ToolTip = "Adjust floor bounding box on the drawing";
                adjBtn.Margin = new Thickness(3, 0, 0, 0);
                adjBtn.Padding = new Thickness(7, 2, 7, 2);
                adjBtn.Click += (_, _) => cb.OnRedrawFloor(f);
                actions.Children.Add(adjBtn);

                if (!isWifi && !isMain)
                {
                    var mainBtn = AcadTheme.MakeButton("Main", compact: true);
                    mainBtn.ToolTip = "Set as main controller floor";
                    mainBtn.Margin = new Thickness(3, 0, 0, 0);
                    mainBtn.Padding = new Thickness(6, 2, 6, 2);
                    mainBtn.Click += (_, _) => cb.OnSetMainFloor(b, f);
                    actions.Children.Add(mainBtn);
                }

                if (!isWifi)
                {
                    bool optOpen = _overrideFloorId == f.Id;
                    var optBtn = AcadTheme.MakeIconButton(AcadTheme.GearIconData, "Floor hardware settings", active: optOpen);
                    optBtn.Margin = new Thickness(4, 0, 0, 0);
                    optBtn.Click += (_, _) =>
                    {
                        _overrideFloorId = optOpen ? null : f.Id;
                        _renamingFloorId = null;
                        _confirmDeleteFloorId = null;
                        Rebuild();
                    };
                    if (optOpen) _activeOverrideToggle = optBtn;
                    actions.Children.Add(optBtn);
                }

                var delBtn = AcadTheme.MakeIconButton(AcadTheme.TrashIconData, "Delete floor", danger: true);
                delBtn.Margin = new Thickness(4, 0, 0, 0);
                delBtn.Click += (_, _) =>
                {
                    _confirmDeleteFloorId = _confirmDeleteFloorId == f.Id ? null : f.Id;
                    _renamingFloorId = null;
                    _overrideFloorId = null;
                    Rebuild();
                };
                actions.Children.Add(delBtn);

                var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                if (_renamingFloorId == f.Id)
                {
                    left.Children.Add(BuildInlineRenameRow("Floor name", f.Name,
                        nn => { _renamingFloorId = null; if (!string.IsNullOrWhiteSpace(nn)) cb.OnRenameFloor(f, nn); else Rebuild(); },
                        () => { _renamingFloorId = null; Rebuild(); }, topMargin: 0));
                }
                else
                {
                    var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    titleRow.Children.Add(AcadTheme.Label($"{LiveLinkCalculator.FloorPrefix(state.Buildings.Count, bi, fi)}  ", bold: true, size: 12, muted: true));
                    string displayName = string.IsNullOrWhiteSpace(f.Name) ? $"Floor {fi + 1}" : f.Name;
                    var nameEl = MakeClickableName(displayName, "Click to rename floor", bold: true, size: 12, muted: false, t,
                        () => { _renamingFloorId = f.Id; _renamingBuildingId = null; _overrideFloorId = null; _confirmDeleteFloorId = null; Rebuild(); });
                    titleRow.Children.Add(nameEl);
                    if (isMain)
                    {
                        titleRow.Children.Add(new Border
                        {
                            Background = t.BrandRed, CornerRadius = new CornerRadius(2),
                            Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(6, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock { Text = "MAIN", Foreground = Brushes.White, FontSize = 9, FontWeight = FontWeights.Bold }
                        });
                    }
                    left.Children.Add(titleRow);
                }
                left.Children.Add(AcadTheme.Label($"{zCount} zone{(zCount == 1 ? "" : "s")}", muted: true, size: 10.5));

                DockPanel.SetDock(actions, Dock.Right);
                row.Children.Add(actions);
                row.Children.Add(left);
                cardStack.Children.Add(row);

                if (_overrideFloorId == f.Id)
                {
                    var ovPanel = BuildInlineOverride(state, b, f, cb, t);
                    _activeOverridePanel = ovPanel;
                    cardStack.Children.Add(ovPanel);
                }
                else if (_confirmDeleteFloorId == f.Id)
                {
                    cardStack.Children.Add(BuildInlineDeleteConfirm(
                        zCount > 0 ? $"Delete '{f.Name}' and its {zCount} zone(s)?" : $"Delete '{f.Name}'?",
                        () => { _confirmDeleteFloorId = null; cb.OnDeleteFloor(b, f); },
                        () => { _confirmDeleteFloorId = null; Rebuild(); }, t));
                }

                var card = AcadTheme.Card(cardStack, new Thickness(9, 7, 9, 7));
                card.Margin = new Thickness(0, 0, 0, 5);
                if (_overrideFloorId == f.Id) card.BorderBrush = t.Accent;
                _list.Children.Add(card);
            }
        }
    }

    private void BuildAddCard(ProjectState state, FloorsCallbacks cb, ThemePalette t)
    {
        if (!_showAddCard)
        {
            _addPanelHost.Child = null;
            _addPanelHost.Visibility = Visibility.Collapsed;
            return;
        }
        _addPanelHost.Visibility = Visibility.Visible;
        var bldg = state.Buildings.FirstOrDefault(b => b.Id == _selectedAddBuildingId) ?? state.Buildings[0];
        _selectedAddBuildingId = bldg.Id;

        var sp = new StackPanel();
        sp.Children.Add(AcadTheme.Label("NEW FLOOR", bold: true, size: 10.5, muted: true));

        if (state.Buildings.Count > 1)
        {
            var bcb = AcadTheme.MakeCombo();
            bcb.Margin = new Thickness(0, 5, 0, 4);
            for (int i = 0; i < state.Buildings.Count; i++)
                bcb.Items.Add(string.IsNullOrWhiteSpace(state.Buildings[i].Name) ? $"Building {i + 1}" : state.Buildings[i].Name);
            bcb.SelectedIndex = Math.Max(0, state.Buildings.IndexOf(bldg));
            bcb.SelectionChanged += (_, _) =>
            {
                if (bcb.SelectedIndex >= 0 && bcb.SelectedIndex < state.Buildings.Count)
                {
                    _selectedAddBuildingId = state.Buildings[bcb.SelectedIndex].Id;
                    BuildAddCard(state, cb, t);
                }
            };
            sp.Children.Add(bcb);
        }

        var last = bldg.Floors.LastOrDefault();
        var suggested = LiveLinkCalculator.SuggestNextFloorName(last?.Name);
        if (string.IsNullOrEmpty(suggested)) suggested = bldg.Floors.Count == 0 ? "Ground Floor" : $"Floor {bldg.Floors.Count + 1}";

        var tb = AcadTheme.Input(suggested);
        tb.Margin = new Thickness(0, 5, 0, 6);

        void StartDraw()
        {
            var nm = tb.Text.Trim();
            if (string.IsNullOrEmpty(nm)) return;
            _showAddCard = false;
            BuildAddCard(state, cb, t);
            cb.OnAddFloor(bldg, nm);
        }

        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; StartDraw(); }
        };
        sp.Children.Add(tb);

        var row = new DockPanel();
        var drawBtn = AcadTheme.MakeButton("Mark on drawing", primary: true, compact: true);
        drawBtn.Click += (_, _) => StartDraw();
        var cancelBtn = AcadTheme.MakeButton("Cancel", compact: true);
        cancelBtn.Margin = new Thickness(0, 0, 6, 0);
        cancelBtn.Click += (_, _) => { _showAddCard = false; BuildAddCard(state, cb, t); };
        DockPanel.SetDock(drawBtn, Dock.Right);
        DockPanel.SetDock(cancelBtn, Dock.Right);
        row.Children.Add(drawBtn);
        row.Children.Add(cancelBtn);
        row.Children.Add(AcadTheme.Label("Press Enter, then mark 2 corners.", muted: true, size: 10));
        sp.Children.Add(row);

        var card = AcadTheme.Card(sp, new Thickness(9, 8, 9, 8));
        card.BorderBrush = t.Accent;
        _addPanelHost.Child = card;
        Dispatcher.BeginInvoke(() => { tb.Focus(); tb.SelectAll(); Keyboard.Focus(tb); });
    }

    private FrameworkElement BuildInlineOverride(ProjectState state, BuildingModel bldg, FloorModel floor, FloorsCallbacks cb, ThemePalette t)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 2) };
        sp.Children.Add(new Border { Height = 1, Background = t.Border, Margin = new Thickness(0, 0, 0, 7) });
        string? servedFrom = floor.ServedFromFloorId;
        bool useGw = floor.UseGateways;
        bool localHw = floor.LocalHardware;
        bool initializing = true;

        void ApplyNow()
        {
            if (initializing) return;
            cb.OnSaveFloorOverride(bldg.Id, floor.Id, servedFrom, useGw, localHw);
        }

        if (state.Settings.PerFloor)
        {
            sp.Children.Add(AcadTheme.Label("Service this floor from:", bold: true, size: 10.5));
            var cbox = AcadTheme.MakeCombo();
            cbox.Margin = new Thickness(0, 4, 0, 6);
            var opts = new List<(string? Id, string Label)> { (null, "This floor (dedicated hardware)") };
            for (int i = 0; i < bldg.Floors.Count; i++)
            {
                var o = bldg.Floors[i];
                if (o.Id == floor.Id) continue;
                opts.Add((o.Id, string.IsNullOrWhiteSpace(o.Name) ? $"Floor {i + 1}" : o.Name));
            }
            foreach (var o in opts) cbox.Items.Add(o.Label);
            cbox.SelectedIndex = Math.Max(0, opts.FindIndex(o => o.Id == servedFrom));
            cbox.SelectionChanged += (_, _) =>
            {
                var next = cbox.SelectedIndex >= 0 ? opts[cbox.SelectedIndex].Id : null;
                if (next == servedFrom) return;
                servedFrom = next;
                ApplyNow();
            };
            _activeOverrideCombo = cbox;
            sp.Children.Add(cbox);

            if (state.Settings.Hardware == HardwareFormat.Kits)
            {
                var chk = AcadTheme.MakeCheck("Use individual DIN gateways instead of kit", useGw, v => { useGw = v; ApplyNow(); });
                chk.FontSize = 11;
                sp.Children.Add(chk);
            }
        }
        else
        {
            var chk = AcadTheme.MakeCheck("Force dedicated gateways on this floor", localHw, v => { localHw = v; ApplyNow(); });
            chk.FontSize = 11;
            sp.Children.Add(chk);
        }

        var note = AcadTheme.Label("Changes apply automatically. Click away to close.", muted: true, size: 9.5);
        note.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(note);

        initializing = false;
        var wrap = new Border { Background = Brushes.Transparent, Focusable = true, Child = sp };
        Dispatcher.BeginInvoke(() => { if (!IsKeyboardFocusWithin) wrap.Focus(); });
        return wrap;
    }

    private static FrameworkElement MakeClickableName(string text, string tooltip, bool bold, double size, bool muted, ThemePalette t, Action onClick)
    {
        var tb = new TextBlock
        {
            Text = text,
            Foreground = muted ? t.TextMuted : t.Text,
            FontFamily = AcadTheme.UiFont,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        var bd = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(2, 0, 3, 0),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Child = tb
        };
        bd.MouseEnter += (_, _) => { bd.Background = t.Hover; tb.TextDecorations = TextDecorations.Underline; };
        bd.MouseLeave += (_, _) => { bd.Background = Brushes.Transparent; tb.TextDecorations = null; };
        bd.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
        return bd;
    }

    internal static bool IsDescendantOf(DependencyObject? node, DependencyObject? ancestor)
    {
        if (node == null || ancestor == null) return false;
        var cur = node;
        while (cur != null)
        {
            if (ReferenceEquals(cur, ancestor)) return true;
            cur = (cur is Visual or Visual3D ? VisualTreeHelper.GetParent(cur) : null) ?? LogicalTreeHelper.GetParent(cur);
        }
        return false;
    }

    internal static UIElement BuildInlineRenameRow(string tooltip, string initial, Action<string> onSave, Action onCancel, double topMargin = 6)
    {
        var row = new DockPanel { Margin = new Thickness(0, topMargin, 0, 0) };
        var tb = AcadTheme.Input(initial, tooltip: tooltip);
        tb.Padding = new Thickness(6, 2, 6, 2);
        tb.Margin = new Thickness(0, 0, 5, 0);
        var cancel = AcadTheme.MakeButton("×", compact: true);
        cancel.Click += (_, e) => { e.Handled = true; onCancel(); };
        var save = AcadTheme.MakeButton("Save", primary: true, compact: true);
        save.Margin = new Thickness(0, 0, 3, 0);
        save.Click += (_, e) => { e.Handled = true; onSave(tb.Text.Trim()); };
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; onSave(tb.Text.Trim()); }
            else if (e.Key == Key.Escape) { e.Handled = true; onCancel(); }
        };
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        row.Children.Add(cancel);
        row.Children.Add(save);
        row.Children.Add(tb);
        row.Dispatcher.BeginInvoke(() => { tb.Focus(); tb.SelectAll(); Keyboard.Focus(tb); });
        return row;
    }

    internal static UIElement BuildInlineDeleteConfirm(string prompt, Action onYes, Action onNo, ThemePalette t)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var no = AcadTheme.MakeButton("Cancel", compact: true);
        no.Click += (_, e) => { e.Handled = true; onNo(); };
        var yes = AcadTheme.MakeButton("Delete", danger: true, compact: true);
        yes.Margin = new Thickness(0, 0, 4, 0);
        yes.Click += (_, e) => { e.Handled = true; onYes(); };
        var lbl = AcadTheme.Label(prompt, size: 10.5, bold: true);
        lbl.Foreground = t.Full;
        DockPanel.SetDock(no, Dock.Right);
        DockPanel.SetDock(yes, Dock.Right);
        row.Children.Add(no);
        row.Children.Add(yes);
        row.Children.Add(lbl);
        return row;
    }
}
