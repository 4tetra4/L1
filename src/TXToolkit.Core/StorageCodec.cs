using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TXToolkit.Core;

public static class StorageCodec
{
    public const int ChunkSize = 180;
    public const string TagPrefix = "TXTK";

    // AI:JavaScriptEncoder.Default escapes non-ASCII to \uXXXX so every DxfCode.Text chunk stays 7-bit ASCII <=180B (AutoCAD 2018-2027 safe)
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.Default,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static List<string> EncodeProjectChunks(ProjectState state)
    {
        var json = JsonSerializer.Serialize(state, JsonOpts);
        var chunks = new List<string>((json.Length + ChunkSize - 1) / ChunkSize);
        for (int i = 0; i < json.Length; i += ChunkSize)
            chunks.Add(json.Substring(i, Math.Min(ChunkSize, json.Length - i)));
        return chunks;
    }

    public static ProjectState? DecodeProjectChunks(IEnumerable<string> chunks)
    {
        var json = string.Concat(chunks);
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonSerializer.Deserialize<ProjectState>(json, JsonOpts);
    }

    public static string MakeZoneTag(string zoneId, string boundaryId) => $"{TagPrefix}|ZONE|{zoneId}|{boundaryId}";
    public static string MakeFloorTag(string floorId) => $"{TagPrefix}|FLOOR|{floorId}";
    public static string MakeFloorLabelTag(string floorId) => $"{TagPrefix}|FLOORLBL|{floorId}";
    public static string MakePb4Tag(string id) => $"{TagPrefix}|PB4|{id}";
    public static string MakeSensorTag(string id, string sensorTypeId, string profileId, double mh, string sourceHandle) =>
        $"{TagPrefix}|SENSOR|{id}|{sensorTypeId}|{profileId}|{mh.ToString("0.###", CultureInfo.InvariantCulture)}|{sourceHandle}";
    public static string MakeManualAddrTag(string id, ManualAddressKind kind, string zoneId, int order) =>
        $"{TagPrefix}|MANADDR|{id}|{(kind == ManualAddressKind.Emergency ? "E" : "G")}|{zoneId}|{order}";
    public static string MakeLabelTag(string kind, string zoneId, string sourceHandle) =>
        $"{TagPrefix}|LBL|{kind}|{zoneId}|{sourceHandle}";
    public static string MakeWiringTag(string id) => $"{TagPrefix}|WIRING|{id}";

    public static bool TryParseTag(string? raw, out string[] parts)
    {
        parts = Array.Empty<string>();
        if (string.IsNullOrEmpty(raw)) return false;
        var sp = raw.Split('|');
        if (sp.Length < 3 || sp[0] != TagPrefix) return false;
        parts = sp;
        return true;
    }
}
