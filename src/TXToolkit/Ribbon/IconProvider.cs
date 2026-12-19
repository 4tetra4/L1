using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TXToolkit.UI;

namespace TXToolkit.Ribbon;

// AI:pure resolution-independent WPF DrawingImage vector icons on exact 0..32 clipped canvas (using EllipseGeometry for circles so zero arc-center shift/clipping; LiveLink logo mirrors livelink.svg verbatim)
public static class IconProvider
{
    public static ImageSource? GetLiveLinkWindowIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var s = asm.GetManifestResourceStream("TXToolkit.Resources.livelink-48.png")
                       ?? asm.GetManifestResourceStream("TXToolkit.Resources.livelink-256.png");
            if (s == null) return GetLiveLinkIcon(true);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = s;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return GetLiveLinkIcon(true); }
    }

    // AI:exact vector coordinates from livelink.svg (viewBox 0 0 95 95): arc M47.5 5 A42.5 42.5 0 1 1 5 47.5 + dot (22,48) r=5.2
    public static ImageSource GetLiveLinkIcon(bool large)
    {
        int sz = large ? 32 : 16;
        var grp = new DrawingGroup
        {
            ClipGeometry = new RectangleGeometry(new Rect(0, 0, 95, 95))
        };
        grp.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 95, 95))));
        var red = Brush("#E60022");
        var pen = new Pen(red, 10.5) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
        pen.Freeze();
        grp.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M47.5,5 A42.5,42.5 0 1,1 5,47.5")));
        grp.Children.Add(new GeometryDrawing(red, null, new EllipseGeometry(new Point(22, 48), 5.6, 5.6)));
        double k = sz / 95.0;
        grp.Transform = new ScaleTransform(k, k);
        grp.Freeze();
        var img = new DrawingImage(grp);
        img.Freeze();
        return img;
    }

    public static ImageSource Get(string kind, bool large)
    {
        int sz = large ? 32 : 16;
        bool dark = AcadTheme.IsDark;
        string fg = dark ? "#E6E9EE" : "#242930";
        string muted = dark ? "#8A93A2" : "#767F8D";
        string accent = dark ? "#38BDF8" : "#0078D4";
        string green = "#28A173";
        string orange = "#E8932C";
        string red = "#E60022";
        double s = large ? 2.1 : 2.3;

        return kind switch
        {
            "configurator" => GetLiveLinkIcon(large),

            // 3 horizontal slider lines with a circle knob on each
            "setup" => Build(sz, g =>
            {
                // Row 1 (y=8, knob x=11)
                Line(g, 4, 8, 7.6, 8, fg, s);
                Line(g, 14.4, 8, 28, 8, fg, s);
                Circle(g, 11, 8, 3.2, accent, s, fillHex: null);
                // Row 2 (y=16, knob x=21)
                Line(g, 4, 16, 17.6, 16, fg, s);
                Line(g, 24.4, 16, 28, 16, fg, s);
                Circle(g, 21, 16, 3.2, accent, s, fillHex: null);
                // Row 3 (y=24, knob x=12.5)
                Line(g, 4, 24, 9.1, 24, fg, s);
                Line(g, 15.9, 24, 28, 24, fg, s);
                Circle(g, 12.5, 24, 3.2, accent, s, fillHex: null);
            }),

            // Structured reference table
            "references" => Build(sz, g =>
            {
                Rect(g, 4, 5, 24, 22, 2.5, fg, s);
                Line(g, 4, 11.5, 28, 11.5, fg, s);
                Line(g, 4, 19, 28, 19, fg, s * 0.85);
                Line(g, 13, 11.5, 13, 27, fg, s * 0.85);
                Line(g, 16.5, 15.2, 24, 15.2, accent, s);
                Line(g, 16.5, 23, 22.5, 23, green, s);
            }),

            // Stacked floor planes
            "floors" => Build(sz, g =>
            {
                Path(g, "M16,4.5 L28,10.5 L16,16.5 L4,10.5 Z", accent, s);
                Path(g, "M4.5,16.5 L16,22.2 L27.5,16.5", fg, s);
                Path(g, "M4.5,22 L16,27.5 L27.5,22", fg, s);
            }),

            // L-shaped zone boundary polygon with corner nodes
            "zones" => Build(sz, g =>
            {
                Path(g, "M5,5.5 L27,5.5 L27,17.5 L17.5,17.5 L17.5,26.5 L5,26.5 Z", accent, s);
                Line(g, 9, 10.5, 14, 10.5, fg, s * 0.9);
                Line(g, 9, 14.5, 12.5, 14.5, fg, s * 0.9);
            }),

            // Manual DALI address: centered orange circle tag + crisp '+' badge
            "manual" => Build(sz, g =>
            {
                Circle(g, 13.5, 14.5, 8.8, orange, s);
                Line(g, 13.5, 10.5, 13.5, 18.5, orange, s * 0.9);
                Line(g, 11.5, 12.2, 13.5, 10.5, orange, s * 0.9);
                Line(g, 23.5, 18.5, 23.5, 27.5, accent, s);
                Line(g, 19, 23, 28, 23, accent, s);
            }),

            // PB4 rounded square switch with 4 quadrants
            "pb4" => Build(sz, g =>
            {
                Rect(g, 4.5, 4.5, 23, 23, 4.5, fg, s);
                Line(g, 16, 9, 16, 23, accent, s * 0.9);
                Line(g, 9, 16, 23, 16, accent, s * 0.9);
            }),

            // Sensor coverage: properly centered concentric detection rings
            "sensor" => Build(sz, g =>
            {
                Circle(g, 16, 16, 11.2, muted, s * 0.85);
                Circle(g, 16, 16, 6.6, accent, s * 0.95);
                Circle(g, 16, 16, 2.4, null, 0, fillHex: accent);
            }),

            // Coverage visibility ON / OFF (eye)
            "eye" => Build(sz, g =>
            {
                Path(g, "M3.5,16 C7,9.5 11.5,7.5 16,7.5 C20.5,7.5 25,9.5 28.5,16 C25,22.5 20.5,24.5 16,24.5 C11.5,24.5 7,22.5 3.5,16 Z", fg, s);
                Circle(g, 16, 16, 3.8, accent, s);
            }),
            "eye-off" => Build(sz, g =>
            {
                Path(g, "M4,16 C7.5,10 11.8,8 16,8 C20.2,8 24.5,10 28,16 C24.5,22 20.2,24 16,24 C11.8,24 7.5,22 4,16 Z", muted, s * 0.9);
                Line(g, 5, 27, 27, 5, orange, s);
            }),

            // Update / refresh labels (circular arrows around small tag dot)
            "refresh" => Build(sz, g =>
            {
                Path(g, "M25.5,12.5 A10,10 0 0,0 7.2,11", accent, s);
                Path(g, "M26,7.5 L25.8,13 L20.4,12.8", accent, s);
                Path(g, "M6.5,19.5 A10,10 0 0,0 24.8,21", orange, s);
                Path(g, "M6,24.5 L6.2,19 L11.6,19.2", orange, s);
                Circle(g, 16, 16, 2.2, null, 0, fillHex: fg);
            }),

            // Excel sheet
            "excel" => Build(sz, g =>
            {
                Rect(g, 5, 4.5, 22, 23, 2.5, green, s);
                Line(g, 11.5, 11, 20.5, 21, green, s * 1.05);
                Line(g, 20.5, 11, 11.5, 21, green, s * 1.05);
            }),

            // Export .llp file
            "llp" => Build(sz, g =>
            {
                Path(g, "M7,4.5 L19,4.5 L25,10.5 L25,27.5 L7,27.5 Z", fg, s);
                Path(g, "M19,4.5 L19,10.5 L25,10.5", fg, s * 0.9);
                Line(g, 16, 22.5, 16, 14, red, s);
                Path(g, "M12.2,17.8 L16,14 L19.8,17.8", red, s);
            }),

            // Wiring schematic (gateway + 2 DALI lines)
            "wiring" => Build(sz, g =>
            {
                Rect(g, 4, 5.5, 10.5, 21, 1.5, fg, s);
                Line(g, 14.5, 12, 23.5, 12, accent, s);
                Line(g, 14.5, 20, 23.5, 20, accent, s);
                Circle(g, 26, 12, 2.2, fg, s * 0.9);
                Circle(g, 26, 20, 2.2, fg, s * 0.9);
            }),

            // AutoLock
            "lock" => Build(sz, g =>
            {
                Path(g, "M10.5,14 L10.5,10.5 A5.5,5.5 0 0,1 21.5,10.5 L21.5,14", fg, s);
                Rect(g, 7, 14, 18, 13, 2.2, orange, s);
            }),
            "unlock" => Build(sz, g =>
            {
                Path(g, "M10.5,14 L10.5,10.5 A5.5,5.5 0 0,1 20.5,7.4", fg, s);
                Rect(g, 7, 14, 18, 13, 2.2, fg, s);
            }),

            // Coming soon clock
            _ => Build(sz, g =>
            {
                Circle(g, 16, 16, 10.5, muted, s);
                Path(g, "M16,10.5 L16,16.5 L20.5,19", muted, s);
            })
        };
    }

    private static SolidColorBrush Brush(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    private static Pen MakePen(string hex, double stroke)
    {
        var p = new Pen(Brush(hex), stroke)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }

    private static void Line(DrawingGroup g, double x1, double y1, double x2, double y2, string hex, double stroke) =>
        g.Children.Add(new GeometryDrawing(null, MakePen(hex, stroke), new LineGeometry(new Point(x1, y1), new Point(x2, y2))));

    private static void Rect(DrawingGroup g, double x, double y, double w, double h, double r, string hex, double stroke) =>
        g.Children.Add(new GeometryDrawing(null, MakePen(hex, stroke), new RectangleGeometry(new Rect(x, y, w, h), r, r)));

    private static void Circle(DrawingGroup g, double cx, double cy, double r, string? strokeHex, double stroke, string? fillHex = null) =>
        g.Children.Add(new GeometryDrawing(fillHex != null ? Brush(fillHex) : null, strokeHex != null ? MakePen(strokeHex, stroke) : null, new EllipseGeometry(new Point(cx, cy), r, r)));

    private static void Path(DrawingGroup g, string data, string hex, double stroke) =>
        g.Children.Add(new GeometryDrawing(null, MakePen(hex, stroke), Geometry.Parse(data)));

    private static ImageSource Build(int size, Action<DrawingGroup> draw)
    {
        var grp = new DrawingGroup
        {
            ClipGeometry = new RectangleGeometry(new Rect(0, 0, 32, 32))
        };
        grp.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 32, 32))));
        draw(grp);
        double k = size / 32.0;
        grp.Transform = new ScaleTransform(k, k);
        grp.Freeze();
        var img = new DrawingImage(grp);
        img.Freeze();
        return img;
    }
}
