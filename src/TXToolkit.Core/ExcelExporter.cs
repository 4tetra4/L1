using System.Globalization;
using ClosedXML.Excel;

namespace TXToolkit.Core;

public static class ExcelExporter
{
    private static readonly XLColor ClrRed = XLColor.FromHtml("#E60022");
    private static readonly XLColor ClrInk = XLColor.FromHtml("#202020");
    private static readonly XLColor ClrMuted = XLColor.FromHtml("#7D7D7D");
    private static readonly XLColor ClrLine = XLColor.FromHtml("#E5E5E3");
    private static readonly XLColor ClrPale = XLColor.FromHtml("#F7F7F5");
    private static readonly XLColor ClrWhite = XLColor.White;
    private static readonly XLColor ClrWarnBg = XLColor.FromHtml("#FFF3E6");
    private static readonly XLColor ClrWarnFg = XLColor.FromHtml("#AD521A");
    private static readonly XLColor ClrSafe = XLColor.FromHtml("#28A173");
    private static readonly XLColor ClrNear = XLColor.FromHtml("#EDA230");
    private static readonly XLColor ClrFull = XLColor.FromHtml("#E54A4A");

    public static string SuggestedFileName(ProjectState state, string suffix, string ext)
    {
        var baseName = string.IsNullOrWhiteSpace(state.Name) ? "LiveLink" : state.Name.Trim();
        var clean = new string(baseName.Where(c => c >= 32 && !"\\/:*?\"<>|".Contains(c)).ToArray()).Trim();
        if (string.IsNullOrEmpty(clean)) clean = "LiveLink";
        return $"{clean} - {suffix} - {DateTime.Now:yyyy-MM-dd}.{ext}";
    }

