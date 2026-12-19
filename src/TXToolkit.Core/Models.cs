using System.Text.Json.Serialization;

namespace TXToolkit.Core;

public enum ControlSystem
{
    Premium,
    Dr,
    Wifi
}

public enum HardwareFormat
{
    Kits,
    Din
}

public enum EntryMode
{
    Floor,
    Area
}

public enum EmergencyMode
{
    Standard,
    Dali
}

public enum ReferenceKind
{
    Luminaire,
    Sensor,
    Pb4
}

public enum ManualAddressKind
{
    Gear,
    Emergency
}

public sealed class ProjectState
{
    public int SchemaVersion { get; set; } = 1;
    public string Name { get; set; } = "";
    public bool SetupCompleted { get; set; }
    public bool ReferencesCompleted { get; set; }
    public bool AutoLock { get; set; }
    public ProjectSettings Settings { get; set; } = new();
    public string MainFloorId { get; set; } = "";
    public List<BuildingModel> Buildings { get; set; } = new();
    public List<ReferenceRule> References { get; set; } = new();
    public List<ZoneModel> Zones { get; set; } = new();

    public static ProjectState CreateDefault()
    {
        var b = new BuildingModel { Id = NewId("building"), Name = "" };
        return new ProjectState
        {
            Buildings = new List<BuildingModel> { b }
        };
    }

    public static string NewId(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(prefix.Length + 13, prefix.Length + 33)];
}

public sealed class ProjectSettings
{
    public ControlSystem System { get; set; } = ControlSystem.Premium;
    public bool SeparateBuildings { get; set; }
    public bool PerFloor { get; set; } = true;
    public HardwareFormat Hardware { get; set; } = HardwareFormat.Kits;
    public int Reserve { get; set; }
    public bool ReserveAddresses { get; set; } = true;
    public bool ReserveCurrent { get; set; } = true;
    public EntryMode EntryMode { get; set; } = EntryMode.Area;
    public EmergencyMode EmergencyMode { get; set; } = EmergencyMode.Dali;
    public double DefaultMountingHeightM { get; set; } = 3.0;
}

public sealed class BuildingModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string MainFloorId { get; set; } = "";
    public List<FloorModel> Floors { get; set; } = new();
}

public sealed class FloorModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string BoundaryHandle { get; set; } = "";
    public string LabelHandle { get; set; } = "";
    public string? ServedFromFloorId { get; set; }
    public bool LocalHardware { get; set; }
    public bool UseGateways { get; set; }
}

public sealed class ZoneModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string BuildingId { get; set; } = "";
    public string ControlFloorId { get; set; } = "";
    public int ColorIndex { get; set; }
    public List<ZoneBoundaryModel> Boundaries { get; set; } = new();
    public ZoneCounts Counts { get; set; } = new();
}

public sealed class ZoneBoundaryModel
{
    public string Id { get; set; } = "";
    public string PolylineHandle { get; set; } = "";
    public string FloorId { get; set; } = "";
}

public sealed class ZoneCounts
{
    public int Luminaires { get; set; }
    public int Emergency { get; set; }
    public int Pb4 { get; set; }
    public List<SensorCount> Sensors { get; set; } = new();
    public int Gear { get; set; }
    public int Controls { get; set; }
    public int CurrentMa { get; set; }
}

public sealed class SensorCount
{
    public string TypeId { get; set; } = "intusense";
    public int Quantity { get; set; }
}

public sealed class ReferenceRule
{
    public string Id { get; set; } = "";
    public string Ref { get; set; } = "";
    public ReferenceKind Kind { get; set; } = ReferenceKind.Luminaire;
    public bool IsDali { get; set; } = true;
    public int DaliQty { get; set; } = 1;
    public bool IsDst { get; set; }
    public bool DstUserEdited { get; set; }
    public string SensorTypeId { get; set; } = "intusense";
    public string SensorProfileId { get; set; } = "sensor-ins-lb";
    public List<string> MatchedHandles { get; set; } = new();
    public List<string> MatchedBlockNames { get; set; } = new();
    public bool AutoMatchText { get; set; } = true;
    [JsonIgnore] public int LastSeenCount { get; set; }
}

