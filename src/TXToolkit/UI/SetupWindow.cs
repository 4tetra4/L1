using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using TXToolkit.Core;

namespace TXToolkit.UI;

// AI:zone/area-level only (EntryMode always Area); no dropdowns; title-sized "Project parameters" without red 01
public sealed class SetupWindow
{
    public bool SwitchToMm { get; private set; }

    public bool Show(ProjectState state, bool isMillimeters, string currentUnitsName)
    {
        var t = AcadTheme.Current;
        var w = AcadTheme.CreateWindow("TX Toolkit - LiveLink Project Setup", 580);
        var root = new StackPanel { Margin = new Thickness(18) };

        string projName = state.Name;
        var sys = state.Settings.System;
        int bldgCount = Math.Max(1, state.Buildings.Count);
        int reserve = state.Settings.Reserve;
        bool resAddr = state.Settings.ReserveAddresses;
        bool resCur = state.Settings.ReserveCurrent;
        bool perFloor = state.Settings.PerFloor;
        bool sepBldg = state.Settings.SeparateBuildings;
        var hw = state.Settings.Hardware;
        double mh = state.Settings.DefaultMountingHeightM > 0 ? state.Settings.DefaultMountingHeightM : 3.0;
        bool switchMm = !isMillimeters;

        root.Children.Add(new TextBlock
        {
            Text = "Project parameters",
            Foreground = t.Text,
            FontFamily = AcadTheme.UiFont,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var nameTb = AcadTheme.Input(projName);
        nameTb.Margin = new Thickness(0, 4, 0, 12);
        root.Children.Add(AcadTheme.Label("Project name", muted: true, size: 10.5, uppercase: true));
        root.Children.Add(nameTb);

        root.Children.Add(AcadTheme.Label("Control system", muted: true, size: 10.5, uppercase: true));
        UIElement? sepBldgPanel = null;
        UIElement? perFloorPanel = null;
        UIElement? hwPanel = null;

        void UpdateVisibility()
        {
            bool wifi = sys == ControlSystem.Wifi;
            if (perFloorPanel != null) { perFloorPanel.IsEnabled = !wifi; perFloorPanel.Opacity = wifi ? 0.45 : 1.0; }
            if (hwPanel != null) { hwPanel.IsEnabled = !wifi; hwPanel.Opacity = wifi ? 0.45 : 1.0; }
            if (sepBldgPanel != null) sepBldgPanel.Visibility = (!wifi && bldgCount > 1) ? Visibility.Visible : Visibility.Collapsed;
        }

        var sysSeg = AcadTheme.MakeSegmented(new (ControlSystem, string, string?)[]
        {
            (ControlSystem.Premium, "LiveLink Premium", "Server + gateways"),
            (ControlSystem.Dr, "LiveLink DR", "DR + gateways"),
            (ControlSystem.Wifi, "LiveLink WiFi", "Room controller")
        }, sys, v =>
        {
            sys = v;
            UpdateVisibility();
        });
        sysSeg.Margin = new Thickness(0, 4, 0, 12);
        root.Children.Add(sysSeg);

        var midGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });

        // Buildings stepper
        var bSp = new StackPanel();
        bSp.Children.Add(AcadTheme.Label("Buildings", muted: true, size: 10.5, uppercase: true));
        var stepRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var btnMinus = AcadTheme.MakeButton("-", compact: true); btnMinus.Width = 28; btnMinus.Height = 28;
        var bLbl = new TextBlock { Text = bldgCount.ToString(), FontSize = 15, FontWeight = FontWeights.SemiBold, Width = 36, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = t.Text };
        var btnPlus = AcadTheme.MakeButton("+", compact: true); btnPlus.Width = 28; btnPlus.Height = 28;
        btnMinus.Click += (_, _) => { if (bldgCount > 1) { bldgCount--; bLbl.Text = bldgCount.ToString(); btnMinus.IsEnabled = bldgCount > 1; UpdateVisibility(); } };
        btnPlus.Click += (_, _) => { bldgCount++; bLbl.Text = bldgCount.ToString(); btnMinus.IsEnabled = true; UpdateVisibility(); };
        btnMinus.IsEnabled = bldgCount > 1;
        stepRow.Children.Add(btnMinus); stepRow.Children.Add(bLbl); stepRow.Children.Add(btnPlus);
        bSp.Children.Add(stepRow);
        Grid.SetColumn(bSp, 0);
        midGrid.Children.Add(bSp);

        // Design reserve slider
        var rSp = new StackPanel();
        var rTop = new DockPanel();
        var rVal = AcadTheme.Label($"{reserve}%", bold: true, size: 12);
        DockPanel.SetDock(rVal, Dock.Right);
        rTop.Children.Add(rVal);
        rTop.Children.Add(AcadTheme.Label("Design reserve", muted: true, size: 10.5, uppercase: true));
        var slider = new Slider { Minimum = 0, Maximum = 30, TickFrequency = 1, IsSnapToTickEnabled = true, Value = reserve, Margin = new Thickness(0, 4, 0, 4) };
        slider.ValueChanged += (_, e) => { reserve = (int)e.NewValue; rVal.Text = $"{reserve}%"; };
        var rChecks = new StackPanel { Orientation = Orientation.Horizontal };
        var cbAddr = AcadTheme.MakeCheck("Addresses", resAddr, v => resAddr = v); cbAddr.Margin = new Thickness(0, 0, 14, 0);
        var cbCur = AcadTheme.MakeCheck("mA", resCur, v => resCur = v);
        rChecks.Children.Add(cbAddr); rChecks.Children.Add(cbCur);
        rSp.Children.Add(rTop); rSp.Children.Add(slider); rSp.Children.Add(rChecks);
        Grid.SetColumn(rSp, 2);
        midGrid.Children.Add(rSp);
        root.Children.Add(midGrid);

        // Extension hardware per floor (Yes/No segmented so both labels remain visible) + Gateway format side-by-side
        var optGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var pfSp = new StackPanel();
        pfSp.Children.Add(AcadTheme.Label("Extension hardware per floor", muted: true, size: 10.5, uppercase: true));
        var pfSeg = AcadTheme.MakeSegmented(new[]
        {
            (false, "No", (string?)null),
            (true, "Yes", (string?)null)
        }, perFloor, v => perFloor = v, compact: true);
        pfSeg.Margin = new Thickness(0, 5, 0, 0);
        pfSp.Children.Add(pfSeg);
        perFloorPanel = pfSp;
        Grid.SetColumn(pfSp, 0);
        optGrid.Children.Add(pfSp);

        var hwSp = new StackPanel();
        hwSp.Children.Add(AcadTheme.Label("Gateway format", muted: true, size: 10.5, uppercase: true));
        var hwSeg = AcadTheme.MakeSegmented(new[]
        {
            (HardwareFormat.Kits, "Extension kits", (string?)null),
            (HardwareFormat.Din, "DIN gateways", (string?)null)
        }, hw, v => hw = v, compact: true);
        hwSeg.Margin = new Thickness(0, 5, 0, 0);
        hwSp.Children.Add(hwSeg);
        hwPanel = hwSp;
        Grid.SetColumn(hwSp, 2);
        optGrid.Children.Add(hwSp);
        root.Children.Add(optGrid);

        // Controller per building (multi-building only)
        var sbSp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        sbSp.Children.Add(AcadTheme.Label("Controller per building", muted: true, size: 10.5, uppercase: true));
        var sbSeg = AcadTheme.MakeSegmented(new[]
        {
            (false, "Shared", (string?)null),
            (true, "Separate", (string?)null)
        }, sepBldg, v => sepBldg = v, compact: true);
        sbSeg.Margin = new Thickness(0, 5, 0, 0);
        sbSeg.Width = 260;
        sbSeg.HorizontalAlignment = HorizontalAlignment.Left;
        sbSp.Children.Add(sbSeg);
        sepBldgPanel = sbSp;
        root.Children.Add(sbSp);

        // Sensor mounting height (numeric input only, no preset buttons)
        var mhCardSp = new StackPanel();
        mhCardSp.Children.Add(AcadTheme.Label("Default sensor mounting height (m)", muted: true, size: 10.5, uppercase: true));
        var mhRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var mhTb = AcadTheme.Input(mh.ToString("0.##", CultureInfo.InvariantCulture), 100, "Used when generating sensor coverage blocks.");
        mhRow.Children.Add(mhTb);
        var unitLbl = AcadTheme.Label("m", muted: true);
        unitLbl.Margin = new Thickness(6, 0, 0, 0);
        mhRow.Children.Add(unitLbl);
        mhCardSp.Children.Add(mhRow);
        var mhCard = AcadTheme.Card(mhCardSp, new Thickness(10, 8, 10, 8));
        mhCard.Margin = new Thickness(0, 0, 0, 10);
        root.Children.Add(mhCard);

        if (!isMillimeters)
        {
            var cbMm = AcadTheme.MakeCheck($"Drawing units are currently {currentUnitsName}. Set INSUNITS to Millimeters (mm) (recommended).", switchMm, v => switchMm = v);
            cbMm.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(cbMm);
        }

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var cancel = AcadTheme.MakeButton("Cancel"); cancel.Margin = new Thickness(0, 0, 8, 0);
        cancel.Click += (_, _) => { w.DialogResult = false; };
        var ok = AcadTheme.MakeButton("Save & Continue", primary: true);
        ok.IsDefault = true;
        ok.Click += (_, _) =>
        {
            var rawMh = mhTb.Text.Trim().Replace(',', '.');
            if (!double.TryParse(rawMh, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedMh) || parsedMh < 0.5 || parsedMh > 50)
            {
                PromptDialog.Info("Invalid height", "Enter a sensor mounting height between 0.5 and 50 m.");
                mhTb.Focus();
                return;
            }
            mh = parsedMh;
            w.DialogResult = true;
        };
        btnRow.Children.Add(cancel); btnRow.Children.Add(ok);
        root.Children.Add(btnRow);

        UpdateVisibility();
        w.Content = root;
        w.Loaded += (_, _) => { nameTb.Focus(); nameTb.SelectAll(); };
        if (AcadTheme.ShowModal(w) != true) return false;

        state.Name = nameTb.Text.Trim();
        state.Settings.System = sys;
        state.Settings.Reserve = reserve;
        state.Settings.ReserveAddresses = resAddr;
        state.Settings.ReserveCurrent = resCur;
        state.Settings.PerFloor = perFloor;
        state.Settings.SeparateBuildings = sepBldg;
        state.Settings.Hardware = hw;
        state.Settings.EntryMode = EntryMode.Area;
        state.Settings.DefaultMountingHeightM = mh;
        state.SetupCompleted = true;

        while (state.Buildings.Count < bldgCount)
            state.Buildings.Add(new BuildingModel { Id = ProjectState.NewId("building") });
        if (state.Buildings.Count > bldgCount)
            state.Buildings.RemoveRange(bldgCount, state.Buildings.Count - bldgCount);

        LiveLinkCalculator.EnsureStructure(state);
        SwitchToMm = switchMm && !isMillimeters;
        return true;
    }
}
