using System.Globalization;
using System.Text;

namespace TXToolkit.Core;

public enum SchematicColor
{
    White = 7
}

public sealed record SchematicPolyline(IReadOnlyList<Pt2> Points, double Width, string Linetype, short AciColor, bool Closed);
public sealed record SchematicCircle(Pt2 Center, double Radius, short AciColor);
public sealed record SchematicText(Pt2 Position, string Value, double Height, short AciColor);

public sealed class SchematicModel
{
    public List<SchematicPolyline> Polylines { get; } = new();
    public List<SchematicCircle> Circles { get; } = new();
    public List<SchematicText> Texts { get; } = new();
    public double MinX { get; set; } = double.PositiveInfinity;
    public double MinY { get; set; } = double.PositiveInfinity;
    public double MaxX { get; set; } = double.NegativeInfinity;
    public double MaxY { get; set; } = double.NegativeInfinity;

    public void Grow(double x, double y)
    {
        if (x < MinX) MinX = x;
        if (y < MinY) MinY = y;
        if (x > MaxX) MaxX = x;
        if (y > MaxY) MaxY = y;
    }

    public void AddPolyline(IReadOnlyList<Pt2> pts, double width, string linetype = "Continuous", short aci = 7, bool closed = false)
    {
        var clean = new List<Pt2>();
        foreach (var p in pts)
            if (clean.Count == 0 || clean[^1].X != p.X || clean[^1].Y != p.Y) clean.Add(p);
        if (closed && clean.Count > 1 && clean[0] == clean[^1]) clean.RemoveAt(clean.Count - 1);
        if (clean.Count < 2) return;
        Polylines.Add(new SchematicPolyline(clean, width, linetype, aci, closed));
        foreach (var p in clean) { Grow(p.X - width * 0.5, p.Y - width * 0.5); Grow(p.X + width * 0.5, p.Y + width * 0.5); }
    }

    public void AddRect(double x0, double y0, double x1, double y1, double width, string linetype = "Continuous", short aci = 7) =>
        AddPolyline(new[] { new Pt2(x0, y0), new Pt2(x1, y0), new Pt2(x1, y1), new Pt2(x0, y1) }, width, linetype, aci, true);

    public void AddText(double x, double y, string value, double height = 2.5, short aci = 7)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        Texts.Add(new SchematicText(new Pt2(x, y), value.Trim(), height, aci));
        Grow(x, y);
        Grow(x + value.Length * height * 0.62, y + height);
    }

    public void AddCircle(double x, double y, double radius = 0.95, short aci = 7)
    {
        Circles.Add(new SchematicCircle(new Pt2(x, y), radius, aci));
        Grow(x - radius, y - radius);
        Grow(x + radius, y + radius);
    }
}

public static class WiringSchematicBuilder
{
    public const string SingleLayer = "Lighting controls - TRILUX";
    public const string Cat6Linetype = "CAT6_DASHED";
    public const string TextStyle = "ARIAL";

