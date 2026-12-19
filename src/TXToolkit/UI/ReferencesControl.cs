using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.AutoCAD.ApplicationServices;
using TXToolkit.Core;

namespace TXToolkit.UI;

// AI:right-dockable references palette; + Add sits directly below the last reference row (inline input); DST emergency is default
public sealed class ReferencesPaletteHost
{
    private readonly DockablePaletteHost<ReferencesControl> _host = new(
        () => new ReferencesControl(),
        "LiveLink References",
        "References",
        new Guid("8F2C10B4-7E3A-4D22-B19F-6A0000000001"),
        minWidth: 420,
        defaultWidth: 470,
        extraAllowedCommands: new[] { "TXLL_REFS", "TXLL_PICKREF" });

    public bool IsOpen => _host.IsOpen;

    public void Open(Document doc, ProjectState state, Action<bool> onSaveAndClose, Action<ReferenceRule> onPick, Action onRescan)
    {
        _host.Control.Bind(state,
            onOk: () =>
            {
                _host.Close(invokeCallback: false);
                onSaveAndClose(true);
            },
            onPick: rule =>
            {
                _host.SuspendAutoClose = true;
                onPick(rule);
            },
            onRescan: onRescan);

        _host.Show(doc, onClosed: () => onSaveAndClose(true));
    }

    public void RefreshCounts(ProjectState state)
    {
        _host.SuspendAutoClose = false;
        _host.Control.RefreshRows(state);
    }

    public void ForceClose(bool invokeCallback = false) => _host.Close(invokeCallback);
}

public sealed class ReferencesControl : UserControl
{
    private readonly StackPanel _rowsPanel = new();
    private readonly TextBlock _dstHeader;
    private readonly Border _emSegHost = new();
    private readonly TextBlock _statusText;
    private ProjectState? _state;
    private Action? _onOk;
    private Action<ReferenceRule>? _onPick;
    private Action? _onRescan;
    private bool _addingInline;
    private string _addError = "";