    // AI:mirrors GO() in TX Toolkit.html (single worksheet, 5 sections, Arial, rich-text pills, dataBars, hyperlinks)
    public static byte[] ExportBytes(ProjectState state, PlanResult plan)
    {
        using var wb = new XLWorkbook();
        wb.Properties.Title = "LiveLink Planner";
        wb.Properties.Subject = "DALI device schedule, bill of materials and circuit allocation";
        wb.Properties.Author = "TX Toolkit";
        wb.Properties.Created = DateTime.Now;

        var ws = wb.Worksheets.Add("LiveLink Planner");
        ws.ShowGridLines = false;
        ws.RowHeight = 23;
        ws.SheetView.FreezeRows(4);
        ws.PageSetup.PaperSize = XLPaperSize.A3Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PagesWide = 1;
        ws.PageSetup.PagesTall = 0;
        ws.PageSetup.Margins.SetLeft(0.3).SetRight(0.3).SetTop(0.4).SetBottom(0.4).SetHeader(0.15).SetFooter(0.15);
        ws.PageSetup.Footer.Left.AddText("LiveLink Planner | Internal use only");
        ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.PageNumber);
        ws.PageSetup.Footer.Right.AddText(" of ");
        ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.NumberOfPages);

        double[] widths = { 19, 20, 24, 13, 14, 29, 12, 10, 16, 17, 21, 35 };
        for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];

        int row = 0;
        int zebra = 0;
        var gb = CultureInfo.GetCultureInfo("en-GB");

        int AddRow(object?[]? vals = null, string kind = "data")
        {
            row++;
            ws.Row(row).Height = kind == "blank" ? 12 : kind == "heading" ? 29 : 27;
            for (int c = 1; c <= 12; c++)
            {
                var cell = ws.Cell(row, c);
                if (vals != null && c - 1 < vals.Length && vals[c - 1] is not null)
                    cell.Value = XLCellValue.FromObject(vals[c - 1]);
                cell.Style.Font.FontName = "Arial";
                cell.Style.Font.FontSize = kind == "heading" ? 9 : 10;
                cell.Style.Font.FontColor = kind == "heading" ? ClrWhite : ClrInk;
                cell.Style.Font.Bold = kind is "heading" or "total";
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Alignment.WrapText = true;
                cell.Style.Alignment.Indent = 1;
                if (kind != "blank")
                {
                    cell.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    cell.Style.Border.BottomBorderColor = ClrLine;
                }
                if (kind == "heading") cell.Style.Fill.BackgroundColor = ClrInk;
                else if (kind == "total" || (kind == "data" && zebra % 2 == 1)) cell.Style.Fill.BackgroundColor = ClrPale;
            }
            if (kind == "data") zebra++;
            return row;
        }

        void AddNote(string text, bool warning = false)
        {
            int r = AddRow(new object[] { text });
            ws.Range(r, 1, r, 12).Merge();
            ws.Row(r).Height = Math.Max(27, Math.Ceiling(text.Length / 175.0) * 15 + 13);
            var cell = ws.Cell(r, 1);
            cell.Style.Font.FontColor = warning ? ClrWarnFg : ClrMuted;
            cell.Style.Font.Bold = warning;
            if (warning) cell.Style.Fill.BackgroundColor = ClrWarnBg;
        }

        void AddSection(string title, double gap = 42)
        {
            int g = AddRow(null, "blank");
            ws.Row(g).Height = gap;
            int r = AddRow(null, "blank");
            ws.Range(r, 1, r, 12).Merge();
            ws.Row(r).Height = 48;
            var cell = ws.Cell(r, 1);
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.BottomBorderColor = ClrLine;
            var rt = cell.GetRichText();
            rt.AddText(title[..2]).SetFontName("Arial").SetFontSize(20).SetBold().SetFontColor(ClrRed);
            rt.AddText(title[2..]).SetFontName("Arial").SetFontSize(20).SetBold().SetFontColor(ClrInk);
            zebra = 0;
        }

        void AddParam(string k1, object v1, string k2, object v2)
        {
            int r = AddRow(new object[] { k1, "", "", v1, "", "", k2, "", "", v2 });
            ws.Range(r, 1, r, 3).Merge();
            ws.Range(r, 4, r, 6).Merge();
            ws.Range(r, 7, r, 9).Merge();
            ws.Range(r, 10, r, 12).Merge();
            ws.Cell(r, 1).Style.Font.FontColor = ClrMuted; ws.Cell(r, 1).Style.Font.FontSize = 9;
            ws.Cell(r, 7).Style.Font.FontColor = ClrMuted; ws.Cell(r, 7).Style.Font.FontSize = 9;
            ws.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            ws.Cell(r, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        }

        void WritePills(IXLCell cell, IEnumerable<CircuitResult> circuits, string? trailingNote = null)
        {
            var rt = cell.GetRichText();
            rt.ClearText();
            bool any = false;
            foreach (var c in circuits)
            {
                any = true;
                var pc = LiveLinkCalculator.GetPillColor(c.ColorIndex);
                rt.AddText($"{c.Name}  ").SetFontName("Arial").SetFontSize(9).SetBold().SetFontColor(XLColor.FromArgb(pc.R, pc.G, pc.B));
            }
            if (!string.IsNullOrEmpty(trailingNote))
            {
                rt.AddText($"{(any ? "\n" : "")}{trailingNote}").SetFontName("Arial").SetFontSize(9).SetFontColor(ClrMuted);
            }
        }

        int rTitle = AddRow(new object[] { "LiveLink Planner" }, "blank");
        AddRow(null, "blank");
        ws.Range(rTitle, 1, rTitle + 1, 12).Merge();
        ws.Row(rTitle).Height = 30;
        ws.Row(rTitle + 1).Height = 17;
        ws.Cell(rTitle, 1).Style.Font.FontSize = 29;
        ws.Cell(rTitle, 1).Style.Font.Bold = false;
        ws.Cell(rTitle, 1).Style.Font.FontColor = ClrInk;

        var sysName = state.Settings.System switch { ControlSystem.Premium => "LiveLink Premium", ControlSystem.Dr => "LiveLink DR", _ => "LiveLink WiFi" };
        int rSub = AddRow(new object[] { $"{sysName}  |  Project schedule  |  {DateTime.Now.ToString("d", gb)}" }, "blank");
        ws.Range(rSub, 1, rSub, 12).Merge();
        ws.Cell(rSub, 1).Style.Font.FontColor = ClrMuted;
        ws.Range(rSub, 1, rSub, 12).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        ws.Range(rSub, 1, rSub, 12).Style.Border.BottomBorderColor = ClrRed;
        AddRow(null, "blank");

        foreach (var w in plan.Warnings)
            AddNote($"{(plan.Valid ? "NOTICE" : "DRAFT - NOT FOR INSTALLATION")}: {w}", true);

        var projLabel = string.IsNullOrWhiteSpace(state.Name) ? "LiveLink" : state.Name.Trim();
        AddSection($"01  {projLabel.ToUpperInvariant()} - Parameters", 12);
        var st = state.Settings;
        bool multiBldg = state.Buildings.Count > 1;
        AddParam("Control system", sysName, "Buildings", state.Buildings.Count);
        AddParam("Independent server per building", st.System == ControlSystem.Wifi ? "Not applicable" : st.SeparateBuildings ? "Yes" : "No",
            "Extension hardware per floor", st.System == ControlSystem.Wifi ? "Not applicable" : st.PerFloor ? "Yes" : "No");
        var resTargets = string.Join(" + ", new[] { st.ReserveAddresses ? "Addresses" : "", st.ReserveCurrent ? "mA" : "" }.Where(x => x.Length > 0));
        AddParam("Design reserve minimum", $"{st.Reserve}%", "Apply reserve to", string.IsNullOrEmpty(resTargets) ? "Neither" : resTargets);
        AddParam("Default sensor mounting height", $"{st.DefaultMountingHeightM:0.##} m", "Emergency mode", st.EmergencyMode == EmergencyMode.Dali ? "DALI (DST)" : "Standard");
        if (st.System != ControlSystem.Wifi)
        {
            for (int bi = 0; bi < state.Buildings.Count; bi++)
            {
                var b = state.Buildings[bi];
                var mfid = st.SeparateBuildings ? b.MainFloorId : state.MainFloorId;
                int fi = b.Floors.FindIndex(f => f.Id == mfid);
                if (fi >= 0)
                {
                    var fn = string.IsNullOrWhiteSpace(b.Floors[fi].Name) ? $"Floor {fi + 1}" : b.Floors[fi].Name.Trim();
                    var bn = string.IsNullOrWhiteSpace(b.Name) ? $"Building {bi + 1}" : b.Name.Trim();
                    AddParam("Main controller location", multiBldg ? $"{fn}, {bn}" : fn, "", "");
                }
            }
        }
        AddNote("Currents use the supplied planning values. Sensor peaks and surge currents can be higher; verify manufacturer data and simultaneous peak demand before installation.");

        AddSection("02  DEVICE SCHEDULE");
        AddRow(new object[] { "Building", "Floor", "Zone / area", "Luminaires", "DST emergency", "Sensor type", "Sensor qty", "PB4", "Gear addresses", "Input addresses", "Current (mA)", "Circuits" }, "heading");

        var areaRowMap = new Dictionary<string, int>();
        var circuitMap = plan.Circuits.ToDictionary(c => c.Id);
        for (int bi = 0; bi < state.Buildings.Count; bi++)
        {
            var b = state.Buildings[bi];
            string bn = multiBldg ? (string.IsNullOrWhiteSpace(b.Name) ? $"Building {bi + 1}" : b.Name.Trim()) : b.Name.Trim();
            for (int fi = 0; fi < b.Floors.Count; fi++)
            {
                var f = b.Floors[fi];
                string fn = string.IsNullOrWhiteSpace(f.Name) ? $"Floor {fi + 1}" : f.Name.Trim();
                var fZones = state.Zones.Where(z => z.ControlFloorId == f.Id).ToList();
                foreach (var z in fZones)
                {
                    var cs = plan.Circuits.Where(c => c.AreaId == z.Id).ToList();
                    var sensors = z.Counts.Sensors.Count > 0 ? z.Counts.Sensors.Cast<SensorCount?>().ToList() : new List<SensorCount?> { null };
                    for (int si = 0; si < sensors.Count; si++)
                    {
                        bool first = si == 0;
                        var sc = sensors[si];
                        int r = AddRow(new object?[]
                        {
                            first ? bn : "", first ? fn : "", first ? z.Name : "",
                            first ? z.Counts.Luminaires : null, first ? z.Counts.Emergency : null,
                            sc != null ? Catalog.GetSensor(sc.TypeId).Name : "", sc?.Quantity,
                            first ? z.Counts.Pb4 : null, first ? z.Counts.Gear : null,
                            first ? z.Counts.Controls : null, first ? z.Counts.CurrentMa : null, ""
                        });
                        if (first)
                        {
                            areaRowMap[z.Id] = r;
                            if (cs.Count > 0) WritePills(ws.Cell(r, 12), cs);
                            ws.Row(r).Height = 29;
                        }
                    }
                }
            }
            AddRow(null, "blank");
        }

        AddSection("03  BILL OF MATERIALS");
        int rBomH = AddRow(new object[] { "Item", "", "", "", "TOC / TK number", "", "Qty", "Circuits and notes" }, "heading");
        ws.Range(rBomH, 1, rBomH, 4).Merge(); ws.Range(rBomH, 5, rBomH, 6).Merge(); ws.Range(rBomH, 8, rBomH, 12).Merge();
        foreach (var line in plan.Bill)
        {
            var cs = line.CircuitIds.Where(circuitMap.ContainsKey).Select(id => circuitMap[id]).ToList();
            var notes = string.Join("\n", line.Notes);
            int r = AddRow(new object[] { line.Name, "", "", "", string.IsNullOrWhiteSpace(line.Toc) ? "-" : line.Toc, "", line.Quantity, "" });
            ws.Range(r, 1, r, 4).Merge(); ws.Range(r, 5, r, 6).Merge(); ws.Range(r, 8, r, 12).Merge();
            ws.Cell(r, 1).Style.Font.Bold = true;
            ws.Cell(r, 5).Style.NumberFormat.Format = "@";
            ws.Cell(r, 7).Style.Font.Bold = true;
            WritePills(ws.Cell(r, 8), cs, notes);
            int noteLines = line.Notes.Sum(n => Math.Max(1, (int)Math.Ceiling(n.Length / 94.0)));
            int pillLines = cs.Count > 0 ? (int)Math.Ceiling(string.Join("  ", cs.Select(c => c.Name)).Length / 92.0) : 0;
            ws.Row(r).Height = Math.Max(37, (pillLines + noteLines) * 14 + 14);
        }
        if (plan.Bill.Count == 0) AddNote("No hardware required yet. Draw zones on the drawing to create a bill of materials.");

        AddSection("04  CIRCUIT DETAIL");
        AddRow(new object[] { "Circuit", "Building", "Floor / area", "Luminaires", "DST emergency", "Sensor types", "Sensors", "PB4", "Gear / 64", "Inputs / 64", "Current / max mA", "Hardware / output" }, "heading");
        var unitMap = plan.Units.ToDictionary(u => u.Id);
        foreach (var c in plan.Circuits)
        {
            unitMap.TryGetValue(c.HardwareId, out var u);
            string sTypes = string.Join(", ", c.Sensors.Select(sc => $"{sc.Quantity} {Catalog.GetSensor(sc.TypeId).Name}"));
            string hwShort = u == null ? "" : u.Kind == "gateway" ? u.DisplayName.Replace("LiveLink Premium Gateway", "Gateway") : u.DisplayName;
            string outStr = u == null ? "" : u.Kind is "wifi" or "dr" ? $"G{c.Channel}" : $"GW{c.GatewayNumber} / G{c.Channel}";
            int r = AddRow(new object[]
            {
                c.Name, c.BuildingName, string.Join(" / ", new[] { c.FloorName, c.AreaName }.Where(x => !string.IsNullOrEmpty(x))),
                c.Luminaires, c.Emergency, sTypes, c.Controls - c.Pb4, c.Pb4, c.Gear, c.Controls, c.CurrentMa,
                $"{hwShort}  {outStr}".Trim()
            });
            ws.Row(r).Height = 20;
            for (int col = 1; col <= 12; col++) { ws.Cell(r, col).Style.Alignment.WrapText = false; ws.Cell(r, col).Style.Alignment.ShrinkToFit = true; }
            var pc = LiveLinkCalculator.GetPillColor(c.ColorIndex);
            var cCell = ws.Cell(r, 1);
            if (areaRowMap.TryGetValue(c.AreaId, out int targetRow))
                cCell.SetHyperlink(new XLHyperlink($"'LiveLink Planner'!A{targetRow}"));
            cCell.Style.Font.FontName = "Arial";
            cCell.Style.Font.FontSize = 11;
            cCell.Style.Font.Bold = true;
            cCell.Style.Font.FontColor = XLColor.FromArgb(pc.R, pc.G, pc.B);
            cCell.Style.Fill.BackgroundColor = XLColor.FromArgb(pc.BgR, pc.BgG, pc.BgB);

            foreach (var (col, val, max, unit) in new[] { (9, c.Gear, 64, ""), (10, c.Controls, 64, ""), (11, c.CurrentMa, c.MaxCurrentMa, " mA") })
            {
                var cell = ws.Cell(r, col);
                cell.Style.NumberFormat.Format = $"0\" / {max}{unit}\"";
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                double ratio = max > 0 ? (double)val / max : 0;
                var barColor = ratio >= 1.0 ? ClrFull : ratio > 0.9 ? ClrNear : ClrSafe;
                cell.AddConditionalFormat().DataBar(barColor).Minimum(XLCFContentType.Number, 0).Maximum(XLCFContentType.Number, max);
            }
        }
        if (plan.Circuits.Count == 0) AddNote("No circuits allocated.");

        AddSection("05  GATEWAY AND OUTPUT ALLOCATION");
        int rGwH = AddRow(new object[] { "Hardware", "TOC number", "Location", "Gateway", "Output", "Circuit", "Gear", "Sensors", "PB4", "Current (mA)", "Max current (mA)" }, "heading");
        ws.Range(rGwH, 11, rGwH, 12).Merge();
        foreach (var u in plan.Units)
        {
            foreach (var gw in u.Gateways)
            {
                for (int ci = 0; ci < gw.Circuits.Count; ci++)
                {
                    var cid = gw.Circuits[ci];
                    CircuitResult? c = cid != null && circuitMap.TryGetValue(cid, out var cc) ? cc : null;
                    int r = AddRow(new object?[]
                    {
                        u.DisplayName, u.Toc, u.Location, u.Kind is "wifi" or "dr" ? "Controller" : $"GW{gw.Number}",
                        $"G{ci + 1}", c?.Name ?? "spare", c?.Gear, c != null ? c.Controls - c.Pb4 : null,
                        c?.Pb4, c?.CurrentMa, u.Kind == "wifi" ? 128 : 200
                    });
                    ws.Range(r, 11, r, 12).Merge();
                    ws.Cell(r, 2).Style.NumberFormat.Format = "@";
                    ws.Row(r).Height = Math.Max(30, Math.Ceiling(u.Location.Length / 22.0) * 13 + 10);
                    if (c != null) WritePills(ws.Cell(r, 6), new[] { c });
                }
            }
        }
        foreach (var cap in plan.Capacities)
            AddParam(cap.Label, $"{cap.Addresses} / {cap.Limit} addresses", "System status",
                cap.Addresses > cap.Limit ? "CAPACITY EXCEEDED" : cap.Addresses == cap.Limit ? "At capacity" : "Within capacity");

        AddRow(null, "blank");
        AddNote("LiveLink Planner | TX Toolkit | Internal use only");
        ws.PageSetup.PrintAreas.Add($"A1:L{row}");

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static void ExportToFile(ProjectState state, PlanResult plan, string path) =>
        File.WriteAllBytes(path, ExportBytes(state, plan));

    // AI:primitive JSON->bytes entrypoint called across IsolatedExcelAlc so ClosedXML/OpenXml versions cannot collide with AutoCAD's Default ALC TPA copies
    public static byte[] ExportBytesFromJson(string stateJson)
    {
        var state = System.Text.Json.JsonSerializer.Deserialize<ProjectState>(stateJson) ?? ProjectState.CreateDefault();
        LiveLinkCalculator.EnsureStructure(state);
        var plan = LiveLinkCalculator.Calculate(state);
        return ExportBytes(state, plan);
    }
}
