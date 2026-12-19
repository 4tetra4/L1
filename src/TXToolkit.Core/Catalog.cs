namespace TXToolkit.Core;

public sealed record SensorSpec(string Id, string Name, int CurrentMa, string? Note = null, string DefaultProfileId = "sensor-ins-lb");

public sealed record ServerKitSpec(string Name, string Toc, int Gateways);

public enum CoverageShape
{
    Round,
    Ellipse,
    Square,
    Rectangle
}

public sealed record CoveragePoint(double HeightM, double? TangentialM, double? RadialM = null, double? WidthM = null, double? RadialWidthM = null);

public sealed record CoverageProfile(
    string Id,
    string SensorTypeId,
    string DisplayName,
    CoverageShape Shape,
    double MinHeightM,
    double MaxHeightM,
    bool Estimated,
    CoveragePoint[] Points,
    string Note);

public static class Catalog
{
    public const string TocGateway = "7778800";
    public const string TocDr = "7861500";
    public const string TocWifi = "6565400";
    public const string TocExtension1 = "7321700";
    public const string TocExtension2 = "7321800";
    public const string TocPb4 = "6000682500";
    public const string TocCommissioningPremium = "10391961";
    public const string TocCommissioningWifi = "10391960";

    public const int LuminaireMa = 2;
    public const int EmergencyMa = 2;
    public const int Pb4Ma = 4;
    public const int MaxAddressesPerLine = 64;
    public const int MaxMaStandard = 200;
    public const int MaxMaWifi = 128;
    public const int MaxAddressesPremium = 2500;
    public const int MaxAddressesDr = 500;
    public const int MaxGatewaysPerDr = 10;

    // AI:mirrors D7 in TX Toolkit.html
    public static readonly IReadOnlyList<SensorSpec> Sensors = new SensorSpec[]
    {
        new("intusense", "IntuSense", 10, null, "sensor-ins-lb"),
        new("quattro", "Quattro HD", 15, "Planning value: 15 mA. Reported surge: 40 mA. Supplied references vary from 8 to 17 mA; confirm the final product specification.", "sensor-quattro"),
        new("dual-hf", "Dual HF", 24, null, "est-dual-hf"),
        new("is345", "IS 345", 8, "Planning value: 8 mA. Reported maximum: 24 mA. Check simultaneous peak demand.", "sensor-is345"),
        new("is345-mx", "IS 345 MX HB", 8, "Planning value: 8 mA. Reported maximum: 24 mA. Check simultaneous peak demand.", "sensor-is345-hb"),
        new("is3360", "IS 3360 MX", 8, "Planning value: 8 mA. Reported maximum: 24 mA. Check simultaneous peak demand.", "sensor-is3360-hb"),
        new("beg-pd4g", "BEG PD4-G", 8, null, "est-beg-pd4g"),
        new("beg-pd4n", "BEG PD4N", 8, null, "est-beg-pd4n"),
        new("ir4360", "IR 4360-24m", 18, null, "est-ir4360"),
        new("sensotec-pir", "Sensotec PIR IPD", 16, null, "est-sensotec-pir"),
        new("sensotec-hf", "Sensotec HF2 IPD", 20, "Planning value: 20 mA. Reported maximum: 32 mA. Check simultaneous peak demand.", "est-sensotec-hf"),
    };

