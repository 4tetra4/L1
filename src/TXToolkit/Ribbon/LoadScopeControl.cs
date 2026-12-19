using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TXToolkit.Core;
using TXToolkit.UI;

namespace TXToolkit.Ribbon;

public sealed class LoadScopeViewModel : INotifyPropertyChanged
{
    public static LoadScopeViewModel Instance { get; } = new();

    private string _zoneTitle = "No zone selected";
    private string _gearText = "0/64";
    private string _inputText = "0/64";
    private string _maText = "0/200 mA";
    private double _gearFraction;
    private double _inputFraction;
    private double _maFraction;
    private double _addrReserveFraction = 1.0;
    private double _maReserveFraction = 1.0;
    private bool _showAddrReserve;
    private bool _showMaReserve;
    private Brush _gearBrush = AcadTheme.Dark.Safe;
    private Brush _inputBrush = AcadTheme.Dark.Safe;
    private Brush _maBrush = AcadTheme.Dark.Safe;
    private Brush _pillBrush = AcadTheme.Dark.Accent;
    private string _statusBadge = "";
    private Visibility _badgeVisibility = Visibility.Collapsed;

    public string ZoneTitle { get => _zoneTitle; set => Set(ref _zoneTitle, value); }
    public string GearText { get => _gearText; set => Set(ref _gearText, value); }
    public string InputText { get => _inputText; set => Set(ref _inputText, value); }
    public string MaText { get => _maText; set => Set(ref _maText, value); }
    public double GearFraction { get => _gearFraction; set => Set(ref _gearFraction, value); }
    public double InputFraction { get => _inputFraction; set => Set(ref _inputFraction, value); }
    public double MaFraction { get => _maFraction; set => Set(ref _maFraction, value); }
    public double AddrReserveFraction { get => _addrReserveFraction; set => Set(ref _addrReserveFraction, value); }
    public double MaReserveFraction { get => _maReserveFraction; set => Set(ref _maReserveFraction, value); }
    public bool ShowAddrReserve { get => _showAddrReserve; set => Set(ref _showAddrReserve, value); }
    public bool ShowMaReserve { get => _showMaReserve; set => Set(ref _showMaReserve, value); }
    public Brush GearBrush { get => _gearBrush; set => Set(ref _gearBrush, value); }
    public Brush InputBrush { get => _inputBrush; set => Set(ref _inputBrush, value); }
    public Brush MaBrush { get => _maBrush; set => Set(ref _maBrush, value); }
    public Brush PillBrush { get => _pillBrush; set => Set(ref _pillBrush, value); }
    public string StatusBadge { get => _statusBadge; set => Set(ref _statusBadge, value); }
    public Visibility BadgeVisibility { get => _badgeVisibility; set => Set(ref _badgeVisibility, value); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T val, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, val)) return;
        field = val;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public void Update(string title, int gear, int inputs, int currentMa, ProjectSettings settings, int colorIndex = 0)
    {
        var (addrLim, maLim, maxMa) = LiveLinkCalculator.GetDesignLimits(settings);
        const int maxAddr = Catalog.MaxAddressesPerLine;
        var t = AcadTheme.Current;

        double gf = (double)gear / maxAddr;
        double inf = (double)inputs / maxAddr;
        double mf = maxMa > 0 ? (double)currentMa / maxMa : 0;

        Brush Pick(double r) => r >= 1.0 ? t.Full : r > 0.9 ? t.Near : t.Safe;

        ZoneTitle = title;
        GearText = $"{gear}/{maxAddr}";
        InputText = $"{inputs}/{maxAddr}";
        MaText = $"{currentMa}/{maxMa} mA";
        GearFraction = Math.Clamp(gf, 0, 1);
        InputFraction = Math.Clamp(inf, 0, 1);
        MaFraction = Math.Clamp(mf, 0, 1);
        ShowAddrReserve = settings.Reserve > 0 && settings.ReserveAddresses;
        ShowMaReserve = settings.Reserve > 0 && settings.ReserveCurrent;
        AddrReserveFraction = Math.Clamp((double)addrLim / maxAddr, 0, 1);
        MaReserveFraction = Math.Clamp((double)maLim / maxMa, 0, 1);
        GearBrush = Pick(gf);
        InputBrush = Pick(inf);
        MaBrush = Pick(mf);

        var (pr, pg, pb) = LiveLinkCalculator.HslToRgb(LiveLinkCalculator.GetPillColor(colorIndex).Hue, 0.72, 0.45);
        var pbBrush = new SolidColorBrush(Color.FromRgb(pr, pg, pb));
        pbBrush.Freeze();
        PillBrush = pbBrush;

        if (gear > maxAddr || inputs > maxAddr || currentMa > maxMa) { StatusBadge = "OVER"; BadgeVisibility = Visibility.Visible; }
        else if (gear > addrLim || inputs > addrLim || currentMa > maLim) { StatusBadge = "RESERVE"; BadgeVisibility = Visibility.Visible; }
        else { StatusBadge = ""; BadgeVisibility = Visibility.Collapsed; }
    }
}

// AI:3 inline horizontal bars (Gear, Inputs, Load) using star-column tracks so nothing ever clips on the right inside AutoCAD RibbonCompositeItem
public sealed class LoadScopeControl : UserControl
{
    public const double ControlWidth = 264.0;
    private readonly Border _outer;
    private readonly Border _dot;
    private readonly TextBlock _title;
    private readonly Border _badge;
    private readonly TextBlock _badgeTxt;
    private readonly BarRow _gear;
    private readonly BarRow _inputs;
    private readonly BarRow _load;

