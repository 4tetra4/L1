namespace TXToolkit.Core;

public enum DeviceLabelKind
{
    Gear,
    Emergency,
    Pb4,
    Sensor
}

public sealed record PlannedDeviceLabel(
    DeviceLabelKind Kind,
    string ZoneId,
    string SourceHandle,
    Pt2 Position,
    int Address,
    int CurrentMa,
    double MountingHeightM,
    bool IsManualUpdate);

public static class ZoneLabelPlanner
{
    public const double GearOffsetX = 200.0;
    public const double GearOffsetY = -200.0;
    public const double MultiGearPitchX = 115.0;
    public const double EmergencyOffsetX = 400.0;
    public const double EmergencyOffsetY = -200.0;
    public const double Pb4OffsetX = 120.0;
    public const double Pb4OffsetY = -120.0;
    public const double SensorOffsetX = 300.0;
    public const double SensorOffsetY = -300.0;

    // AI:deterministic top-to-bottom (row-bucketed 250mm), left-to-right; gear+EM share 1..64; sensors+PB4 share 1..64; manual appended last
    public static List<PlannedDeviceLabel> PlanZone(string zoneId, IReadOnlyList<DetectedDevice> devices, EmergencyMode emMode)
    {
        var result = new List<PlannedDeviceLabel>();
        static double RowKey(Pt2 p) => -Math.Round(p.Y / 250.0);

        var autoDevices = devices.Where(d => !d.IsManualAddress)
            .OrderBy(d => RowKey(d.Position))
            .ThenBy(d => d.Position.X)
            .ThenBy(d => d.Handle, StringComparer.Ordinal)
            .ToList();

        var manualDevices = devices.Where(d => d.IsManualAddress)
            .OrderBy(d => d.ManualOrder)
            .ThenBy(d => d.Handle, StringComparer.Ordinal)
            .ToList();

        int nextGear = 1;
        int nextInput = 1;

        foreach (var d in autoDevices)
        {
            if (d.Kind == ReferenceKind.Luminaire)
            {
                int qty = Math.Max(0, d.DaliQty);
                for (int i = 0; i < qty; i++)
                {
                    result.Add(new PlannedDeviceLabel(
                        DeviceLabelKind.Gear, zoneId, d.Handle,
                        new Pt2(d.Position.X + GearOffsetX + i * MultiGearPitchX, d.Position.Y + GearOffsetY),
                        nextGear++, Catalog.LuminaireMa, 0, false));
                }
                if (d.HasDst && emMode == EmergencyMode.Dali)
                {
                    double emX = qty <= 1 ? EmergencyOffsetX : Math.Max(EmergencyOffsetX, GearOffsetX + qty * MultiGearPitchX + 15.0);
                    result.Add(new PlannedDeviceLabel(
                        DeviceLabelKind.Emergency, zoneId, d.Handle,
                        new Pt2(d.Position.X + emX, d.Position.Y + EmergencyOffsetY),
                        nextGear++, Catalog.EmergencyMa, 0, false));
                }
            }
            else if (d.Kind == ReferenceKind.Pb4)
            {
                result.Add(new PlannedDeviceLabel(
                    DeviceLabelKind.Pb4, zoneId, d.Handle,
                    new Pt2(d.Position.X + Pb4OffsetX, d.Position.Y + Pb4OffsetY),
                    nextInput++, Catalog.Pb4Ma, 0, false));
            }
            else if (d.Kind == ReferenceKind.Sensor)
            {
                var spec = Catalog.GetSensor(d.SensorTypeId);
                result.Add(new PlannedDeviceLabel(
                    DeviceLabelKind.Sensor, zoneId, d.Handle,
                    new Pt2(d.Position.X + SensorOffsetX, d.Position.Y + SensorOffsetY),
                    nextInput++, spec.CurrentMa, d.MountingHeightM, false));
            }
        }

        foreach (var m in manualDevices)
        {
            var kind = m.ManualKind == ManualAddressKind.Emergency ? DeviceLabelKind.Emergency : DeviceLabelKind.Gear;
            result.Add(new PlannedDeviceLabel(
                kind, zoneId, m.Handle, m.Position,
                nextGear++, Catalog.LuminaireMa, 0, true));
        }

        return result;
    }

    public static int NextAvailableGearAddress(IEnumerable<int> existingGearAddresses)
    {
        var used = new HashSet<int>(existingGearAddresses);
        int n = 1;
        while (used.Contains(n)) n++;
        return n;
    }
}
