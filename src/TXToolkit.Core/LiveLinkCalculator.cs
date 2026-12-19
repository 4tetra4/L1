using System.Text.RegularExpressions;

namespace TXToolkit.Core;

public sealed record PillColor(int Hue, byte R, byte G, byte B, byte BgR, byte BgG, byte BgB, byte BorderR, byte BorderG, byte BorderB);

public sealed class CircuitResult
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string BuildingId { get; set; } = "";
    public string BuildingName { get; set; } = "";
    public string FloorId { get; set; } = "";
    public string FloorName { get; set; } = "";
    public string AreaId { get; set; } = "";
    public string AreaName { get; set; } = "";
    public int Luminaires { get; set; }
    public int Emergency { get; set; }
    public int Pb4 { get; set; }
    public List<SensorCount> Sensors { get; set; } = new();
    public int Gear { get; set; }
    public int Controls { get; set; }
    public int CurrentMa { get; set; }
    public int MaxCurrentMa { get; set; }
    public int DesignAddressLimit { get; set; }
    public int DesignCurrentLimitMa { get; set; }
    public int ColorIndex { get; set; }
    public string HardwareId { get; set; } = "";
    public int GatewayNumber { get; set; }
    public int Channel { get; set; }
}

public sealed class GatewaySlot
{
    public int Number { get; set; }
    public List<string?> Circuits { get; set; } = new();
}

public sealed class HardwareUnit
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Toc { get; set; } = "";
    public string SystemId { get; set; } = "";
    public string Location { get; set; } = "";
    public string BuildingId { get; set; } = "";
    public string FloorId { get; set; } = "";
    public int IncludedGateways { get; set; }
    public int ExtraGateways { get; set; }
    public List<GatewaySlot> Gateways { get; set; } = new();
}

public sealed class BomLine
{
    public string Name { get; set; } = "";
    public string Toc { get; set; } = "";
    public int Quantity { get; set; }
    public List<string> CircuitIds { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public bool Commissioning { get; set; }
}

public sealed class SystemCapacity
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public int Addresses { get; set; }
    public int Limit { get; set; }
}

public sealed class PlanResult
{
    public List<CircuitResult> Circuits { get; set; } = new();
    public List<HardwareUnit> Units { get; set; } = new();
    public List<BomLine> Bill { get; set; } = new();
    public List<SystemCapacity> Capacities { get; set; } = new();
    public int TotalGear { get; set; }
    public int TotalControls { get; set; }
    public int TotalAddresses { get; set; }
    public int TotalCurrentMa { get; set; }
    public int CommissioningDays { get; set; }
    public int ControllerCount { get; set; }
    public int GatewayCount { get; set; }
    public List<string> Warnings { get; set; } = new();
    public bool Valid { get; set; }
}

public static class LiveLinkCalculator
{
    private static readonly int[] PaletteHues = { 350, 202, 33, 264, 157, 15, 187, 328, 82, 227, 47, 291 };

    // AI:mirrors Dv() in TX Toolkit.html (0->A, 25->Z, 26->AA)
    public static string IndexToLetters(int index)
    {
        var s = "";
        for (int e = index + 1; e > 0; e = (e - 1) / 26)
            s = (char)('A' + (e - 1) % 26) + s;
        return s;
    }

    public static string FloorPrefix(int buildingCount, int buildingIndex, int floorIndex) =>
        (buildingCount > 1 ? $"{IndexToLetters(buildingIndex)}{(buildingIndex >= 26 ? "." : "")}" : "")
        + IndexToLetters(floorIndex);

    // AI:mirrors OO() in TX Toolkit.html
    public static string SuggestNextFloorName(string? previousName)
    {
        if (string.IsNullOrWhiteSpace(previousName)) return "Ground Floor";
        var t = previousName.Trim();
        var mGround = Regex.Match(t, @"^ground\s+(.+)$", RegexOptions.IgnoreCase);
        if (mGround.Success) return $"1st {mGround.Groups[1].Value}";
        var mOrd = Regex.Match(t, @"^(\d+)\s*(st|nd|rd|th)\s+(.+)$", RegexOptions.IgnoreCase);
        if (mOrd.Success && int.TryParse(mOrd.Groups[1].Value, out int num))
        {
            int next = num + 1;
            return $"{next}{Ordinal(next)} {mOrd.Groups[3].Value}";
        }
        var mLvl = Regex.Match(t, @"^([Ll])(\d+)$");
        if (mLvl.Success && int.TryParse(mLvl.Groups[2].Value, out int lv))
        {
            string digits = mLvl.Groups[2].Value;
            return $"{mLvl.Groups[1].Value}{(lv + 1).ToString().PadLeft(digits.Length, '0')}";
        }
        var mNum = Regex.Match(t, @"^(floor|level)\s+(\d+)$", RegexOptions.IgnoreCase);
        if (mNum.Success && int.TryParse(mNum.Groups[2].Value, out int fn))
            return $"{mNum.Groups[1].Value} {fn + 1}";
        return "";
    }