    private sealed class BarRow
    {
        public required Grid Row { get; init; }
        public required TextBlock Label { get; init; }
        public required TextBlock Value { get; init; }
        public required Border Track { get; init; }
        public required Grid TrackGrid { get; init; }
        public required Border Fill { get; init; }
        public required Border Tick { get; init; }
        public double Fraction;
        public double TickFraction = 1.0;
        public bool ShowTick;

        public void LayoutFill()
        {
            double w = TrackGrid.ActualWidth;
            if (w <= 0) return;
            Fill.Width = Math.Max(0, w * Math.Clamp(Fraction, 0, 1));
            Tick.Margin = new Thickness(Math.Clamp(w * TickFraction, 0, Math.Max(0, w - 1.5)), 0, 0, 0);
            Tick.Visibility = ShowTick ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public LoadScopeControl()
    {
        var vm = LoadScopeViewModel.Instance;
        Width = ControlWidth;
        MinWidth = ControlWidth;
        Height = 66;
        Margin = new Thickness(2, 1, 6, 1);
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        _dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        _title = new TextBlock { FontSize = 10, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _badgeTxt = new TextBlock { FontSize = 8, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
        _badge = new Border { CornerRadius = new CornerRadius(2), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(4, 0, 0, 0), Child = _badgeTxt, VerticalAlignment = VerticalAlignment.Center };

        var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        DockPanel.SetDock(_dot, Dock.Left);
        DockPanel.SetDock(_badge, Dock.Right);
        hdr.Children.Add(_dot);
        hdr.Children.Add(_badge);
        hdr.Children.Add(_title);

        _gear = BuildRow("Gears");
        _inputs = BuildRow("Inputs");
        _load = BuildRow("Load");

        var sp = new StackPanel();
        sp.Children.Add(hdr);
        sp.Children.Add(_gear.Row);
        sp.Children.Add(_inputs.Row);
        sp.Children.Add(_load.Row);

        _outer = new Border
        {
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 3, 7, 3),
            Child = sp
        };
        Content = _outer;

        void Sync()
        {
            var t = AcadTheme.Current;
            _outer.Background = t.Surface;
            _outer.BorderBrush = t.Border;
            _title.Foreground = t.Text;
            foreach (var r in new[] { _gear, _inputs, _load })
            {
                r.Label.Foreground = t.TextMuted;
                r.Value.Foreground = t.Text;
                r.Track.Background = t.Track;
            }

            _dot.Background = vm.PillBrush;
            _title.Text = vm.ZoneTitle;

            _gear.Value.Text = vm.GearText;
            _gear.Fill.Background = vm.GearBrush;
            _gear.Fraction = vm.GearFraction;
            _gear.TickFraction = vm.AddrReserveFraction;
            _gear.ShowTick = vm.ShowAddrReserve;
            _gear.LayoutFill();

            _inputs.Value.Text = vm.InputText;
            _inputs.Fill.Background = vm.InputBrush;
            _inputs.Fraction = vm.InputFraction;
            _inputs.TickFraction = vm.AddrReserveFraction;
            _inputs.ShowTick = vm.ShowAddrReserve;
            _inputs.LayoutFill();

            _load.Value.Text = vm.MaText;
            _load.Fill.Background = vm.MaBrush;
            _load.Fraction = vm.MaFraction;
            _load.TickFraction = vm.MaReserveFraction;
            _load.ShowTick = vm.ShowMaReserve;
            _load.LayoutFill();

            _badge.Visibility = vm.BadgeVisibility;
            _badgeTxt.Text = vm.StatusBadge;
            _badge.Background = vm.StatusBadge == "OVER" ? t.Full : t.Near;
        }

        void OnVmChanged(object? s, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Sync);
        void OnThemeChanged() => Dispatcher.BeginInvoke(Sync);

        Loaded += (_, _) =>
        {
            vm.PropertyChanged -= OnVmChanged;
            vm.PropertyChanged += OnVmChanged;
            AcadTheme.ThemeChanged -= OnThemeChanged;
            AcadTheme.ThemeChanged += OnThemeChanged;
            Sync();
        };
        Unloaded += (_, _) =>
        {
            vm.PropertyChanged -= OnVmChanged;
            AcadTheme.ThemeChanged -= OnThemeChanged;
        };
        Sync();
    }

    private static BarRow BuildRow(string caption)
    {
        var g = new Grid { Height = 14, Margin = new Thickness(0, 0.5, 0, 0.5) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

        var lbl = new TextBlock { Text = caption, FontSize = 9.5, VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock { FontSize = 9.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
        var fill = new Border { Height = 6, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var tick = new Border { Width = 1.5, Height = 8, Background = Brushes.White, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var tg = new Grid { Height = 6, ClipToBounds = false };
        tg.Children.Add(fill);
        tg.Children.Add(tick);
        var track = new Border { Height = 6, CornerRadius = new CornerRadius(2), Child = tg, VerticalAlignment = VerticalAlignment.Center };

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(track, 1);
        Grid.SetColumn(val, 2);
        g.Children.Add(lbl);
        g.Children.Add(track);
        g.Children.Add(val);

        var row = new BarRow { Row = g, Label = lbl, Value = val, Track = track, TrackGrid = tg, Fill = fill, Tick = tick };
        tg.SizeChanged += (_, _) => row.LayoutFill();
        return row;
    }
}
