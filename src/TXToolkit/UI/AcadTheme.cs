using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace TXToolkit.UI;

public sealed class ThemePalette
{
    public bool IsDark { get; init; }
    public SolidColorBrush Bg { get; init; } = null!;
    public SolidColorBrush Surface { get; init; } = null!;
    public SolidColorBrush SurfaceAlt { get; init; } = null!;
    public SolidColorBrush InputBg { get; init; } = null!;
    public SolidColorBrush Border { get; init; } = null!;
    public SolidColorBrush BorderStrong { get; init; } = null!;
    public SolidColorBrush Text { get; init; } = null!;
    public SolidColorBrush TextMuted { get; init; } = null!;
    public SolidColorBrush Accent { get; init; } = null!;
    public SolidColorBrush BrandRed { get; init; } = null!;
    public SolidColorBrush Hover { get; init; } = null!;
    public SolidColorBrush Safe { get; init; } = null!;
    public SolidColorBrush Near { get; init; } = null!;
    public SolidColorBrush Full { get; init; } = null!;
    public SolidColorBrush Track { get; init; } = null!;
}

// AI:tracks AutoCAD COLORTHEME sysvar (0=Dark, 1=Light)
public static class AcadTheme
{
    public static event Action? ThemeChanged;

    private static SolidColorBrush B(string hex)
    {
        var br = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        br.Freeze();
        return br;
    }

    public static readonly ThemePalette Dark = new()
    {
        IsDark = true,
        Bg = B("#2B2F36"),
        Surface = B("#353A42"),
        SurfaceAlt = B("#2F343C"),
        InputBg = B("#23262C"),
        Border = B("#474D57"),
        BorderStrong = B("#5C6470"),
        Text = B("#EAECEF"),
        TextMuted = B("#A4ACB8"),
        Accent = B("#0696D7"),
        BrandRed = B("#E60022"),
        Hover = B("#404650"),
        Safe = B("#28A173"),
        Near = B("#EDA230"),
        Full = B("#E54A4A"),
        Track = B("#1E2126")
    };

    public static readonly ThemePalette Light = new()
    {
        IsDark = false,
        Bg = B("#F2F3F5"),
        Surface = B("#FFFFFF"),
        SurfaceAlt = B("#F7F8FA"),
        InputBg = B("#FFFFFF"),
        Border = B("#D0D4DA"),
        BorderStrong = B("#A7AFB9"),
        Text = B("#1C1F24"),
        TextMuted = B("#606773"),
        Accent = B("#0078D4"),
        BrandRed = B("#E60022"),
        Hover = B("#E6E9EE"),
        Safe = B("#28A173"),
        Near = B("#EDA230"),
        Full = B("#E54A4A"),
        Track = B("#DCE0E6")
    };

    public static bool IsDark
    {
        get
        {
            try
            {
                var v = AcadApp.GetSystemVariable("COLORTHEME");
                return v == null || Convert.ToInt32(v) == 0;
            }
            catch { return true; }
        }
    }

    public static ThemePalette Current => IsDark ? Dark : Light;
    public static void NotifyChanged() => ThemeChanged?.Invoke();
    public static FontFamily UiFont { get; } = new("Segoe UI, Arial");

