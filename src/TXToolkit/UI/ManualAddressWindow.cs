using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.AutoCAD.ApplicationServices;
using TXToolkit.Core;

namespace TXToolkit.UI;

// AI:right-dockable Manual Address palette; no "Place addresses" button - clicking DALI Gear or Emergency immediately activates placement in the drawing
public sealed class ManualAddressPaletteHost
{
    private readonly DockablePaletteHost<ManualAddressControl> _host = new(
        () => new ManualAddressControl(),
        "Manual DALI Address",
        "Manual Address",
        new Guid("8F2C10B4-7E3A-4D22-B19F-6A0000000004"),
        minWidth: 280,
        defaultWidth: 310,
        extraAllowedCommands: new[] { "TXLL_MANADDR", "TXLL_MANADDR_PLACE" });

    public bool IsOpen => _host.IsOpen;
    public bool SuspendAutoClose { get => _host.SuspendAutoClose; set => _host.SuspendAutoClose = value; }

    public void Open(Document doc, ManualAddressKind initialKind, Action<ManualAddressKind> onSelectKind, Action onClosed)
    {
        _host.Control.Bind(initialKind, onSelectKind, onDone: () => _host.Close(true));
        _host.Show(doc, onClosed, preserveDwgFocus: true);
    }

    public void SetStatus(ManualAddressKind? activeKind, int sessionCount, string? detail = null)
    {
        if (!_host.IsOpen) return;
        _host.Control.Dispatcher.BeginInvoke(() => _host.Control.SetStatus(activeKind, sessionCount, detail));
    }

    public void ForceClose(bool invokeCallback = false) => _host.Close(invokeCallback);
}

public sealed class ManualAddressControl : UserControl
{
    private readonly Button _gearBtn;
    private readonly Button _emBtn;
    private readonly Border _statusCard;
    private readonly TextBlock _statusText;
    private readonly TextBlock _countText;
    private Action<ManualAddressKind>? _onSelect;
    private Action? _onDone;

    public ManualAddressControl()
    {
        var t = AcadTheme.Current;
        Background = t.Bg;
        Foreground = t.Text;
        FontFamily = AcadTheme.UiFont;

        var root = new DockPanel { Margin = new Thickness(12) };

        var top = new StackPanel();
        top.Children.Add(AcadTheme.SectionHeader("05", "Manual DALI Address"));
        var hint = AcadTheme.Label("Select a type below to start placing immediately. Each click inside a zone inserts the next available address. Press ESC to stop placing.", muted: true, size: 11);
        hint.Margin = new Thickness(0, 0, 0, 12);
        top.Children.Add(hint);

        _gearBtn = MakeModeCard("DALI Gear", "Orange (ACI 30) · 100 mm Ø", Color.FromRgb(255, 127, 0), t);
        _gearBtn.Margin = new Thickness(0, 0, 0, 8);
        _gearBtn.Click += (_, _) => Pick(ManualAddressKind.Gear);
        top.Children.Add(_gearBtn);

        _emBtn = MakeModeCard("Emergency (DST)", "Green (0, 130, 60) · 100 mm Ø", Color.FromRgb(0, 130, 60), t);
        _emBtn.Margin = new Thickness(0, 0, 0, 12);
        _emBtn.Click += (_, _) => Pick(ManualAddressKind.Emergency);
        top.Children.Add(_emBtn);

        _statusText = AcadTheme.Label("Placement active - click inside a zone.", size: 11, bold: true);
        _countText = AcadTheme.Label("Placed this session: 0", muted: true, size: 10.5);
        _countText.Margin = new Thickness(0, 3, 0, 0);
        var stSp = new StackPanel();
        stSp.Children.Add(_statusText);
        stSp.Children.Add(_countText);
        _statusCard = AcadTheme.Card(stSp, new Thickness(10, 8, 10, 8));
        top.Children.Add(_statusCard);

        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var doneBtn = AcadTheme.MakeButton("Done");
        doneBtn.HorizontalAlignment = HorizontalAlignment.Right;
        doneBtn.Margin = new Thickness(0, 10, 0, 0);
        doneBtn.Click += (_, _) => _onDone?.Invoke();
        DockPanel.SetDock(doneBtn, Dock.Bottom);
        root.Children.Add(doneBtn);

        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _onDone?.Invoke();
            }
        };
    }

    public void Bind(ManualAddressKind initial, Action<ManualAddressKind> onSelect, Action onDone)
    {
        _onSelect = onSelect;
        _onDone = onDone;
        UpdateVisuals(initial);
        SetStatus(initial, 0);
    }

    private void Pick(ManualAddressKind kind)
    {
        UpdateVisuals(kind);
        SetStatus(kind, -1);
        _onSelect?.Invoke(kind);
    }

    public void SetStatus(ManualAddressKind? activeKind, int sessionCount, string? detail = null)
    {
        var t = AcadTheme.Current;
        if (activeKind.HasValue)
        {
            string name = activeKind.Value == ManualAddressKind.Emergency ? "Emergency (DST)" : "DALI Gear";
            _statusText.Text = detail ?? $"Active: {name} - click in a zone.";
            _statusText.Foreground = t.Safe;
            _statusCard.BorderBrush = t.Safe;
            UpdateVisuals(activeKind.Value);
        }
        else
        {
            _statusText.Text = detail ?? "Paused - click DALI Gear or Emergency to resume.";
            _statusText.Foreground = t.TextMuted;
            _statusCard.BorderBrush = t.Border;
            UpdateVisuals(null);
        }
        if (sessionCount >= 0)
            _countText.Text = $"Placed this session: {sessionCount}";
    }

    private void UpdateVisuals(ManualAddressKind? active)
    {
        var t = AcadTheme.Current;
        void Style(Button b, bool on, Color accent)
        {
            b.Background = on ? t.Hover : t.Surface;
            b.BorderBrush = on ? new SolidColorBrush(accent) : t.BorderStrong;
            b.BorderThickness = new Thickness(on ? 2.5 : 1);
        }
        Style(_gearBtn, active == ManualAddressKind.Gear, Color.FromRgb(255, 127, 0));
        Style(_emBtn, active == ManualAddressKind.Emergency, Color.FromRgb(0, 130, 60));
    }

    private static Button MakeModeCard(string title, string sub, Color dotColor, ThemePalette t)
    {
        var dot = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(dotColor),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = t.Text });
        txt.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = t.TextMuted });

        var dp = new DockPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        DockPanel.SetDock(dot, Dock.Left);
        dp.Children.Add(dot);
        dp.Children.Add(txt);

        var btn = new Button
        {
            Content = dp,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 10, 12, 10),
            Cursor = Cursors.Hand,
            Background = t.Surface,
            BorderBrush = t.BorderStrong,
            BorderThickness = new Thickness(1)
        };
        AcadTheme.ApplyFlatButtonTemplate(btn, t.Hover, 4, HorizontalAlignment.Stretch);
        return btn;
    }
}