public sealed class DetectedDevice
{
    public string Handle { get; set; } = "";
    public Pt2 Position { get; set; }
    public string Ref { get; set; } = "";
    public ReferenceKind Kind { get; set; }
    public int DaliQty { get; set; }
    public bool HasDst { get; set; }
    public string SensorTypeId { get; set; } = "intusense";
    public string SensorProfileId { get; set; } = "sensor-ins-lb";
    public double MountingHeightM { get; set; } = 3.0;
    public bool IsGeneratedSensor { get; set; }
    public bool IsManualAddress { get; set; }
    public ManualAddressKind ManualKind { get; set; }
    public string ManualZoneId { get; set; } = "";
    public int ManualOrder { get; set; }
    public string SourceHandle { get; set; } = "";
    public double RotationRad { get; set; }
}

// AI:bridge-dto mirrors TX Toolkit.html sP/YO JSON schema verbatim (camelCase)
public sealed class HtmlProjectDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("settings")] public HtmlSettingsDto Settings { get; set; } = new();
    [JsonPropertyName("buildings")] public List<HtmlBuildingDto> Buildings { get; set; } = new();
    [JsonPropertyName("mainFloorId")] public string MainFloorId { get; set; } = "";
}

public sealed class HtmlSettingsDto
{
    [JsonPropertyName("system")] public string System { get; set; } = "premium";
    [JsonPropertyName("separateBuildings")] public bool SeparateBuildings { get; set; }
    [JsonPropertyName("perFloor")] public bool PerFloor { get; set; } = true;
    [JsonPropertyName("hardware")] public string Hardware { get; set; } = "kits";
    [JsonPropertyName("reserve")] public int Reserve { get; set; }
    [JsonPropertyName("reserveAddresses")] public bool ReserveAddresses { get; set; } = true;
    [JsonPropertyName("reserveCurrent")] public bool ReserveCurrent { get; set; } = true;
    [JsonPropertyName("entryMode")] public string EntryMode { get; set; } = "floor";
}

public sealed class HtmlBuildingDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("mainFloorId")] public string MainFloorId { get; set; } = "";
    [JsonPropertyName("floors")] public List<HtmlFloorDto> Floors { get; set; } = new();
}

public sealed class HtmlFloorDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("areas")] public List<HtmlAreaDto> Areas { get; set; } = new();
    [JsonPropertyName("servedFromFloorId")] public string? ServedFromFloorId { get; set; }
    [JsonPropertyName("localHardware")] public bool LocalHardware { get; set; }
    [JsonPropertyName("useGateways")] public bool UseGateways { get; set; }
}

public sealed class HtmlAreaDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("cadZone")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CadZone { get; set; }
    [JsonPropertyName("luminaires")] public int Luminaires { get; set; }
    [JsonPropertyName("emergency")] public int Emergency { get; set; }
    [JsonPropertyName("pb4")] public int Pb4 { get; set; }
    [JsonPropertyName("sensors")] public List<HtmlSensorDto> Sensors { get; set; } = new();
}

public sealed class HtmlSensorDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("typeId")] public string TypeId { get; set; } = "intusense";
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
}

// AI:mirrors .llp export envelope in TX Toolkit.html ({app,version,savedAt,project})
public sealed class LlpFileDto
{
    [JsonPropertyName("app")] public string App { get; set; } = "LiveLink Planner";
    [JsonPropertyName("version")] public string Version { get; set; } = "0.0.1";
    [JsonPropertyName("savedAt")] public string SavedAt { get; set; } = "";
    [JsonPropertyName("project")] public HtmlProjectDto Project { get; set; } = new();
}