    public static Window CreateWindow(string title, double width, double? height = null, bool resizable = false)
    {
        var t = Current;
        var w = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = height.HasValue ? SizeToContent.Manual : SizeToContent.Height,
            Background = t.Bg,
            Foreground = t.Text,
            FontFamily = UiFont,
            FontSize = 12,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.SingleBorderWindow,
            ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize,
            ShowInTaskbar = false,
            Icon = Ribbon.IconProvider.GetLiveLinkWindowIcon()
        };
        if (height.HasValue) w.Height = height.Value;
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                try { w.DialogResult = false; } catch { w.Close(); }
            }
        };
        return w;
    }

    public static TextBlock Label(string text, bool muted = false, double size = 12, bool bold = false, bool uppercase = false)
    {
        var t = Current;
        return new TextBlock
        {
            Text = uppercase ? text.ToUpperInvariant() : text,
            Foreground = muted ? t.TextMuted : t.Text,
            FontFamily = UiFont,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    public static TextBox Input(string text = "", double width = double.NaN, string? tooltip = null)
    {
        var t = Current;
        var tb = new TextBox
        {
            Text = text,
            Background = t.InputBg,
            Foreground = t.Text,
            CaretBrush = t.Text,
            BorderBrush = t.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontFamily = UiFont,
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = tooltip
        };
        if (!double.IsNaN(width)) tb.Width = width;
        return tb;
    }

    public static Button MakeButton(string text, bool primary = false, bool danger = false, bool compact = false)
    {
        var t = Current;
        var bg = danger ? t.Full : primary ? t.Accent : t.Surface;
        var fg = (primary || danger) ? Brushes.White : t.Text;
        var bd = danger ? t.Full : primary ? t.Accent : t.BorderStrong;
        var btn = new Button
        {
            Content = text,
            Background = bg,
            Foreground = fg,
            BorderBrush = bd,
            BorderThickness = new Thickness(1),
            Padding = compact ? new Thickness(8, 3, 8, 3) : new Thickness(14, 6, 14, 6),
            FontFamily = UiFont,
            FontSize = compact ? 11 : 12,
            FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
            Cursor = Cursors.Hand,
            MinWidth = compact ? 0 : 76
        };
        ApplyFlatButtonTemplate(btn, primary ? B("#14A8EA") : danger ? B("#F05B5B") : t.Hover);
        return btn;
    }

    public static void ApplyFlatButtonTemplate(ButtonBase btn, Brush hoverBg, double radius = 3, HorizontalAlignment contentHAlign = HorizontalAlignment.Center, Brush? selectedHoverBg = null)
    {
        var border = new FrameworkElementFactory(typeof(Border), "bd");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, contentHAlign);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);

        var tpl = new ControlTemplate(btn.GetType()) { VisualTree = border };
        var trigHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        trigHover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
        tpl.Triggers.Add(trigHover);
        if (selectedHoverBg != null)
        {
            var mtSelHover = new MultiTrigger();
            mtSelHover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            mtSelHover.Conditions.Add(new Condition(FrameworkElement.TagProperty, "sel"));
            mtSelHover.Setters.Add(new Setter(Border.BackgroundProperty, selectedHoverBg, "bd"));
            tpl.Triggers.Add(mtSelHover);
        }
        var trigDis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        trigDis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
        tpl.Triggers.Add(trigDis);
        btn.Template = tpl;
    }

    // AI:24x24 Lucide-style vector stroke paths for palette action buttons (no font/emoji dependency)
    public const string GearIconData = "M 12 15 a 3 3 0 1 0 0 -6 a 3 3 0 0 0 0 6 Z M 19.4 15 a 1.65 1.65 0 0 0 0.33 1.82 l 0.06 0.06 a 2 2 0 1 1 -2.83 2.83 l -0.06 -0.06 a 1.65 1.65 0 0 0 -1.82 -0.33 a 1.65 1.65 0 0 0 -1 1.51 V 21 a 2 2 0 1 1 -4 0 v -0.09 A 1.65 1.65 0 0 0 9 19.4 a 1.65 1.65 0 0 0 -1.82 0.33 l -0.06 0.06 a 2 2 0 1 1 -2.83 -2.83 l 0.06 -0.06 a 1.65 1.65 0 0 0 0.33 -1.82 a 1.65 1.65 0 0 0 -1.51 -1 H 3 a 2 2 0 1 1 0 -4 h 0.09 A 1.65 1.65 0 0 0 4.6 9 a 1.65 1.65 0 0 0 -0.33 -1.82 l -0.06 -0.06 a 2 2 0 1 1 2.83 -2.83 l 0.06 0.06 a 1.65 1.65 0 0 0 1.82 0.33 H 9 a 1.65 1.65 0 0 0 1 -1.51 V 3 a 2 2 0 1 1 4 0 v 0.09 a 1.65 1.65 0 0 0 1 1.51 a 1.65 1.65 0 0 0 1.82 -0.33 l 0.06 -0.06 a 2 2 0 1 1 2.83 2.83 l -0.06 0.06 a 1.65 1.65 0 0 0 -0.33 1.82 V 9 c 0.26 0.604 0.852 0.997 1.51 1 H 21 a 2 2 0 1 1 0 4 h -0.09 a 1.65 1.65 0 0 0 -1.51 1 Z";
    public const string TrashIconData = "M3 6h18M8 6V4a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6M10 11v6M14 11v6";

    public static Button MakeIconButton(string pathData, string tooltip, bool active = false, bool danger = false, double iconSize = 13)
    {
        var t = Current;
        var stroke = active ? Brushes.White : danger ? t.Full : t.TextMuted;
        var path = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = stroke,
            StrokeThickness = 1.9,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            Width = iconSize,
            Height = iconSize,
            SnapsToDevicePixels = false
        };
        var vb = new Viewbox { Width = iconSize, Height = iconSize, Child = path };
        var btn = new Button
        {
            Content = vb,
            ToolTip = tooltip,
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            Background = active ? t.Accent : t.Surface,
            BorderBrush = active ? t.Accent : t.BorderStrong,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };
        ApplyFlatButtonTemplate(btn, active ? B("#14A8EA") : danger ? (t.IsDark ? B("#4A2629") : B("#FDECEC")) : t.Hover, 3);
        return btn;
    }

    public static Border MakeSegmented<T>(IReadOnlyList<(T Value, string Label, string? Sub)> options, T selected, Action<T> onChange, bool compact = false) where T : notnull
    {
        var t = Current;
        var grid = new UniformGrid { Rows = 1, Columns = options.Count };
        var btns = new List<(T Val, Button Btn)>();
        T current = selected;

        void Refresh()
        {
            foreach (var (v, b) in btns)
            {
                bool sel = EqualityComparer<T>.Default.Equals(v, current);
                b.Background = sel ? t.Accent : Brushes.Transparent;
                b.Foreground = sel ? Brushes.White : t.Text;
                b.FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                b.Tag = sel ? "sel" : "";
            }
        }

        foreach (var (val, lbl, sub) in options)
        {
            object content = lbl;
            if (!string.IsNullOrEmpty(sub))
            {
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = lbl, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 });
                sp.Children.Add(new TextBlock { Text = sub, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 10, Opacity = 0.78 });
                content = sp;
            }
            var btn = new Button
            {
                Content = content,
                BorderThickness = new Thickness(0),
                Padding = compact ? new Thickness(7, 3, 7, 3) : new Thickness(10, 6, 10, 6),
                Cursor = Cursors.Hand,
                FontFamily = UiFont,
                FontSize = compact ? 11 : 12
            };
                ApplyFlatButtonTemplate(btn, t.Hover, 2, selectedHoverBg: t.Accent);
            var captured = val;
            btn.Click += (_, _) =>
            {
                if (EqualityComparer<T>.Default.Equals(current, captured)) return;
                current = captured;
                Refresh();
                onChange(captured);
            };
            btns.Add((val, btn));
            grid.Children.Add(btn);
        }
        Refresh();

        return new Border
        {
            Background = t.InputBg,
            BorderBrush = t.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(2),
            Child = grid
        };
    }

    public static Button MakeTogglePill(bool initial, string offText, string onText, Action<bool> onChange, Brush? onColor = null)
    {
        var t = Current;
        bool state = initial;
        var activeBrush = onColor ?? t.Accent;
        var btn = new Button
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 3, 8, 3),
            FontFamily = UiFont,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            MinWidth = 44
        };
        void Refresh()
        {
            btn.Content = state ? onText : offText;
            btn.Background = state ? activeBrush : t.InputBg;
            btn.Foreground = state ? Brushes.White : t.TextMuted;
            btn.BorderBrush = state ? activeBrush : t.Border;
        }
        ApplyFlatButtonTemplate(btn, t.Hover, 3);
        btn.Click += (_, _) => { state = !state; Refresh(); onChange(state); };
        Refresh();
        return btn;
    }

    public static Border Card(UIElement child, Thickness? padding = null)
    {
        var t = Current;
        return new Border
        {
            Background = t.Surface,
            BorderBrush = t.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = padding ?? new Thickness(12, 10, 12, 10),
            Child = child
        };
    }

    public static UIElement SectionHeader(string num, string title)
    {
        var t = Current;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        sp.Children.Add(new TextBlock { Text = num + "  ", Foreground = t.BrandRed, FontWeight = FontWeights.Bold, FontSize = 13, FontFamily = UiFont });
        sp.Children.Add(new TextBlock { Text = title, Foreground = t.Text, FontWeight = FontWeights.SemiBold, FontSize = 13, FontFamily = UiFont });
        return sp;
    }

    public static CheckBox MakeCheck(string text, bool isChecked, Action<bool>? onChange = null)
    {
        var t = Current;
        var cb = new CheckBox
        {
            Content = text,
            IsChecked = isChecked,
            Foreground = t.Text,
            FontFamily = UiFont,
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (onChange != null)
        {
            cb.Checked += (_, _) => onChange(true);
            cb.Unchecked += (_, _) => onChange(false);
        }
        return cb;
    }

    public static ComboBox MakeCombo()
    {
        var t = Current;
        return new ComboBox
        {
            Background = t.InputBg,
            Foreground = t.IsDark ? Brushes.Black : t.Text,
            BorderBrush = t.Border,
            FontFamily = UiFont,
            FontSize = 11,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }

    public static bool? ShowModal(Window w) => AcadApp.ShowModalWindow(w);
    public static void ShowModeless(Window w) => AcadApp.ShowModelessWindow(w);
}