    public ReferencesControl()
    {
        var t = AcadTheme.Current;
        Background = t.Bg;
        Foreground = t.Text;
        FontFamily = AcadTheme.UiFont;

        var root = new DockPanel { Margin = new Thickness(10) };

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        top.Children.Add(AcadTheme.SectionHeader("02", "Luminaire & Device References"));
        var hint = AcadTheme.Label("Configure which drawing references count as DALI devices. Grid layers are ignored. Changes automatically recalculate zones and update labels.", muted: true, size: 10.5);
        hint.Margin = new Thickness(0, 0, 0, 8);
        top.Children.Add(hint);

        var emRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var emLbl = AcadTheme.Label("Emergency system:", bold: true, size: 11.5);
        emLbl.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(emLbl, Dock.Left);
        emRow.Children.Add(emLbl);
        emRow.Children.Add(_emSegHost);
        top.Children.Add(emRow);

        var hdrGrid = MakeRowGrid(true);
        hdrGrid.Margin = new Thickness(4, 2, 18, 4);
        AddCell(hdrGrid, AcadTheme.Label("REF", muted: true, size: 10, bold: true), 0);
        AddCell(hdrGrid, AcadTheme.Label("KIND / CTRL", muted: true, size: 10, bold: true), 1);
        _dstHeader = AcadTheme.Label("DST", muted: true, size: 10, bold: true);
        _dstHeader.HorizontalAlignment = HorizontalAlignment.Center;
        AddCell(hdrGrid, _dstHeader, 2);
        var cntH = AcadTheme.Label("QTY", muted: true, size: 10, bold: true);
        cntH.HorizontalAlignment = HorizontalAlignment.Center;
        AddCell(hdrGrid, cntH, 3);
        AddCell(hdrGrid, AcadTheme.Label("PICK", muted: true, size: 10, bold: true), 4);
        top.Children.Add(hdrGrid);
        top.Children.Add(new Border { Height = 1, Background = t.Border });

        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var bot = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        bot.Children.Add(new Border { Height = 1, Background = t.Border, Margin = new Thickness(0, 0, 0, 8) });
        _statusText = AcadTheme.Label("", muted: true, size: 10.5);
        _statusText.Margin = new Thickness(0, 0, 0, 6);
        bot.Children.Add(_statusText);

        var btnBar = new DockPanel();
        var scanBtn = AcadTheme.MakeButton("Rescan", compact: true);
        scanBtn.ToolTip = "Scan the drawing again for luminaire, emergency, and sensor references.";
        scanBtn.Click += (_, _) => _onRescan?.Invoke();
        DockPanel.SetDock(scanBtn, Dock.Left);

        var okBtn = AcadTheme.MakeButton("OK", primary: true);
        okBtn.HorizontalAlignment = HorizontalAlignment.Right;
        okBtn.Click += (_, _) => _onOk?.Invoke();
        DockPanel.SetDock(okBtn, Dock.Right);

        btnBar.Children.Add(scanBtn);
        btnBar.Children.Add(okBtn);
        bot.Children.Add(btnBar);

        DockPanel.SetDock(bot, Dock.Bottom);
        root.Children.Add(bot);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _rowsPanel
        };
        root.Children.Add(scroll);
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_addingInline && _state != null)
                {
                    e.Handled = true;
                    _addingInline = false;
                    _addError = "";
                    RefreshRows(_state);
                }
                else
                {
                    e.Handled = true;
                    _onOk?.Invoke();
                }
            }
        };
    }

    public void Bind(ProjectState state, Action onOk, Action<ReferenceRule> onPick, Action onRescan)
    {
        _state = state;
        _onOk = onOk;
        _onPick = onPick;
        _onRescan = onRescan;
        _addingInline = false;
        _addError = "";
        _emSegHost.Child = AcadTheme.MakeSegmented(new[]
        {
            (EmergencyMode.Dali, "DALI (DST)", (string?)null),
            (EmergencyMode.Standard, "Standard", (string?)null)
        }, state.Settings.EmergencyMode, mode =>
        {
            state.Settings.EmergencyMode = mode;
            ReferenceClassifier.ApplyEmergencyModeToggle(state.References, mode);
            RefreshRows(state);
        }, compact: true);
        RefreshRows(state);
    }

    public void RefreshRows(ProjectState state)
    {
        _state = state;
        ReferenceClassifier.SortAlphabetically(state.References);
        bool showDst = state.Settings.EmergencyMode == EmergencyMode.Dali;
        _dstHeader.Visibility = showDst ? Visibility.Visible : Visibility.Collapsed;
        _rowsPanel.Children.Clear();
        var t = AcadTheme.Current;

        if (state.References.Count == 0 && !_addingInline)
        {
            var empty = AcadTheme.Label("No references found. Click '+ Add reference' below or 'Rescan'.", muted: true, size: 11.5);
            empty.Margin = new Thickness(8, 12, 8, 8);
            _rowsPanel.Children.Add(empty);
        }

        int idx = 0;
        foreach (var rule in state.References)
        {
            var r = rule;
            var g = MakeRowGrid(showDst);
            g.Margin = new Thickness(2, 2, 2, 2);

            var refTb = AcadTheme.Input(r.Ref);
            refTb.Padding = new Thickness(5, 2, 5, 2);
            refTb.FontSize = 11.5;
            refTb.FontWeight = FontWeights.SemiBold;
            refTb.LostFocus += (_, _) =>
            {
                var norm = ReferenceClassifier.CleanText(refTb.Text);
                if (!string.IsNullOrEmpty(norm) && norm != r.Ref) { r.Ref = norm; RefreshRows(state); }
            };
            refTb.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    var norm = ReferenceClassifier.CleanText(refTb.Text);
                    if (!string.IsNullOrEmpty(norm)) r.Ref = norm;
                    RefreshRows(state);
                }
            };
            AddCell(g, refTb, 0);

            var ctrlSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (r.Kind == ReferenceKind.Luminaire)
            {
                var qtyTb = AcadTheme.Input(r.DaliQty.ToString(), 34, "DALI gear addresses per fitting");
                qtyTb.Padding = new Thickness(3, 2, 3, 2);
                qtyTb.FontSize = 11;
                qtyTb.TextAlignment = TextAlignment.Center;
                qtyTb.Margin = new Thickness(4, 0, 0, 0);
                qtyTb.Visibility = r.IsDali ? Visibility.Visible : Visibility.Collapsed;
                qtyTb.TextChanged += (_, _) =>
                {
                    if (int.TryParse(qtyTb.Text, out int q) && q >= 1 && q <= 64) r.DaliQty = q;
                };

                var daliTog = AcadTheme.MakeTogglePill(r.IsDali, "ET", "DALI", on =>
                {
                    r.IsDali = on;
                    if (on && r.DaliQty < 1) { r.DaliQty = 1; qtyTb.Text = "1"; }
                    qtyTb.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                    UpdateStatus();
                });
                daliTog.Padding = new Thickness(6, 2, 6, 2);
                daliTog.MinWidth = 42;
                ctrlSp.Children.Add(daliTog);
                ctrlSp.Children.Add(qtyTb);
            }
            else if (r.Kind == ReferenceKind.Sensor)
            {
                var cb = AcadTheme.MakeCombo();
                cb.Width = 118;
                foreach (var sp in Catalog.Sensors) cb.Items.Add(sp.Name);
                int selIdx = Math.Max(0, Catalog.Sensors.ToList().FindIndex(s => s.Id == r.SensorTypeId));
                cb.SelectedIndex = selIdx;
                cb.SelectionChanged += (_, _) =>
                {
                    if (cb.SelectedIndex >= 0 && cb.SelectedIndex < Catalog.Sensors.Count)
                    {
                        var sp = Catalog.Sensors[cb.SelectedIndex];
                        r.SensorTypeId = sp.Id;
                        r.SensorProfileId = sp.DefaultProfileId;
                    }
                };
                ctrlSp.Children.Add(cb);
            }
            else
            {
                ctrlSp.Children.Add(AcadTheme.Label("PB4 (4 mA)", muted: true, size: 10.5, bold: true));
            }

            var kindBtn = AcadTheme.MakeButton(r.Kind == ReferenceKind.Luminaire ? "L" : r.Kind == ReferenceKind.Sensor ? "S" : "P", compact: true);
            kindBtn.Width = 22; kindBtn.Padding = new Thickness(0, 2, 0, 2); kindBtn.Margin = new Thickness(4, 0, 0, 0);
            kindBtn.ToolTip = "Click to switch kind: L (Luminaire) / S (Sensor) / P (PB4)";
            kindBtn.Click += (_, _) =>
            {
                r.Kind = r.Kind switch { ReferenceKind.Luminaire => ReferenceKind.Sensor, ReferenceKind.Sensor => ReferenceKind.Pb4, _ => ReferenceKind.Luminaire };
                RefreshRows(state);
            };
            ctrlSp.Children.Add(kindBtn);
            AddCell(g, ctrlSp, 1);

            if (showDst)
            {
                if (r.Kind == ReferenceKind.Luminaire)
                {
                    var dstTog = AcadTheme.MakeTogglePill(r.IsDst, "Off", "DST", on =>
                    {
                        r.IsDst = on;
                        r.DstUserEdited = true;
                        UpdateStatus();
                    }, new SolidColorBrush(Color.FromRgb(0, 130, 60)));
                    dstTog.Padding = new Thickness(5, 2, 5, 2);
                    dstTog.MinWidth = 36;
                    dstTog.HorizontalAlignment = HorizontalAlignment.Center;
                    AddCell(g, dstTog, 2);
                }
                else
                {
                    var dash = AcadTheme.Label("-", muted: true, size: 11);
                    dash.HorizontalAlignment = HorizontalAlignment.Center;
                    AddCell(g, dash, 2);
                }
            }

            string cntStr = r.LastSeenCount.ToString();
            int extraPicks = r.MatchedHandles.Count + r.MatchedBlockNames.Count;
            var cntLbl = AcadTheme.Label(extraPicks > 0 ? $"{cntStr}*" : cntStr, muted: r.LastSeenCount == 0, size: 11);
            cntLbl.HorizontalAlignment = HorizontalAlignment.Center;
            cntLbl.ToolTip = extraPicks > 0 ? $"Matched {r.LastSeenCount} ({r.MatchedHandles.Count} picked entities, {r.MatchedBlockNames.Count} block names)" : $"Matched {r.LastSeenCount} in drawing";
            AddCell(g, cntLbl, 3);

            var pickBtn = AcadTheme.MakeButton("Pick", compact: true);
            pickBtn.ToolTip = "Select text, blocks, or block references in the drawing for this reference.";
            pickBtn.Click += (_, _) => _onPick?.Invoke(r);
            AddCell(g, pickBtn, 4);

            var delBtn = AcadTheme.MakeButton("×", compact: true);
            delBtn.Width = 22; delBtn.Padding = new Thickness(0, 1, 0, 1);
            delBtn.ToolTip = "Remove reference";
            delBtn.Click += (_, _) =>
            {
                state.References.Remove(r);
                RefreshRows(state);
            };
            AddCell(g, delBtn, 5);

            _rowsPanel.Children.Add(new Border
            {
                Background = idx % 2 == 0 ? Brushes.Transparent : t.SurfaceAlt,
                BorderBrush = t.Border,
                BorderThickness = new Thickness(0, 0, 0, 0.5),
                Padding = new Thickness(2, 3, 2, 3),
                Child = g
            });
            idx++;
        }

        // Inline + Add directly below the last reference row
        _rowsPanel.Children.Add(BuildAddFooterRow(state, t));
        UpdateStatus();
    }

    private UIElement BuildAddFooterRow(ProjectState state, ThemePalette t)
    {
        if (!_addingInline)
        {
            var addBtn = AcadTheme.MakeButton("+ Add reference", compact: true);
            addBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            addBtn.Margin = new Thickness(2, 8, 2, 4);
            addBtn.Padding = new Thickness(10, 6, 10, 6);
            addBtn.Click += (_, _) =>
            {
                _addingInline = true;
                _addError = "";
                RefreshRows(state);
            };
            return addBtn;
        }

        var box = new StackPanel();
        var row = new DockPanel();
        var tb = AcadTheme.Input("", tooltip: "e.g. A1, B/E, E1, PIR, EXIT, PB4");
        tb.Padding = new Thickness(6, 4, 6, 4);
        tb.Margin = new Thickness(0, 0, 6, 0);

        void Commit()
        {
            var norm = ReferenceClassifier.CleanText(tb.Text);
            if (string.IsNullOrWhiteSpace(norm))
            {
                _addingInline = false; _addError = ""; RefreshRows(state); return;
            }
            if (state.References.Any(r => r.Ref.Equals(norm, StringComparison.OrdinalIgnoreCase)))
            {
                _addError = $"'{norm}' is already in the list.";
                RefreshRows(state);
                return;
            }
            state.References.Add(ReferenceClassifier.Classify(norm, state.Settings.EmergencyMode));
            _addingInline = false;
            _addError = "";
            RefreshRows(state);
        }

        var cancelBtn = AcadTheme.MakeButton("Cancel", compact: true);
        cancelBtn.Click += (_, _) => { _addingInline = false; _addError = ""; RefreshRows(state); };
        var okAdd = AcadTheme.MakeButton("Add", primary: true, compact: true);
        okAdd.Margin = new Thickness(0, 0, 4, 0);
        okAdd.Click += (_, _) => Commit();

        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Commit(); }
            else if (e.Key == Key.Escape) { e.Handled = true; _addingInline = false; _addError = ""; RefreshRows(state); }
        };

        DockPanel.SetDock(cancelBtn, Dock.Right);
        DockPanel.SetDock(okAdd, Dock.Right);
        row.Children.Add(cancelBtn);
        row.Children.Add(okAdd);
        row.Children.Add(tb);
        box.Children.Add(row);

        var hint = AcadTheme.Label(string.IsNullOrEmpty(_addError) ? "Enter ref (e.g. A1, B/E, E1, PIR, EXIT) and press Enter." : _addError,
            muted: string.IsNullOrEmpty(_addError), size: 10);
        if (!string.IsNullOrEmpty(_addError)) hint.Foreground = t.Full;
        hint.Margin = new Thickness(2, 4, 0, 0);
        box.Children.Add(hint);

        var card = AcadTheme.Card(box, new Thickness(8, 7, 8, 7));
        card.Margin = new Thickness(2, 8, 2, 4);
        card.BorderBrush = t.Accent;
        Dispatcher.BeginInvoke(() => { tb.Focus(); Keyboard.Focus(tb); card.BringIntoView(); });
        return card;
    }

    private void UpdateStatus()
    {
        if (_state == null) return;
        int dali = _state.References.Count(r => r.Kind == ReferenceKind.Luminaire && r.IsDali);
        int dst = _state.Settings.EmergencyMode == EmergencyMode.Dali ? _state.References.Count(r => r.Kind == ReferenceKind.Luminaire && r.IsDst) : 0;
        int sens = _state.References.Count(r => r.Kind == ReferenceKind.Sensor);
        _statusText.Text = $"{_state.References.Count} refs  ·  {dali} DALI  ·  {dst} DST  ·  {sens} sensor";
    }

    private static Grid MakeRowGrid(bool showDst)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(showDst ? 46 : 0) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        return g;
    }

    private static void AddCell(Grid g, UIElement el, int col)
    {
        if (el is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left + 2, fe.Margin.Top, fe.Margin.Right + 2, fe.Margin.Bottom);
        Grid.SetColumn(el, col);
        g.Children.Add(el);
    }
}
