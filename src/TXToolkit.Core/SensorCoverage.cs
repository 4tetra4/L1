using System.Globalization;

namespace TXToolkit.Core;

public sealed record CoverageAxis(double LongM, double ShortM);
public sealed record CoverageResult(CoverageAxis Tangential, CoverageAxis? Radial, double ClampedHeightM, bool WasClamped);

public static class SensorCoverage
{
    // AI:mirrors aM(sensor, height) in TX Toolkit.html
    public static CoverageResult? Compute(CoverageProfile profile, double mountingHeightM)
    {
        if (mountingHeightM <= 0 || profile.Points.Length == 0) return null;
        double clamped = Math.Clamp(mountingHeightM, profile.MinHeightM, profile.MaxHeightM);
        bool wasClamped = Math.Abs(clamped - mountingHeightM) > 1e-6;
        var pts = profile.Points.OrderBy(p => p.HeightM).ToArray();
        bool symmetric = profile.Shape is CoverageShape.Round or CoverageShape.Square;

        CoverageAxis? MakeAxis(double? a, double? w)
        {
            if (a is null) return null;
            if (symmetric) return new CoverageAxis(a.Value, a.Value);
            double b = w ?? a.Value;
            return new CoverageAxis(Math.Max(a.Value, b), Math.Min(a.Value, b));
        }

        if (profile.Estimated || pts.Length == 1)
        {
            var c = pts[0];
            double scale = profile.Estimated ? Math.Min(clamped / c.HeightM, c.HeightM / clamped) : 1.0;
            var tan = MakeAxis(c.TangentialM * scale, c.WidthM);
            if (tan is null) return null;
            var rad = MakeAxis(c.RadialM is null ? null : c.RadialM * scale, c.RadialWidthM);
            return new CoverageResult(tan, rad, clamped, wasClamped);
        }

        int idx = Array.FindIndex(pts, p => p.HeightM >= clamped);
        if (idx < 0) idx = pts.Length - 1;
        if (idx == 0) idx = 1;
        var lo = pts[idx - 1];
        var hi = pts[idx];
        double t = (hi.HeightM - lo.HeightM) > 1e-9 ? (clamped - lo.HeightM) / (hi.HeightM - lo.HeightM) : 0.0;
        static double? Lerp(double? a, double? b, double f) => a is null || b is null ? null : a.Value + f * (b.Value - a.Value);

        var tAxis = MakeAxis(Lerp(lo.TangentialM, hi.TangentialM, t), Lerp(lo.WidthM, hi.WidthM, t));
        if (tAxis is null) return null;
        var rAxis = MakeAxis(Lerp(lo.RadialM, hi.RadialM, t), Lerp(lo.RadialWidthM, hi.RadialWidthM, t));
        return new CoverageResult(tAxis, rAxis, clamped, wasClamped);
    }

    public static string SanitizeBlockName(string raw)
    {
        var chars = raw.Select(c => "<>/\\\":;?*|,=`".Contains(c) ? ' ' : c).ToArray();
        var s = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 180 ? s[..180] : s;
    }

    public static string FormatHeightBlockTag(double heightM) =>
        (Math.Round(heightM * 100.0) / 100.0).ToString("0.##", CultureInfo.InvariantCulture);

    public static string FormatHeightLabel(double heightM) =>
        heightM.ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + "m";

    public static string BuildBlockName(CoverageProfile profile, double mountingHeightM)
    {
        string mh = mountingHeightM > 0 ? $" @{FormatHeightBlockTag(mountingHeightM)}m mh" : "";
        return SanitizeBlockName($"TRILUX - PIR{mh} - {profile.DisplayName}");
    }

    public static string DescribeCoverage(CoverageProfile profile, double mountingHeightM)
    {
        var cov = Compute(profile, mountingHeightM);
        if (cov is null) return "Invalid mounting height";
        string Fmt(CoverageAxis a) => profile.Shape switch
        {
            CoverageShape.Round => $"Ø {a.LongM:0.#} m",
            CoverageShape.Square => $"{a.LongM:0.#} × {a.LongM:0.#} m",
            _ => $"{a.LongM:0.#} × {a.ShortM:0.#} m"
        };
        string s = $"Tangential: {Fmt(cov.Tangential)}";
        if (cov.Radial is not null) s += $" | Radial: {Fmt(cov.Radial)}";
        if (cov.WasClamped) s += $" (clamped to {profile.MinHeightM:0.#}-{profile.MaxHeightM:0.#} m)";
        if (profile.Estimated) s += " [est.]";
        return s;
    }
}