    // AI:mirrors tP() in TX Toolkit.html; all entities go on single layer "Lighting controls - TRILUX" with explicit ACI 7 + linetype
    public static SchematicModel Build(ProjectState state, PlanResult plan)
    {
        if (state.Settings.System != ControlSystem.Premium)
            throw new InvalidOperationException("Wiring schematic export is available for LiveLink Premium only.");

        var m = new SchematicModel();
        var circuitMap = plan.Circuits.ToDictionary(c => c.Id);

        m.AddText(0, 0, "LiveLink Premium Wiring Schematic", 6.5);
        m.AddPolyline(new[] { new Pt2(0, -12), new Pt2(23, -12) }, 0.2, Cat6Linetype);
        m.AddText(29, -13, "CAT6, max 100m, termination by others", 2.8);
        m.AddPolyline(new[] { new Pt2(0, -21), new Pt2(23, -21) }, 0.25);
        m.AddText(29, -22, "DALI: 1.5mm\u00B2 2 core, max 300m", 2.8);

        double y = -40;
        if (!plan.Valid)
        {
            m.AddText(0, -32, "DRAFT - NOT FOR INSTALLATION. Capacity or circuit limit exceeded.", 2.8);
            y -= 12;
        }
        if (state.Settings.Reserve > 0)
        {
            var parts = new List<string>();
            if (state.Settings.ReserveAddresses) parts.Add("addresses");
            if (state.Settings.ReserveCurrent) parts.Add("mA");
            if (parts.Count > 0)
            {
                m.AddText(0, y + 4, $"Design reserve: {state.Settings.Reserve}% on {string.Join(" and ", parts)}.", 2.5);
                y -= 9;
            }
        }

        var prevOutBySys = new Dictionary<string, Pt2>();
        bool multiBldg = state.Buildings.Count > 1;

        foreach (var u in plan.Units)
        {
            bool isBox = u.Kind is "server" or "extension";
            var locLines = Wrap(u.Location, 55);
            double s = y - 24 - (locLines.Count - 1) * 3.6;
            double srvTop = s - 2;
            double gwStart = u.Kind == "server" ? srvTop - 24 : s - 8;
            double bottom = gwStart - (u.Gateways.Count - 1) * 58 - 57;
            var lanIn = isBox ? new Pt2(0, gwStart + 2) : new Pt2(16, gwStart - 22);
            var lanOut = isBox ? new Pt2(0, bottom + 7) : new Pt2(16, gwStart - 37);

            if (isBox) m.AddRect(0, y, 104, bottom, 0.85);
            m.AddText(6, y - 7, u.DisplayName, 3.7);
            m.AddText(6, y - 13, $"TOC {u.Toc}", 2.6);
            for (int li = 0; li < locLines.Count; li++)
                m.AddText(6, y - 19 - li * 3.6, locLines[li], 2.4);

            if (prevOutBySys.TryGetValue(u.SystemId, out var prev))
                m.AddPolyline(new[] { prev, new Pt2(-14, prev.Y), new Pt2(-14, lanIn.Y), lanIn }, 0.2, Cat6Linetype);

            Pt2? chain = null;
            if (u.Kind == "server")
            {
                m.AddRect(16, srvTop, 92, srvTop - 15, 0.55);
                m.AddText(21, srvTop - 6, "LiveLink Premium server", 3.0);
                m.AddText(21, srvTop - 11.5, "System controller | up to 2,500 addresses", 2.2);
                chain = new Pt2(16, srvTop - 11);
            }
            else if (isBox)
            {
                chain = lanIn;
                m.AddText(2, lanIn.Y + 2, "LAN IN", 1.9);
            }

            for (int gi = 0; gi < u.Gateways.Count; gi++)
            {
                var gw = u.Gateways[gi];
                double top = gwStart - gi * 58;
                var gIn = new Pt2(16, top - 22);
                var gOut = new Pt2(16, top - 37);
                m.AddRect(16, top, 92, top - 44, 0.50);
                m.AddText(21, top - 8, $"Gateway {gw.Number}", 3.5);
                m.AddText(21, top - 15, $"TOC {Catalog.TocGateway}", 2.4);
                m.AddText(21, top - 33, "2 x 200 mA", 2.5);
                if (u.ExtraGateways > 0 && gi >= u.IncludedGateways)
                    m.AddText(21, top - 39, "Additional gateway", 1.9);

                if (chain.HasValue)
                    m.AddPolyline(new[] { chain.Value, new Pt2(8, chain.Value.Y), new Pt2(8, gIn.Y), gIn }, 0.2, Cat6Linetype);
                chain = gOut;

                for (int ci = 0; ci < gw.Circuits.Count; ci++)
                {
                    double cy = top - (ci == 0 ? 13 : 33);
                    m.AddText(83, cy - 1, $"G{ci + 1}", 2.4);
                    var cid = gw.Circuits[ci];
                    if (cid == null || !circuitMap.TryGetValue(cid, out var c))
                    {
                        m.AddPolyline(new[] { new Pt2(92, cy), new Pt2(119, cy) }, 0.25);
                        m.AddText(123, cy - 1, "spare", 2.5);
                        continue;
                    }
                    m.AddPolyline(new[] { new Pt2(92, cy), new Pt2(151, cy) }, 0.25);
                    m.AddCircle(152, cy, 1.0);
                    var locStr = string.Join(" / ", new[] { multiBldg ? c.BuildingName : "", c.FloorName, c.AreaName }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    var wrapped = Wrap($"{c.Name} | {locStr}", 112);
                    for (int wi = 0; wi < wrapped.Count; wi++)
                        m.AddText(158, cy + 3 + (wrapped.Count - wi - 1) * 3.4, wrapped[wi], 2.65);
                    int sensors = c.Controls - c.Pb4;
                    m.AddText(158, cy - 4.5, $"{c.Gear} gear ({c.Luminaires} L, {c.Emergency} E) | {sensors} sensors | {c.Pb4} PB4 | {c.CurrentMa}/{c.MaxCurrentMa} mA", 2.45);
                }
            }

            if (isBox && chain.HasValue)
            {
                m.AddPolyline(new[] { chain.Value, new Pt2(8, chain.Value.Y), new Pt2(8, lanOut.Y), lanOut }, 0.2, Cat6Linetype);
                m.AddText(2, lanOut.Y + 2, "LAN OUT", 1.9);
            }
            prevOutBySys[u.SystemId] = lanOut;
            y = bottom - 22;
        }

        m.AddText(0, y + 7, "Loads use supplied planning currents. Verify product peak and surge requirements before installation.", 2.4);
        return m;
    }

    public static string ToDxf(SchematicModel m)
    {
        bool hasBounds = double.IsFinite(m.MinX);
        double pad = 12;
        double minX = (hasBounds ? m.MinX : 0) - pad;
        double minY = (hasBounds ? m.MinY : 0) - pad;
        double maxX = (hasBounds ? m.MaxX : 100) + pad;
        double maxY = (hasBounds ? m.MaxY : 100) + pad;
        double cx = (minX + maxX) * 0.5, cy = (minY + maxY) * 0.5;
        double aspect = 1.8;
        double vh = Math.Max(maxY - minY, (maxX - minX) / aspect) * 1.04;
        const double ho = 420, lo = 297, qs = 10;
        double vpW = ho - 2 * qs, vpH = lo - 2 * qs - 4;
        double vpCx = ho * 0.5, vpCy = qs + 4 + vpH * 0.5;
        double psVh = Math.Max(maxY - minY, (maxX - minX) * vpH / vpW) * 1.02;

        int nextHandle = 1;
        string H() => (nextHandle++).ToString("X");
        static string R(double v)
        {
            double r = Math.Round(v * 10000.0) / 10000.0;
            if (Math.Abs(r) < 1e-12) return "0";
            return r.ToString("0.####", CultureInfo.InvariantCulture);
        }

        var body = new List<string>();
        void P(int code, string val) { body.Add(code.ToString(CultureInfo.InvariantCulture)); body.Add(val); }
        void Table(string name, string h, int count) { P(0, "TABLE"); P(2, name); P(5, h); P(330, "0"); P(100, "AcDbSymbolTable"); P(70, count.ToString()); }
        void Rec(string kind, string owner, string cls, int hCode = 5) { P(0, kind); P(hCode, H()); P(330, owner); P(100, "AcDbSymbolTableRecord"); P(100, cls); }

        string hVport = H(), hLtype = H(), hLayer = H(), hStyle = H(), hView = H(), hUcs = H(), hApp = H(), hDim = H(), hBlk = H();
        string hMs = H(), hPs = H(), hRoot = H(), hGrp = H(), hLay = H(), hPlot = H(), hPlace = H(), hLM = H(), hLA = H(), hVp1 = H(), hVp2 = H();

        P(0, "SECTION"); P(2, "CLASSES"); P(0, "ENDSEC");
        P(0, "SECTION"); P(2, "TABLES");

        Table("VPORT", hVport, 1);
        Rec("VPORT", hVport, "AcDbViewportTableRecord");
        P(2, "*ACTIVE"); P(70, "0"); P(10, "0"); P(20, "0"); P(11, "1"); P(21, "1");
        P(12, R(cx)); P(22, R(cy)); P(13, "0"); P(23, "0"); P(14, "10"); P(24, "10");
        P(15, "10"); P(25, "10"); P(16, "0"); P(26, "0"); P(36, "1"); P(17, "0"); P(27, "0"); P(37, "0");
        P(40, R(vh)); P(41, R(aspect)); P(42, "50"); P(43, "0"); P(44, "0"); P(50, "0"); P(51, "0");
        P(71, "0"); P(72, "100"); P(73, "1"); P(74, "3"); P(75, "0"); P(76, "0"); P(77, "0"); P(78, "0");
        P(0, "ENDTAB");

        Table("LTYPE", hLtype, 4);
        foreach (var lt in new[] { "ByBlock", "ByLayer", "Continuous" })
        {
            Rec("LTYPE", hLtype, "AcDbLinetypeTableRecord");
            P(2, lt); P(70, "0"); P(3, lt == "Continuous" ? "Solid line" : ""); P(72, "65"); P(73, "0"); P(40, "0");
        }
        Rec("LTYPE", hLtype, "AcDbLinetypeTableRecord");
        P(2, Cat6Linetype); P(70, "0"); P(3, "CAT6 dashed"); P(72, "65"); P(73, "2"); P(40, "5"); P(49, "3"); P(74, "0"); P(49, "-2"); P(74, "0");
        P(0, "ENDTAB");

        Table("LAYER", hLayer, 2);
        foreach (var ln in new[] { "0", SingleLayer })
        {
            Rec("LAYER", hLayer, "AcDbLayerTableRecord");
            P(2, ln); P(70, "0"); P(62, "7"); P(6, "Continuous"); P(370, "-3"); P(390, hPlace);
        }
        P(0, "ENDTAB");

        Table("STYLE", hStyle, 2);
        foreach (var st in new[] { "Standard", TextStyle })
        {
            Rec("STYLE", hStyle, "AcDbTextStyleTableRecord");
            P(2, st); P(70, "0"); P(40, "0"); P(41, "1"); P(50, "0"); P(71, "0"); P(42, "2.5"); P(3, "arial.ttf"); P(4, "");
        }
        P(0, "ENDTAB");

        Table("VIEW", hView, 0); P(0, "ENDTAB");
        Table("UCS", hUcs, 0); P(0, "ENDTAB");
        Table("APPID", hApp, 1); Rec("APPID", hApp, "AcDbRegAppTableRecord"); P(2, "ACAD"); P(70, "0"); P(0, "ENDTAB");
        Table("DIMSTYLE", hDim, 1); P(100, "AcDbDimStyleTable"); P(71, "0");
        Rec("DIMSTYLE", hDim, "AcDbDimStyleTableRecord", 105); P(2, "Standard"); P(70, "0"); P(0, "ENDTAB");

        Table("BLOCK_RECORD", hBlk, 2);
        foreach (var (bh, bn, bl) in new[] { (hMs, "*Model_Space", hLM), (hPs, "*Paper_Space", hLA) })
        {
            P(0, "BLOCK_RECORD"); P(5, bh); P(330, hBlk); P(100, "AcDbSymbolTableRecord"); P(100, "AcDbBlockTableRecord"); P(2, bn); P(340, bl);
        }
        P(0, "ENDTAB"); P(0, "ENDSEC");

        P(0, "SECTION"); P(2, "BLOCKS");
        foreach (var (bh, bn, isPs) in new[] { (hMs, "*Model_Space", false), (hPs, "*Paper_Space", true) })
        {
            P(0, "BLOCK"); P(5, H()); P(330, bh); P(100, "AcDbEntity"); if (isPs) P(67, "1"); P(8, "0");
            P(100, "AcDbBlockBegin"); P(2, bn); P(70, "0"); P(10, "0"); P(20, "0"); P(30, "0"); P(3, bn); P(1, "");
            P(0, "ENDBLK"); P(5, H()); P(330, bh); P(100, "AcDbEntity"); if (isPs) P(67, "1"); P(8, "0"); P(100, "AcDbBlockEnd");
        }
        P(0, "ENDSEC");

        P(0, "SECTION"); P(2, "ENTITIES");
        foreach (var pl in m.Polylines)
        {
            int flags = (pl.Closed ? 1 : 0) + (pl.Linetype == Cat6Linetype ? 128 : 0);
            P(0, "LWPOLYLINE"); P(5, H()); P(330, hMs); P(100, "AcDbEntity"); P(8, SingleLayer);
            P(6, pl.Linetype); P(62, pl.AciColor.ToString());
            P(100, "AcDbPolyline"); P(90, pl.Points.Count.ToString()); P(70, flags.ToString()); P(43, R(pl.Width));
            foreach (var pt in pl.Points) { P(10, R(pt.X)); P(20, R(pt.Y)); }
        }
        foreach (var ci in m.Circles)
        {
            P(0, "CIRCLE"); P(5, H()); P(330, hMs); P(100, "AcDbEntity"); P(8, SingleLayer); P(62, ci.AciColor.ToString());
            P(100, "AcDbCircle"); P(10, R(ci.Center.X)); P(20, R(ci.Center.Y)); P(30, "0"); P(40, R(ci.Radius));
        }
        foreach (var tx in m.Texts)
        {
            var esc = EscapeDxfText(tx.Value);
            if (string.IsNullOrEmpty(esc)) continue;
            P(0, "TEXT"); P(5, H()); P(330, hMs); P(100, "AcDbEntity"); P(8, SingleLayer); P(62, tx.AciColor.ToString());
            P(100, "AcDbText"); P(10, R(tx.Position.X)); P(20, R(tx.Position.Y)); P(30, "0"); P(40, R(tx.Height));
            P(1, esc); P(7, TextStyle); P(100, "AcDbText");
        }

        void AddVp(string vhnd, int id, double x, double y, double w, double h, double vx, double vy, double vheight)
        {
            P(0, "VIEWPORT"); P(5, vhnd); P(330, hPs); P(100, "AcDbEntity"); P(67, "1"); P(8, SingleLayer); P(100, "AcDbViewport");
            P(10, R(x)); P(20, R(y)); P(30, "0"); P(40, R(w)); P(41, R(h)); P(68, id.ToString()); P(69, id.ToString());
            P(12, R(vx)); P(22, R(vy)); P(13, "0"); P(23, "0"); P(14, "10"); P(24, "10"); P(15, "10"); P(25, "10");
            P(16, "0"); P(26, "0"); P(36, "1"); P(17, "0"); P(27, "0"); P(37, "0"); P(42, "50"); P(43, "0"); P(44, "0");
            P(45, R(vheight)); P(50, "0"); P(51, "0"); P(72, "1000"); P(90, "32864"); P(1, ""); P(281, "0");
            P(71, "1"); P(74, "0"); P(110, "0"); P(120, "0"); P(130, "0"); P(111, "1"); P(121, "0"); P(131, "0");
            P(112, "0"); P(122, "1"); P(132, "0"); P(79, "0"); P(146, "0");
        }
        AddVp(hVp1, 1, ho / 2, lo / 2, ho * 1.1, lo * 1.1, ho / 2, lo / 2, lo * 1.1);
        AddVp(hVp2, 2, vpCx, vpCy, vpW, vpH, cx, cy, psVh);
        P(0, "LWPOLYLINE"); P(5, H()); P(330, hPs); P(100, "AcDbEntity"); P(67, "1"); P(8, SingleLayer); P(62, "7");
        P(100, "AcDbPolyline"); P(90, "4"); P(70, "1"); P(43, "0");
        P(10, R(qs)); P(20, R(qs)); P(10, R(ho - qs)); P(20, R(qs)); P(10, R(ho - qs)); P(20, R(lo - qs)); P(10, R(qs)); P(20, R(lo - qs));
        P(0, "ENDSEC");

        P(0, "SECTION"); P(2, "OBJECTS");
        P(0, "DICTIONARY"); P(5, hRoot); P(330, "0"); P(100, "AcDbDictionary"); P(281, "1");
        P(3, "ACAD_GROUP"); P(350, hGrp); P(3, "ACAD_LAYOUT"); P(350, hLay); P(3, "ACAD_PLOTSTYLENAME"); P(350, hPlot);
        P(0, "DICTIONARY"); P(5, hGrp); P(330, hRoot); P(100, "AcDbDictionary"); P(281, "1");
        P(0, "DICTIONARY"); P(5, hLay); P(330, hRoot); P(100, "AcDbDictionary"); P(281, "1");
        P(3, "Model"); P(350, hLM); P(3, "A3"); P(350, hLA);
        P(0, "ACDBDICTIONARYWDFLT"); P(5, hPlot); P(330, hRoot); P(100, "AcDbDictionary"); P(281, "1");
        P(3, "Normal"); P(350, hPlace); P(100, "AcDbDictionaryWithDefault"); P(340, hPlace);
        P(0, "ACDBPLACEHOLDER"); P(5, hPlace); P(330, hPlot);
        void AddLayout(string lh, string name, int tab, string rec, string vp, bool isPs, double e0, double e1, double e2, double e3)
        {
            P(0, "LAYOUT"); P(5, lh); P(330, hLay); P(100, "AcDbPlotSettings"); P(1, ""); P(2, "none_device");
            P(4, "ISO_full_bleed_A3_(420.00_x_297.00_MM)"); P(6, "");
            for (int c = 40; c <= 43; c++) P(c, "0");
            P(44, R(ho)); P(45, R(lo)); for (int c = 46; c <= 49; c++) P(c, "0");
            P(140, "0"); P(141, "0"); P(142, "1"); P(143, "1"); P(70, isPs ? "640" : "1712"); P(72, "1"); P(73, "0");
            P(74, isPs ? "5" : "0"); P(7, ""); P(75, isPs ? "16" : "0"); P(147, "1"); P(148, "0"); P(149, "0");
            P(100, "AcDbLayout"); P(1, name); P(70, "1"); P(71, tab.ToString()); P(10, "0"); P(20, "0");
            P(11, R(ho)); P(21, R(lo)); P(12, "0"); P(22, "0"); P(32, "0");
            P(14, R(e0)); P(24, R(e1)); P(34, "0"); P(15, R(e2)); P(25, R(e3)); P(35, "0");
            P(146, "0"); P(13, "0"); P(23, "0"); P(33, "0"); P(16, "1"); P(26, "0"); P(36, "0");
            P(17, "0"); P(27, "1"); P(37, "0"); P(76, "0"); P(330, rec); P(331, vp);
        }
        AddLayout(hLM, "Model", 0, hMs, "0", false, minX, minY, maxX, maxY);
        AddLayout(hLA, "A3", 1, hPs, hVp1, true, 0, 0, ho, lo);
        P(0, "ENDSEC"); P(0, "EOF");

        var hdr = new List<string> { "0", "SECTION", "2", "HEADER" };
        void Var(string v, params (int C, string V)[] items) { hdr.Add("9"); hdr.Add(v); foreach (var (c, val) in items) { hdr.Add(c.ToString()); hdr.Add(val); } }
        Var("$ACADVER", (1, "AC1015"));
        Var("$DWGCODEPAGE", (3, "ANSI_1252"));
        Var("$INSBASE", (10, "0"), (20, "0"), (30, "0"));
        Var("$EXTMIN", (10, R(minX)), (20, R(minY)), (30, "0"));
        Var("$EXTMAX", (10, R(maxX)), (20, R(maxY)), (30, "0"));
        Var("$LIMMIN", (10, R(minX)), (20, R(minY)));
        Var("$LIMMAX", (10, R(maxX)), (20, R(maxY)));
        Var("$TILEMODE", (70, "1"));
        Var("$LTSCALE", (40, "1"));
        Var("$PSLTSCALE", (70, "1"));
        Var("$TEXTSTYLE", (7, TextStyle));
        Var("$CLAYER", (8, SingleLayer));
        Var("$MEASUREMENT", (70, "1"));
        Var("$INSUNITS", (70, "4"));
        Var("$PEXTMIN", (10, "0"), (20, "0"), (30, "0"));
        Var("$PEXTMAX", (10, R(ho)), (20, R(lo)), (30, "0"));
        Var("$PLIMMIN", (10, "0"), (20, "0"));
        Var("$PLIMMAX", (10, R(ho)), (20, R(lo)));
        Var("$HANDSEED", (5, (nextHandle + 16).ToString("X")));
        hdr.Add("0"); hdr.Add("ENDSEC");

        hdr.AddRange(body);
        return string.Join("\r\n", hdr) + "\r\n";
    }

    public static string EscapeDxfText(string input)
    {
        var sb = new StringBuilder();
        foreach (var rune in input.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            int cp = rune.Value;
            if (cp < 32 || cp == 127) sb.Append(' ');
            else if (cp == '\\') sb.Append('/');
            else if (cp < 127) sb.Append((char)cp);
            else if (cp <= 0xFFFF) sb.Append($"\\U+{cp:X4}");
            else sb.Append('?');
        }
        var s = sb.ToString().Replace("%%", "% %");
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (s.Length > 240) s = s[..240];
        return System.Text.RegularExpressions.Regex.Replace(s, @"\\U?\+?[0-9A-F]{0,3}$", "").Trim();
    }

    private static List<string> Wrap(string text, int maxLen)
    {
        var lines = new List<string>();
        var rem = System.Text.RegularExpressions.Regex.Replace(text, @"[\r\n\t]+", " ");
        while (rem.Length > maxLen)
        {
            int sp = rem.LastIndexOf(' ', maxLen);
            int cut = sp >= maxLen / 2 ? sp : maxLen;
            lines.Add(rem[..cut]);
            rem = rem[cut..].TrimStart();
        }
        if (rem.Length > 0) lines.Add(rem);
        return lines.Count > 0 ? lines : new List<string> { "" };
    }
}
