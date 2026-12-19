using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Autodesk.Internal.Windows;
using Autodesk.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace TXToolkit.Ribbon;

public static class RibbonBuilder
{
    private static RibbonToggleButton? _autoLockBtn;
    private static RibbonToggleButton? _covVisBtn;
    private static RibbonCompositeItem? _loadScopeItem;
    private static RibbonSeparator? _loadScopeSep;
    private static bool _suppressToggle;
    private static readonly List<(RibbonItem Item, string IconKey, bool Large)> _iconItems = new();

    private sealed class RelayCmd : ICommand
    {
        private readonly Action<object?> _exec;
        public RelayCmd(Action<object?> exec) => _exec = exec;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _exec(parameter);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }

    private static readonly ICommand CommandDispatch = new RelayCmd(p =>
    {
        if (p is not RibbonCommandItem item || item.CommandParameter is not string cmd) return;
        var doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc == null || doc.IsDisposed) return;
        CadHelpers.SendCommand(doc, cmd);
    });

    public static void BuildOrRefresh()
    {
        var rc = ComponentManager.Ribbon;
        if (rc == null) return;
        var existing = rc.FindTab(Constants.RibbonTabId);
        if (existing != null)
        {
            RefreshIcons();
            return;
        }

        _iconItems.Clear();
        var tab = new RibbonTab { Id = Constants.RibbonTabId, Title = Constants.RibbonTabTitle, Name = Constants.RibbonTabTitle };

        tab.Panels.Add(CreateComingSoonPanel("Clean", "TXTK_PNL_CLEAN"));
        tab.Panels.Add(CreateComingSoonPanel("Design", "TXTK_PNL_DESIGN"));
        tab.Panels.Add(CreateComingSoonPanel("Analytics", "TXTK_PNL_ANALYTICS"));
        tab.Panels.Add(CreateLiveLinkPanel());

        rc.Tabs.Add(tab);
    }

    private static RibbonPanel CreateComingSoonPanel(string title, string id)
    {
        var src = new RibbonPanelSource { Id = id, Title = title };
        var btn = new RibbonButton
        {
            Id = id + "_SOON",
            Text = "Coming\nSoon",
            Name = $"{title} - Coming Soon",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Large,
            Orientation = Orientation.Vertical,
            IsEnabled = false,
            ToolTip = $"{title} tools are coming in a future release of TX Toolkit."
        };
        _iconItems.Add((btn, "soon", true));
        src.Items.Add(btn);
        return new RibbonPanel { Source = src };
    }

    private static RibbonPanel CreateLiveLinkPanel()
    {
        var src = new RibbonPanelSource { Id = "TXTK_PNL_LIVELINK", Title = "LiveLink" };

        src.Items.Add(MakeBtn("TXTK_LL_SETUP", "Setup", "setup", true, "_.TXLL_SETUP",
            "Configure LiveLink system type, buildings, reserve, and default sensor mounting height."));
        src.Items.Add(MakeBtn("TXTK_LL_REFS", "References", "references", true, "_.TXLL_REFS",
            "Recognize and configure luminaire, emergency (DST), sensor, and PB4 references."));

        src.Items.Add(new RibbonSeparator());

        src.Items.Add(MakeBtn("TXTK_LL_FLOORS", "Floors", "floors", true, "_.TXLL_FLOORS",
            "Define and edit floor bounding boxes with auto-suggested names."));
        src.Items.Add(MakeBtn("TXTK_LL_ZONES", "Zones", "zones", true, "_.TXLL_ZONES",
            "Draw and edit DALI circuit zones (A1, A2, B1...), including multi-floor staircase zones."));

        var placeCol = new RibbonRowPanel();
        placeCol.Items.Add(MakeBtn("TXTK_LL_MANADDR", "Manual address", "manual", false, "_.TXLL_MANADDR",
            "Open the Manual Address palette to place extra DALI gear or DST emergency address tags."));
        placeCol.Items.Add(new RibbonRowBreak());
        placeCol.Items.Add(MakeBtn("TXTK_LL_PB4", "PB4 placement", "pb4", false, "_.TXLL_PB4",
            "Continuously place 200x200 mm PB4 blocks until ESC is pressed."));
        placeCol.Items.Add(new RibbonRowBreak());
        placeCol.Items.Add(MakeBtn("TXTK_LL_SENSOR", "Sensor coverage", "sensor", false, "_.TXLL_SENSORCOV",
            "Generate mounting-height sensor coverage blocks, or select existing ones to change height/type."));
        src.Items.Add(placeCol);

        src.Items.Add(MakeBtn("TXTK_LL_LABEL", "Update\nLabels", "refresh", true, "_.TXLL_LABEL",
            "Tags update automatically on LiveLink edits. Click to manually recalculate and refresh all tags after drawing edits."));

        src.Items.Add(new RibbonSeparator());

        src.Items.Add(MakeBtn("TXTK_LL_CONFIG", "Configurator", "configurator", true, "_.TXLL_CONFIG",
            "Open the embedded LiveLink Planner configurator synced with this drawing."));

        var expCol = new RibbonRowPanel();
        expCol.Items.Add(MakeBtn("TXTK_LL_EXCEL", "Excel export", "excel", false, "_.TXLL_EXCEL",
            "Export the LiveLink schedule, BOM, and circuit detail to a single-tab Excel workbook."));
        expCol.Items.Add(new RibbonRowBreak());
        expCol.Items.Add(MakeBtn("TXTK_LL_WIRING", "Wiring diagram", "wiring", false, "_.TXLL_WIRING",
            "Save LiveLink Premium wiring schematic to DXF or place it on the current drawing."));
        expCol.Items.Add(new RibbonRowBreak());
        expCol.Items.Add(MakeBtn("TXTK_LL_LLP", "Export .llp", "llp", false, "_.TXLL_LLP",
            "Export the LiveLink Planner project as an .llp file compatible with the browser HTML version."));
        src.Items.Add(expCol);

        var optCol = new RibbonRowPanel();
        _covVisBtn = new RibbonToggleButton
        {
            Id = "TXTK_LL_COVVIS",
            Text = "Coverage",
            Name = "Sensor Coverage Visibility",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            IsChecked = true,
            ToolTip = "Show or hide sensor detection coverage rings (PIR coverage layer)."
        };
        _covVisBtn.CheckStateChanged += (_, _) =>
        {
            if (_suppressToggle) return;
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null && !doc.IsDisposed)
                LiveLinkService.Instance.SetCoverageVisible(doc, _covVisBtn.IsChecked == true);
        };
        _iconItems.Add((_covVisBtn, "eye", false));
        optCol.Items.Add(_covVisBtn);
        optCol.Items.Add(new RibbonRowBreak());

        _autoLockBtn = new RibbonToggleButton
        {
            Id = "TXTK_LL_AUTOLOCK",
            Text = "AutoLock",
            Name = "AutoLock",
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            IsChecked = false,
            ToolTip = "Automatically lock LiveLink layers when no LiveLink tool is active."
        };
        _autoLockBtn.CheckStateChanged += (_, _) =>
        {
            if (_suppressToggle) return;
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null && !doc.IsDisposed)
                LiveLinkService.Instance.SetAutoLock(doc, _autoLockBtn.IsChecked == true);
        };
        _iconItems.Add((_autoLockBtn, "unlock", false));
        optCol.Items.Add(_autoLockBtn);
        src.Items.Add(optCol);

        _loadScopeSep = new RibbonSeparator { IsVisible = false };
        src.Items.Add(_loadScopeSep);

        // AI:explicit Width+MinWidth+ShowText=false prevents AdWindows from clipping the right edge of RibbonCompositeItem
        var tpl = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(LoadScopeControl)) };
        _loadScopeItem = new RibbonCompositeItem
        {
            Id = "TXTK_LL_LOADSCOPE",
            Name = "Load Scope",
            ShowText = false,
            ShowImage = false,
            Width = LoadScopeControl.ControlWidth + 14,
            MinWidth = LoadScopeControl.ControlWidth + 14,
            Content = tpl,
            IsVisible = false,
            ToolTip = "Live DALI gear addresses, input addresses, and total mA load of the selected or active zone."
        };
        src.Items.Add(_loadScopeItem);

        RefreshIcons();
        return new RibbonPanel { Source = src };
    }

    private static RibbonButton MakeBtn(string id, string text, string iconKey, bool large, string cmd, string tip)
    {
        var btn = new RibbonButton
        {
            Id = id,
            Text = text,
            Name = text.Replace("\n", " "),
            ShowText = true,
            ShowImage = true,
            Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
            Orientation = large ? Orientation.Vertical : Orientation.Horizontal,
            CommandHandler = CommandDispatch,
            CommandParameter = cmd,
            ToolTip = new RibbonToolTip { Title = text.Replace("\n", " "), Content = tip, Command = cmd.TrimStart('_', '.') }
        };
        _iconItems.Add((btn, iconKey, large));
        return btn;
    }

    public static void RefreshIcons()
    {
        foreach (var (item, key, large) in _iconItems)
        {
            string actual = key;
            if (item == _autoLockBtn) actual = _autoLockBtn.IsChecked == true ? "lock" : "unlock";
            else if (item == _covVisBtn) actual = _covVisBtn.IsChecked == true ? "eye" : "eye-off";
            var img = IconProvider.Get(actual, large);
            if (large) item.LargeImage = img;
            else item.Image = img;
        }
    }

    public static void SetAutoLockChecked(bool isChecked)
    {
        if (_autoLockBtn == null) return;
        _suppressToggle = true;
        try
        {
            if (_autoLockBtn.IsChecked != isChecked) _autoLockBtn.IsChecked = isChecked;
            _autoLockBtn.Image = IconProvider.Get(isChecked ? "lock" : "unlock", false);
        }
        finally { _suppressToggle = false; }
    }

    public static void SetCoverageVisibleChecked(bool visible)
    {
        if (_covVisBtn == null) return;
        _suppressToggle = true;
        try
        {
            if (_covVisBtn.IsChecked != visible) _covVisBtn.IsChecked = visible;
            _covVisBtn.Image = IconProvider.Get(visible ? "eye" : "eye-off", false);
        }
        finally { _suppressToggle = false; }
    }

    public static void SetLoadScopeVisible(bool visible)
    {
        bool changed = _loadScopeItem != null && _loadScopeItem.IsVisible != visible;
        if (_loadScopeItem != null) _loadScopeItem.IsVisible = visible;
        if (_loadScopeSep != null) _loadScopeSep.IsVisible = visible;
        if (changed)
        {
            try
            {
                var rc = ComponentManager.Ribbon;
                rc?.Dispatcher.BeginInvoke(() => { try { rc.InvalidateMeasure(); rc.UpdateLayout(); } catch { } });
            }
            catch { }
        }
    }
}