    public static readonly IReadOnlyDictionary<string, SensorSpec> SensorById =
        Sensors.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);

    public static SensorSpec GetSensor(string? id) =>
        id != null && SensorById.TryGetValue(id, out var s) ? s : Sensors[0];

    // AI:mirrors SO in TX Toolkit.html
    public static readonly IReadOnlyList<ServerKitSpec> ServerKits = new ServerKitSpec[]
    {
        new("Server Kit 1", "7321400", 1),
        new("Server Kit 2", "7321600", 3),
        new("Server Kit 3", "7540700", 4),
        new("Server Kit 4", "7540800", 5),
        new("Server Kit 5", "7540900", 6),
    };

    // AI:first 8 entries verbatim from X7 in TX Toolkit.html; est-* cover LiveLink-only sensors not in E-Line X7
    public static readonly IReadOnlyList<CoverageProfile> CoverageProfiles = new CoverageProfile[]
    {
        new("sensor-ins-lb", "intusense", "IntuSense LB (INS DA2 IPD LB)", CoverageShape.Round, 2, 5, false,
            new[] { new CoveragePoint(2.5,14,7), new(3,17,8), new(3.5,19,8), new(4,20,8), new(4.5,22,10), new(5,25,11) },
            "Low-bay sensor 2-5 m, round coverage."),
        new("sensor-minis-lb", "intusense", "IntuSense MiniS LB", CoverageShape.Round, 2, 5, false,
            new[] { new CoveragePoint(2,6.4,3), new(2.5,7.2,3.4), new(3,8,3.8), new(3.5,9,3.8), new(4,10,4.5), new(4.5,11,5.5), new(5,12,6.4) },
            "Low-bay mini sensor 2-5 m, round coverage."),
        new("sensor-minir-hb", "intusense", "IntuSense MiniR HB", CoverageShape.Round, 5, 18, false,
            new[] { new CoveragePoint(5,7,5), new(6,10,7), new(8,13,9), new(10,16,11), new(12,18,13), new(14,20,15), new(16,21,17), new(18,22,19) },
            "High-bay sensor 5-18 m, round coverage."),
        new("sensor-zb18-corridor", "intusense", "IntuSense ZB18 HB Corridor", CoverageShape.Ellipse, 5, 18, false,
            new[] { new CoveragePoint(5,14,11,6,3.4), new(6,15,13,7,4), new(8,18,17,10,5), new(10,22,20,11,6), new(12,25,22,14,7), new(14,26,24,13,8), new(16,27,26,12,9), new(18,28,28,10,10) },
            "High-bay corridor optic 5-18 m, elliptical coverage."),
        new("sensor-quattro", "quattro", "Quattro HD", CoverageShape.Square, 2.5, 10, false,
            new[] { new CoveragePoint(2.5,18,8), new(2.8,20,7), new(3,22,8), new(3.5,24,8), new(5,24,8), new(10,20,7) },
            "2.5-10 m, square coverage with rounded corners."),
        new("sensor-is345", "is345", "IS 345 (corridor)", CoverageShape.Rectangle, 2.5, 5, true,
            new[] { new CoveragePoint(3.5,23,12,6,6) },
            "2.5-5 m, rectangular aisle; estimated height scaling from 23x6 m at 3.5 m."),
        new("sensor-is345-hb", "is345-mx", "IS 345 MX HB (high-bay aisle)", CoverageShape.Rectangle, 4, 16, false,
            new[] { new CoveragePoint(4,10,null,4), new(6,15,null,4), new(8,20,null,4), new(10,25,null,4), new(14,30,null,4), new(16,34,null,4) },
            "4-16 m, rectangular aisle coverage."),
        new("sensor-is3360-hb", "is3360", "IS 3360 MX HB", CoverageShape.Round, 6, 14, false,
            new[] { new CoveragePoint(6,32), new(9,28), new(14,20) },
            "6-14 m, round high-bay coverage."),
        new("est-dual-hf", "dual-hf", "Dual HF (estimated)", CoverageShape.Rectangle, 2.5, 3.5, true,
            new[] { new CoveragePoint(2.8,20,10,3,3) },
            "Not in E-Line table; estimated 20x3 m corridor reference at 2.8 m."),
        new("est-beg-pd4g", "beg-pd4g", "BEG PD4-G (estimated)", CoverageShape.Round, 2, 10, true,
            new[] { new CoveragePoint(2.5,24,8) },
            "Not in E-Line table; estimated circular ref from 2.5 m."),
        new("est-beg-pd4n", "beg-pd4n", "BEG PD4N (estimated)", CoverageShape.Round, 2, 10, true,
            new[] { new CoveragePoint(2.5,24,8) },
            "Not in E-Line table; estimated Ø24 m tan / Ø8 m rad at 2.5 m."),
        new("est-ir4360", "ir4360", "IR 4360-24m (estimated)", CoverageShape.Round, 2, 4, true,
            new[] { new CoveragePoint(2.8,24,8) },
            "Not in E-Line table; estimated Ø24 m tan / Ø8 m rad at 2.8 m."),
        new("est-sensotec-pir", "sensotec-pir", "Sensotec PIR IPD (estimated)", CoverageShape.Square, 2, 5, true,
            new[] { new CoveragePoint(2.8,6,4) },
            "Not in E-Line table; nominal 6x6 m tan / 4x4 m rad at 2.8 m."),
        new("est-sensotec-hf", "sensotec-hf", "Sensotec HF2 IPD (estimated)", CoverageShape.Round, 2.5, 3.5, true,
            new[] { new CoveragePoint(2.8,8,8) },
            "Not in E-Line table; nominal Ø8 m at 2.8 m."),
    };

    public static readonly IReadOnlyDictionary<string, CoverageProfile> ProfileById =
        CoverageProfiles.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    public static CoverageProfile GetProfile(string? profileId, string? sensorTypeId = null)
    {
        if (profileId != null && ProfileById.TryGetValue(profileId, out var p)) return p;
        var spec = GetSensor(sensorTypeId);
        return ProfileById.TryGetValue(spec.DefaultProfileId, out var dp) ? dp : CoverageProfiles[0];
    }

    public static IReadOnlyList<CoverageProfile> GetProfilesForSensor(string sensorTypeId) =>
        CoverageProfiles.Where(p => p.SensorTypeId.Equals(sensorTypeId, StringComparison.OrdinalIgnoreCase)).ToList();
}