    private static string Ordinal(int n)
    {
        int t = n % 100;
        if (t is >= 11 and <= 13) return "th";
        return (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
    }

    // AI:mirrors Dg() + jv() in TX Toolkit.html
    public static PillColor GetPillColor(int colorIndex)
    {
        int idx = Math.Abs(colorIndex);
        int hue = (PaletteHues[idx % PaletteHues.Length] + (idx / PaletteHues.Length) * 17) % 360;
        var (r, g, b) = HslToRgb(hue, 0.66, 0.34);
        var (br, bg, bb) = HslToRgb(hue, 0.55, 0.96);
        var (rr, rg, rb) = HslToRgb(hue, 0.52, 0.86);
        return new PillColor(hue, r, g, b, br, bg, bb, rr, rg, rb);
    }

    public static (byte R, byte G, byte B) HslToRgb(int h, double s, double l)
    {
        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = l - c * 0.5;
        var (r1, g1, b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        static byte B(double v) => (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);
        return (B(r1 + m), B(g1 + m), B(b1 + m));
    }

    public static int GetMaxCurrentMa(ProjectSettings s) =>
        s.System == ControlSystem.Wifi ? Catalog.MaxMaWifi : Catalog.MaxMaStandard;

    public static string ExportLlpJson(ProjectState state, DateTimeOffset? savedAt = null)
    {
        var dto = new LlpFileDto
        {
            SavedAt = (savedAt ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
            Project = ToHtmlDto(state, forBrowserExport: true)
        };
        return System.Text.Json.JsonSerializer.Serialize(dto, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    public static string FormatHardwareRouting(CircuitResult? circuit, HardwareUnit? unit)
    {
        if (circuit == null || unit == null) return "Unassigned";
        string uName = string.IsNullOrWhiteSpace(unit.DisplayName) ? unit.Name : unit.DisplayName;
        return unit.Kind switch
        {
            "server" or "extension" => $"{uName} · GW {circuit.GatewayNumber} · G{circuit.Channel}",
            "gateway" => $"{uName} · G{circuit.Channel}",
            "dr" => $"{uName} · G{circuit.Channel}",
            "wifi" => $"{uName} · G{circuit.Channel}",
            _ => $"{uName} · GW {circuit.GatewayNumber} · G{circuit.Channel}"
        };
    }

    public static (int AddressLimit, int CurrentLimitMa, int MaxCurrentMa) GetDesignLimits(ProjectSettings s)
    {
        int maxMa = GetMaxCurrentMa(s);
        int addr = (int)Math.Floor(Catalog.MaxAddressesPerLine * (1.0 - (s.ReserveAddresses ? s.Reserve : 0) / 100.0));
        int ma = (int)Math.Floor(maxMa * (1.0 - (s.ReserveCurrent ? s.Reserve : 0) / 100.0));
        return (Math.Max(1, addr), Math.Max(1, ma), maxMa);
    }

    public static ZoneCounts ComputeCounts(IEnumerable<DetectedDevice> devices, EmergencyMode emMode)
    {
        var c = new ZoneCounts();
        var sensors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices)
        {
            if (d.IsManualAddress)
            {
                if (d.ManualKind == ManualAddressKind.Emergency) c.Emergency++;
                else c.Luminaires++;
                continue;
            }
            switch (d.Kind)
            {
                case ReferenceKind.Luminaire:
                    c.Luminaires += Math.Max(0, d.DaliQty);
                    if (d.HasDst && emMode == EmergencyMode.Dali) c.Emergency++;
                    break;
                case ReferenceKind.Pb4:
                    c.Pb4++;
                    break;
                case ReferenceKind.Sensor:
                    var sid = string.IsNullOrEmpty(d.SensorTypeId) ? "intusense" : d.SensorTypeId;
                    sensors[sid] = sensors.GetValueOrDefault(sid) + 1;
                    break;
            }
        }
        c.Sensors = sensors.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new SensorCount { TypeId = kv.Key, Quantity = kv.Value }).ToList();
        c.Gear = c.Luminaires + c.Emergency;
        int sensorTotal = c.Sensors.Sum(s => s.Quantity);
        c.Controls = sensorTotal + c.Pb4;
        c.CurrentMa = c.Gear * Catalog.LuminaireMa + c.Pb4 * Catalog.Pb4Ma +
                      c.Sensors.Sum(s => s.Quantity * Catalog.GetSensor(s.TypeId).CurrentMa);
        return c;
    }

    public static string GetNextZoneName(ProjectState state, string floorId)
    {
        EnsureStructure(state);
        for (int bi = 0; bi < state.Buildings.Count; bi++)
        {
            var b = state.Buildings[bi];
            for (int fi = 0; fi < b.Floors.Count; fi++)
            {
                if (b.Floors[fi].Id != floorId) continue;
                var prefix = FloorPrefix(state.Buildings.Count, bi, fi);
                int count = state.Zones.Count(z => z.ControlFloorId == floorId);
                return $"{prefix}{count + 1}";
            }
        }
        return $"A{state.Zones.Count + 1}";
    }

    public static void ReassignZoneNamesAndColors(ProjectState state)
    {
        EnsureStructure(state);
        int color = 0;
        for (int bi = 0; bi < state.Buildings.Count; bi++)
        {
            var b = state.Buildings[bi];
            for (int fi = 0; fi < b.Floors.Count; fi++)
            {
                var f = b.Floors[fi];
                var prefix = FloorPrefix(state.Buildings.Count, bi, fi);
                int k = 1;
                foreach (var z in state.Zones.Where(z => z.ControlFloorId == f.Id))
                {
                    z.BuildingId = b.Id;
                    z.Name = $"{prefix}{k++}";
                    z.ColorIndex = color++;
                }
            }
        }
    }

    public static void EnsureStructure(ProjectState state)
    {
        if (state.Buildings.Count == 0)
            state.Buildings.Add(new BuildingModel { Id = ProjectState.NewId("building") });
        foreach (var b in state.Buildings)
        {
            if (b.Floors.Count > 0 && !b.Floors.Any(f => f.Id == b.MainFloorId))
                b.MainFloorId = b.Floors[0].Id;
        }
        var allFloors = state.Buildings.SelectMany(b => b.Floors).ToList();
        if (allFloors.Count > 0 && !allFloors.Any(f => f.Id == state.MainFloorId))
            state.MainFloorId = state.Buildings.First(b => b.Floors.Count > 0).Floors[0].Id;
    }

    public static HtmlProjectDto ToHtmlDto(ProjectState state, bool forBrowserExport = false)
    {
        EnsureStructure(state);
        var dto = new HtmlProjectDto
        {
            Name = state.Name,
            MainFloorId = state.MainFloorId,
            Settings = new HtmlSettingsDto
            {
                System = state.Settings.System switch { ControlSystem.Dr => "dr", ControlSystem.Wifi => "wifi", _ => "premium" },
                SeparateBuildings = state.Settings.SeparateBuildings,
                PerFloor = state.Settings.PerFloor,
                Hardware = state.Settings.Hardware == HardwareFormat.Din ? "din" : "kits",
                Reserve = state.Settings.Reserve,
                ReserveAddresses = state.Settings.ReserveAddresses,
                ReserveCurrent = state.Settings.ReserveCurrent,
                EntryMode = "area"
            }
        };
        foreach (var b in state.Buildings)
        {
            var hb = new HtmlBuildingDto { Id = b.Id, Name = b.Name, MainFloorId = b.MainFloorId };
            foreach (var f in b.Floors)
            {
                var hf = new HtmlFloorDto
                {
                    Id = f.Id,
                    Name = f.Name,
                    ServedFromFloorId = f.ServedFromFloorId,
                    LocalHardware = f.LocalHardware,
                    UseGateways = f.UseGateways
                };
                var fZones = state.Zones.Where(z => z.ControlFloorId == f.Id).ToList();
                if (fZones.Count == 0)
                {
                    hf.Areas.Add(new HtmlAreaDto { Id = $"empty-{f.Id}", Name = "" });
                }
                else
                {
                    foreach (var z in fZones)
                    {
                        var floorNames = z.Boundaries.Select(bd => bd.FloorId).Distinct().Count() > 1
                            ? " (multi-floor)" : "";
                        var desc = string.IsNullOrWhiteSpace(z.Description) ? "" : $" - {z.Description.Trim()}";
                        hf.Areas.Add(new HtmlAreaDto
                        {
                            Id = z.Id,
                            Name = $"{z.Name}{desc}{floorNames}",
                            CadZone = !forBrowserExport,
                            Luminaires = z.Counts.Luminaires,
                            Emergency = z.Counts.Emergency,
                            Pb4 = z.Counts.Pb4,
                            Sensors = z.Counts.Sensors.Select(s => new HtmlSensorDto
                            {
                                Id = $"{z.Id}-{s.TypeId}",
                                TypeId = s.TypeId,
                                Quantity = s.Quantity
                            }).ToList()
                        });
                    }
                }
                hb.Floors.Add(hf);
            }
            if (hb.Floors.Count == 0)
            {
                var placeholder = new HtmlFloorDto { Id = $"pf-{b.Id}", Name = "" };
                placeholder.Areas.Add(new HtmlAreaDto { Id = $"pa-{b.Id}" });
                hb.Floors.Add(placeholder);
            }
            dto.Buildings.Add(hb);
        }
        return dto;
    }

    public static void ApplyHtmlEdits(ProjectState state, HtmlProjectDto dto)
    {
        state.Name = dto.Name ?? "";
        state.Settings.System = dto.Settings.System switch { "dr" => ControlSystem.Dr, "wifi" => ControlSystem.Wifi, _ => ControlSystem.Premium };
        state.Settings.SeparateBuildings = dto.Settings.SeparateBuildings;
        state.Settings.PerFloor = dto.Settings.PerFloor;
        state.Settings.Hardware = dto.Settings.Hardware == "din" ? HardwareFormat.Din : HardwareFormat.Kits;
        state.Settings.Reserve = Math.Clamp(dto.Settings.Reserve, 0, 30);
        state.Settings.ReserveAddresses = dto.Settings.ReserveAddresses;
        state.Settings.ReserveCurrent = dto.Settings.ReserveCurrent;
        state.Settings.EntryMode = EntryMode.Area;

        var existingBuildings = state.Buildings.ToDictionary(b => b.Id);
        var existingFloors = state.Buildings.SelectMany(b => b.Floors).ToDictionary(f => f.Id);

        foreach (var hb in dto.Buildings)
        {
            if (existingBuildings.TryGetValue(hb.Id, out var b))
            {
                b.Name = hb.Name ?? "";
                if (existingFloors.ContainsKey(hb.MainFloorId)) b.MainFloorId = hb.MainFloorId;
            }
            else
            {
                state.Buildings.Add(new BuildingModel { Id = hb.Id, Name = hb.Name ?? "", MainFloorId = hb.MainFloorId });
            }
            foreach (var hf in hb.Floors)
            {
                if (existingFloors.TryGetValue(hf.Id, out var f))
                {
                    f.Name = hf.Name ?? "";
                    f.ServedFromFloorId = hf.ServedFromFloorId;
                    f.LocalHardware = hf.LocalHardware;
                    f.UseGateways = hf.UseGateways;
                }
            }
        }
        if (existingFloors.ContainsKey(dto.MainFloorId))
            state.MainFloorId = dto.MainFloorId;
        EnsureStructure(state);
    }

    // AI:mirrors YO() in TX Toolkit.html with 1-CAD-zone = 1-circuit preservation
    public static PlanResult Calculate(ProjectState state)
    {
        EnsureStructure(state);
        ReassignZoneNamesAndColors(state);
        var s = state.Settings;
        var (addrLimit, curLimit, maxMa) = GetDesignLimits(s);
        bool singleBldg = state.Buildings.Count == 1;

        var circuits = new List<CircuitResult>();
        var units = new List<HardwareUnit>();
        var capacities = new List<SystemCapacity>();
        var warnings = new List<string>();
        var floorInfo = new Dictionary<string, (BuildingModel B, FloorModel F, string BName, string FName)>();
        var floorById = new Dictionary<string, FloorModel>();
        var bldgByFloor = new Dictionary<string, BuildingModel>();

        for (int bi = 0; bi < state.Buildings.Count; bi++)
        {
            var b = state.Buildings[bi];
            string bName = singleBldg ? b.Name.Trim() : (string.IsNullOrWhiteSpace(b.Name) ? $"Building {bi + 1}" : b.Name.Trim());
            for (int fi = 0; fi < b.Floors.Count; fi++)
            {
                var f = b.Floors[fi];
                string fName = string.IsNullOrWhiteSpace(f.Name) ? $"Floor {fi + 1}" : f.Name.Trim();
                floorInfo[f.Id] = (b, f, bName, fName);
                floorById[f.Id] = f;
                bldgByFloor[f.Id] = b;
                foreach (var z in state.Zones.Where(z => z.ControlFloorId == f.Id))
                {
                    circuits.Add(new CircuitResult
                    {
                        Id = z.Id,
                        Name = z.Name,
                        BuildingId = b.Id,
                        BuildingName = bName,
                        FloorId = f.Id,
                        FloorName = fName,
                        AreaId = z.Id,
                        AreaName = z.Boundaries.Select(bd => bd.FloorId).Distinct().Count() > 1 ? $"{z.Name} (multi-floor)" : z.Name,
                        Luminaires = z.Counts.Luminaires,
                        Emergency = z.Counts.Emergency,
                        Pb4 = z.Counts.Pb4,
                        Sensors = z.Counts.Sensors.Select(sc => new SensorCount { TypeId = sc.TypeId, Quantity = sc.Quantity }).ToList(),
                        Gear = z.Counts.Gear,
                        Controls = z.Counts.Controls,
                        CurrentMa = z.Counts.CurrentMa,
                        MaxCurrentMa = maxMa,
                        DesignAddressLimit = addrLimit,
                        DesignCurrentLimitMa = curLimit,
                        ColorIndex = z.ColorIndex
                    });
                }
            }
        }

        string ResolveFloor(string fid)
        {
            if (!s.PerFloor || s.System == ControlSystem.Wifi) return fid;
            var seen = new HashSet<string>();
            var cur = fid;
            bldgByFloor.TryGetValue(fid, out var origB);
            while (true)
            {
                if (!seen.Add(cur)) return fid;
                if (!floorById.TryGetValue(cur, out var fl) || string.IsNullOrEmpty(fl.ServedFromFloorId)) return cur;
                if (!floorById.ContainsKey(fl.ServedFromFloorId)) return cur;
                if (!bldgByFloor.TryGetValue(fl.ServedFromFloorId, out var nb) || origB == null || nb.Id != origB.Id) return cur;
                cur = fl.ServedFromFloorId;
            }
        }

        string GroupKey(string fid, string bid, string cid) =>
            s.System == ControlSystem.Wifi ? $"circuit:{cid}"
            : s.PerFloor ? $"floor:{ResolveFloor(fid)}"
            : (floorById.TryGetValue(fid, out var fl) && fl.LocalHardware ? $"floor:{fid}" : $"shared:{bid}");

        string GroupFloor(string key, CircuitResult first)
        {
            if (key.StartsWith("floor:", StringComparison.Ordinal)) return key[6..];
            if (key.StartsWith("shared:", StringComparison.Ordinal))
            {
                var bid = key[7..];
                var b = state.Buildings.FirstOrDefault(x => x.Id == bid);
                if (b == null) return first.FloorId;
                if (s.SeparateBuildings && b.Floors.Any(f => f.Id == b.MainFloorId)) return b.MainFloorId;
                if (!s.SeparateBuildings && b.Floors.Any(f => f.Id == state.MainFloorId)) return state.MainFloorId;
                return b.Floors.FirstOrDefault()?.Id ?? first.FloorId;
            }
            return first.FloorId;
        }

        List<(string Key, string FloorId, List<CircuitResult> Circuits)> GroupCircuits(IEnumerable<CircuitResult> list)
        {
            var map = new Dictionary<string, List<CircuitResult>>();
            var order = new List<string>();
            foreach (var c in list)
            {
                var k = GroupKey(c.FloorId, c.BuildingId, c.Id);
                if (!map.TryGetValue(k, out var l)) { l = new List<CircuitResult>(); map[k] = l; order.Add(k); }
                l.Add(c);
            }
            return order.Select(k => (k, GroupFloor(k, map[k][0]), map[k])).ToList();
        }

        bool UseDin(string key) =>
            s.Hardware == HardwareFormat.Din ||
            (s.PerFloor && key.StartsWith("floor:", StringComparison.Ordinal) &&
             floorById.TryGetValue(key[6..], out var fl) && fl.UseGateways);

        static int KitGatewaysNeeded(int gwCount, bool din) =>
            din ? gwCount : (gwCount / 6) * 6 + (gwCount % 6 > 0 ? Math.Max(3, gwCount % 6) : 0);

        HardwareUnit AddUnit(string kind, string name, string toc, int totalGw, List<CircuitResult> assigned, string fid, string sysId, int? included = null)
        {
            var info = floorInfo[fid];
            int inc = included ?? totalGw;
            int chPerGw = kind is "wifi" or "dr" ? 1 : 2;
            string id = $"hardware-{units.Count + 1}";
            string loc = singleBldg ? info.FName : (string.IsNullOrEmpty(info.BName) ? info.FName : $"{info.BName}, {info.FName}");
            var unit = new HardwareUnit
            {
                Id = id, Kind = kind, Name = name, DisplayName = name, Toc = toc,
                SystemId = sysId, Location = loc, BuildingId = info.B.Id, FloorId = fid,
                IncludedGateways = inc, ExtraGateways = totalGw - inc
            };
            for (int g = 0; g < totalGw; g++)
            {
                var slot = new GatewaySlot { Number = g + 1 };
                for (int ch = 0; ch < chPerGw; ch++)
                {
                    int idx = g * chPerGw + ch;
                    if (idx < assigned.Count)
                    {
                        var c = assigned[idx];
                        c.HardwareId = id;
                        c.GatewayNumber = g + 1;
                        c.Channel = ch + 1;
                        slot.Circuits.Add(c.Id);
                    }
                    else slot.Circuits.Add(null);
                }
                unit.Gateways.Add(slot);
            }
            units.Add(unit);
            return unit;
        }

        void AllocateExtensions(IEnumerable<CircuitResult> remaining, string sysId)
        {
            foreach (var grp in GroupCircuits(remaining))
            {
                int offset = 0;
                int gwLeft = (int)Math.Ceiling(grp.Circuits.Count / 2.0);
                bool din = UseDin(grp.Key);
                while (gwLeft > 0)
                {
                    if (din)
                    {
                        AddUnit("gateway", "LiveLink Premium Gateway", Catalog.TocGateway, 1,
                            grp.Circuits.Skip(offset).Take(2).ToList(), grp.FloorId, sysId);
                        gwLeft--;
                        offset += 2;
                    }
                    else
                    {
                        int takeGw = Math.Min(6, gwLeft);
                        int inc = takeGw == 6 ? 6 : 3;
                        int total = Math.Max(inc, takeGw);
                        AddUnit("extension", inc == 6 ? "Extension Kit 2" : "Extension Kit 1",
                            inc == 6 ? Catalog.TocExtension2 : Catalog.TocExtension1, total,
                            grp.Circuits.Skip(offset).Take(takeGw * 2).ToList(), grp.FloorId, sysId, inc);
                        gwLeft -= takeGw;
                        offset += takeGw * 2;
                    }
                }
            }
        }

        if (s.System == ControlSystem.Wifi)
        {
            foreach (var c in circuits)
                AddUnit("wifi", "LiveLink WiFi", Catalog.TocWifi, 1, new List<CircuitResult> { c }, c.FloorId, $"wifi-{c.Id}");
        }
        else if (circuits.Count > 0)
        {
            var scopes = s.SeparateBuildings
                ? state.Buildings.Select(b => new List<BuildingModel> { b }).ToList()
                : new List<List<BuildingModel>> { state.Buildings };

            for (int si = 0; si < scopes.Count; si++)
            {
                var scopeIds = scopes[si].Select(b => b.Id).ToHashSet();
                var scCircuits = circuits.Where(c => scopeIds.Contains(c.BuildingId)).ToList();
                if (scCircuits.Count == 0) continue;
                var mainFid = s.SeparateBuildings ? scopes[si][0].MainFloorId : state.MainFloorId;
                if (!floorInfo.ContainsKey(mainFid)) mainFid = scCircuits[0].FloorId;
                var mainInfo = floorInfo[mainFid];
                string sysId = $"system-{si + 1}";

                if (s.System == ControlSystem.Premium)
                {
                    int addrs = scCircuits.Sum(c => c.Gear + c.Controls);
                    string label = s.SeparateBuildings && !string.IsNullOrEmpty(mainInfo.BName) ? mainInfo.BName : "LiveLink Premium";
                    capacities.Add(new SystemCapacity { Id = sysId, Label = label, Addresses = addrs, Limit = Catalog.MaxAddressesPremium });
                    if (addrs >= Catalog.MaxAddressesPremium)
                        warnings.Add($"{label}: {addrs:N0} addresses. The limit of the LiveLink Premium system has been reached. Please upgrade to LiveLink Advanced.");

                    var mainKey = GroupKey(mainFid, mainInfo.B.Id, "");
                    var local = scCircuits.Where(c => GroupKey(c.FloorId, c.BuildingId, c.Id) == mainKey).ToList();
                    int gwNeed = (int)Math.Ceiling(local.Count / 2.0);
                    var kit = Catalog.ServerKits.First(k => k.Gateways >= Math.Min(gwNeed, 6));
                    var onServer = local.Take(kit.Gateways * 2).ToList();
                    AddUnit("server", kit.Name, kit.Toc, kit.Gateways, onServer, mainFid, sysId);
                    var usedIds = onServer.Select(c => c.Id).ToHashSet();
                    AllocateExtensions(scCircuits.Where(c => !usedIds.Contains(c.Id)), sysId);
                }
                else
                {
                    var sorted = scCircuits.OrderByDescending(c => c.FloorId == mainFid ? 1 : 0).ToList();
                    bool Fits(List<CircuitResult> batch)
                    {
                        if (batch.Sum(c => c.Gear + c.Controls) > Catalog.MaxAddressesDr) return false;
                        var onDr = batch.FirstOrDefault(c => c.FloorId == mainFid);
                        var rest = batch.Where(c => c.Id != onDr?.Id).ToList();
                        int gwTotal = GroupCircuits(rest).Sum(g => KitGatewaysNeeded((int)Math.Ceiling(g.Circuits.Count / 2.0), UseDin(g.Key)));
                        return gwTotal <= Catalog.MaxGatewaysPerDr;
                    }
                    var batches = new List<List<CircuitResult>>();
                    var cur = new List<CircuitResult>();
                    foreach (var c in sorted)
                    {
                        if (cur.Count > 0 && !Fits(cur.Append(c).ToList())) { batches.Add(cur); cur = new List<CircuitResult>(); }
                        cur.Add(c);
                    }
                    if (cur.Count > 0) batches.Add(cur);
                    for (int di = 0; di < batches.Count; di++)
                    {
                        var batch = batches[di];
                        var drId = $"{sysId}-dr-{di + 1}";
                        var onDr = batch.FirstOrDefault(c => c.FloorId == mainFid);
                        AddUnit("dr", "LiveLink LAN DR", Catalog.TocDr, 1, onDr != null ? new List<CircuitResult> { onDr } : new(), mainFid, drId);
                        AllocateExtensions(batch.Where(c => c.Id != onDr?.Id), drId);
                        capacities.Add(new SystemCapacity { Id = drId, Label = $"LiveLink DR {di + 1}", Addresses = batch.Sum(c => c.Gear + c.Controls), Limit = Catalog.MaxAddressesDr });
                    }
                }
            }
        }

        var totalsByName = units.GroupBy(u => u.Name).ToDictionary(g => g.Key, g => g.Count());
        var seenByName = new Dictionary<string, int>();
        foreach (var u in units)
        {
            int n = seenByName.GetValueOrDefault(u.Name) + 1;
            seenByName[u.Name] = n;
            u.DisplayName = totalsByName[u.Name] > 1 ? $"{u.Name} #{n}" : u.Name;
        }

        var billMap = new Dictionary<string, BomLine>();
        var billOrder = new List<string>();
        void AddBom(string name, string toc, int qty, IEnumerable<string> cids, string note, bool comm = false, string? keyOverride = null)
        {
            if (qty <= 0) return;
            string key = keyOverride ?? (!string.IsNullOrEmpty(toc) ? toc : $"name:{name}");
            if (!billMap.TryGetValue(key, out var line))
            {
                line = new BomLine { Name = name, Toc = toc, Commissioning = comm };
                billMap[key] = line;
                billOrder.Add(key);
            }
            line.Quantity += qty;
            foreach (var cid in cids)
                if (!line.CircuitIds.Contains(cid)) line.CircuitIds.Add(cid);
            if (!string.IsNullOrEmpty(note) && !line.Notes.Contains(note)) line.Notes.Add(note);
        }

        foreach (var u in units)
        {
            var incCids = u.Gateways.Take(u.IncludedGateways).SelectMany(g => g.Circuits).Where(id => id != null).Cast<string>();
            string itemName = u.Kind is "server" or "extension" ? $"LiveLink Premium {u.Name}" : u.Name;
            string note = u.Location;
            if (u.Kind == "server") note += $". Main controller with {u.IncludedGateways} Premium gateway{(u.IncludedGateways > 1 ? "s" : "")}.";
            else if (u.Kind == "extension") note += u.IncludedGateways == 3
                ? (u.ExtraGateways > 0 ? $". Includes 3 gateways and houses the {u.ExtraGateways} additional gateway{(u.ExtraGateways > 1 ? "s" : "")} for this project." : ". Includes 3 gateways.")
                : ". Includes 6 gateways.";
            else if (u.Kind == "gateway") note += ". 2 DALI lines, 200 mA per line.";
            else if (u.Kind == "dr") note += ". Main controller with 1 DALI line, 200 mA.";
            else if (u.Kind == "wifi") note += ". 1 room controller, 128 mA.";
            AddBom(itemName, u.Toc, 1, incCids, note);

            if (u.ExtraGateways > 0)
            {
                var exCids = u.Gateways.Skip(u.IncludedGateways).SelectMany(g => g.Circuits).Where(id => id != null).Cast<string>();
                AddBom("LiveLink Premium Gateway", Catalog.TocGateway, u.ExtraGateways, exCids,
                    $"{u.ExtraGateways} additional gateway{(u.ExtraGateways > 1 ? "s" : "")} fitted in {u.DisplayName}, {u.Location}.");
            }
        }

        int totalGear = circuits.Sum(c => c.Gear);
        int totalControls = circuits.Sum(c => c.Controls);
        int totalAddrs = totalGear + totalControls;
        int commDays = (int)Math.Ceiling(totalAddrs / 100.0);
        var pb4Circuits = circuits.Where(c => c.Pb4 > 0).ToList();
        AddBom("PB4 wall switch", Catalog.TocPb4, pb4Circuits.Sum(c => c.Pb4), pb4Circuits.Select(c => c.Id), "1 input address and 4 mA per PB4.");

        // AI:include all used sensors in BOM even without TK/TOC numbers (keyed by sensor id so empty TOC never collides)
        foreach (var spec in Catalog.Sensors)
        {
            int sQty = 0;
            var sCids = new List<string>();
            foreach (var c in circuits)
            {
                int q = c.Sensors.Where(sc => Catalog.GetSensor(sc.TypeId).Id == spec.Id).Sum(sc => sc.Quantity);
                if (q > 0) { sQty += q; sCids.Add(c.Id); }
            }
            if (sQty <= 0) continue;
            string sKey = $"sensor:{spec.Id}";
            AddBom(spec.Name, "", sQty, sCids, $"1 input address and {spec.CurrentMa} mA per sensor.", keyOverride: sKey);
            if (!string.IsNullOrWhiteSpace(spec.Note) && !billMap[sKey].Notes.Contains(spec.Note))
                billMap[sKey].Notes.Add(spec.Note);
        }

        AddBom(s.System == ControlSystem.Wifi ? "LiveLink WiFi commissioning" : "LiveLink Premium commissioning",
            s.System == ControlSystem.Wifi ? Catalog.TocCommissioningWifi : Catalog.TocCommissioningPremium,
            commDays, Array.Empty<string>(), $"{commDays} day{(commDays == 1 ? "" : "s")} at 1 day per 100 addresses, rounded up.", true);

        bool drOk = s.System != ControlSystem.Dr || capacities.All(cap =>
            units.Where(u => u.SystemId == cap.Id && u.Kind != "dr").Sum(u => u.Gateways.Count) <= Catalog.MaxGatewaysPerDr);
        bool anyCircuitBad = circuits.Any(c =>
            string.IsNullOrEmpty(c.HardwareId) || c.Gear > c.DesignAddressLimit ||
            c.Controls > c.DesignAddressLimit || c.CurrentMa > c.DesignCurrentLimitMa);
        if (anyCircuitBad) warnings.Add("A circuit exceeds its address or mA limit. Review the zones before exporting.");
        if (!drOk) warnings.Add("DR gateway allocation exceeded (max 10 gateways per DR).");

        return new PlanResult
        {
            Circuits = circuits,
            Units = units,
            Bill = billOrder.Select(k => billMap[k]).ToList(),
            Capacities = capacities,
            TotalGear = totalGear,
            TotalControls = totalControls,
            TotalAddresses = totalAddrs,
            TotalCurrentMa = circuits.Sum(c => c.CurrentMa),
            CommissioningDays = commDays,
            ControllerCount = units.Count(u => u.Kind is "server" or "wifi" or "dr"),
            GatewayCount = units.Where(u => u.Kind is "server" or "extension" or "gateway").Sum(u => u.Gateways.Count),
            Warnings = warnings,
            Valid = !anyCircuitBad && drOk && capacities.All(c => c.Addresses <= c.Limit)
        };
    }
}
