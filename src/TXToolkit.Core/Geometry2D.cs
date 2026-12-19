namespace TXToolkit.Core;

public readonly record struct Pt2(double X, double Y)
{
    public double DistTo(Pt2 o) => double.Hypot(X - o.X, Y - o.Y);
}

public readonly record struct BulgeVertex(double X, double Y, double Bulge = 0.0);

public readonly record struct BBox2(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public Pt2 Center => new((MinX + MaxX) * 0.5, (MinY + MaxY) * 0.5);
    public bool IsEmpty => MinX > MaxX || MinY > MaxY;
    public bool Contains(Pt2 p, double tol = 1e-3) =>
        p.X >= MinX - tol && p.X <= MaxX + tol && p.Y >= MinY - tol && p.Y <= MaxY + tol;
}

public static class Geometry2D
{
    public static readonly double QuarterTurnBulge = Math.Tan(Math.PI / 8.0);
    public const double RoundedCornerRatio = 0.1125;

    public static List<Pt2> TessellateClosedPolyline(IReadOnlyList<BulgeVertex> verts, int arcStepsPerQuarter = 8)
    {
        var pts = new List<Pt2>(verts.Count * 2);
        int n = verts.Count;
        if (n == 0) return pts;
        for (int i = 0; i < n; i++)
        {
            var a = verts[i];
            var b = verts[(i + 1) % n];
            pts.Add(new Pt2(a.X, a.Y));
            if (Math.Abs(a.Bulge) < 1e-6) continue;
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double chord = double.Hypot(dx, dy);
            if (chord < 1e-6) continue;
            double theta = 4.0 * Math.Atan(a.Bulge);
            double sinHalf = Math.Sin(Math.Abs(theta) * 0.5);
            if (sinHalf < 1e-9) continue;
            double r = chord / (2.0 * sinHalf);
            double h = r * Math.Cos(theta * 0.5);
            double mx = (a.X + b.X) * 0.5, my = (a.Y + b.Y) * 0.5;
            double nx = -dy / chord, ny = dx / chord;
            if (a.Bulge < 0) { nx = -nx; ny = -ny; }
            double cx = mx + nx * h, cy = my + ny * h;
            double startAng = Math.Atan2(a.Y - cy, a.X - cx);
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(theta) / (Math.PI * 0.5) * arcStepsPerQuarter));
            for (int s = 1; s < steps; s++)
            {
                double ang = startAng + theta * s / steps;
                pts.Add(new Pt2(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang)));
            }
        }
        return pts;
    }

    public static BBox2 GetBounds(IReadOnlyList<Pt2> pts)
    {
        if (pts.Count == 0) return new BBox2(0, 0, 0, 0);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }
        return new BBox2(minX, minY, maxX, maxY);
    }

    public static double PolygonArea(IReadOnlyList<Pt2> poly)
    {
        int n = poly.Count;
        if (n < 3) return 0;
        double sum = 0;
        for (int i = 0, j = n - 1; i < n; j = i++)
            sum += (poly[j].X + poly[i].X) * (poly[j].Y - poly[i].Y);
        return Math.Abs(sum) * 0.5;
    }

    public static Pt2 PolygonCentroid(IReadOnlyList<Pt2> poly)
    {
        int n = poly.Count;
        if (n == 0) return default;
        if (n < 3) return new Pt2(poly.Average(p => p.X), poly.Average(p => p.Y));
        double a = 0, cx = 0, cy = 0;
        for (int i = 0; i < n; i++)
        {
            var p0 = poly[i];
            var p1 = poly[(i + 1) % n];
            double cross = p0.X * p1.Y - p1.X * p0.Y;
            a += cross;
            cx += (p0.X + p1.X) * cross;
            cy += (p0.Y + p1.Y) * cross;
        }
        if (Math.Abs(a) < 1e-9) return GetBounds(poly).Center;
        return new Pt2(cx / (3.0 * a), cy / (3.0 * a));
    }

    public static bool PointInPolygon(Pt2 p, IReadOnlyList<Pt2> poly, double edgeTol = 1e-2)
    {
        int n = poly.Count;
        if (n < 3) return false;
        bool inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = poly[j];
            var b = poly[i];
            if (DistPointToSegment(p, a, b) <= edgeTol) return true;
            bool intersect = ((a.Y > p.Y) != (b.Y > p.Y)) &&
                             (p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X);
            if (intersect) inside = !inside;
        }
        return inside;
    }

    public static double DistPointToSegment(Pt2 p, Pt2 a, Pt2 b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        if (len2 < 1e-12) return p.DistTo(a);
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0.0, 1.0);
        return double.Hypot(p.X - (a.X + t * dx), p.Y - (a.Y + t * dy));
    }

    // AI:returns top-left interior point for concave L/C/H/triangle zone labels (scans top->bottom)
    public static Pt2 FindTopLeftInteriorPoint(IReadOnlyList<Pt2> poly, double insetX, double insetY)
    {
        var bb = GetBounds(poly);
        var ideal = new Pt2(bb.MinX + insetX, bb.MaxY - insetY);
        if (PointInPolygon(ideal, poly)) return ideal;

        int rows = 24;
        for (int r = 1; r < rows; r++)
        {
            double y = bb.MaxY - Math.Max(insetY, bb.Height * r / rows);
            var xs = new List<double>();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[j];
                var b = poly[i];
                if ((a.Y > y) != (b.Y > y))
                    xs.Add(a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            }
            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                double x0 = xs[k], x1 = xs[k + 1];
                if (x1 - x0 >= insetX * 1.5)
                    return new Pt2(x0 + insetX, y);
            }
        }
        return PolygonCentroid(poly);
    }

    public static List<BulgeVertex> BuildRoundedRect(Pt2 center, double width, double height, double cornerRadius)
    {
        double hw = width * 0.5, hh = height * 0.5;
        double r = Math.Clamp(cornerRadius, 0, Math.Min(hw, hh) * 0.99);
        double b = QuarterTurnBulge;
        if (r < 1e-6)
        {
            return new List<BulgeVertex>
            {
                new(center.X - hw, center.Y - hh),
                new(center.X + hw, center.Y - hh),
                new(center.X + hw, center.Y + hh),
                new(center.X - hw, center.Y + hh)
            };
        }
        return new List<BulgeVertex>
        {
            new(center.X - hw + r, center.Y - hh, 0),
            new(center.X + hw - r, center.Y - hh, b),
            new(center.X + hw, center.Y - hh + r, 0),
            new(center.X + hw, center.Y + hh - r, b),
            new(center.X + hw - r, center.Y + hh, 0),
            new(center.X - hw + r, center.Y + hh, b),
            new(center.X - hw, center.Y + hh - r, 0),
            new(center.X - hw, center.Y - hh + r, b)
        };
    }

    public static string? FindBestContainingFloor(IReadOnlyList<Pt2> boundaryPoly, IReadOnlyList<(string FloorId, BBox2 Bounds)> floors)
    {
        if (floors.Count == 0) return null;
        var centroid = PolygonCentroid(boundaryPoly);
        var hits = floors.Where(f => f.Bounds.Contains(centroid)).ToList();
        if (hits.Count == 1) return hits[0].FloorId;
        if (hits.Count > 1) return hits.OrderBy(f => f.Bounds.Width * f.Bounds.Height).First().FloorId;

        var bb = GetBounds(boundaryPoly);
        double bestOverlap = 0;
        string? bestId = null;
        foreach (var (fid, fb) in floors)
        {
            double ox = Math.Max(0, Math.Min(bb.MaxX, fb.MaxX) - Math.Max(bb.MinX, fb.MinX));
            double oy = Math.Max(0, Math.Min(bb.MaxY, fb.MaxY) - Math.Max(bb.MinY, fb.MinY));
            double area = ox * oy;
            if (area > bestOverlap) { bestOverlap = area; bestId = fid; }
        }
        if (bestId != null) return bestId;
        return floors.OrderBy(f => f.Bounds.Center.DistTo(centroid)).First().FloorId;
    }
}
