namespace TXToolkit;

public static class Constants
{
    public const string PluginName = "TX Toolkit";
    public const string RibbonTabId = "TXTK_TAB_MAIN";
    public const string RibbonTabTitle = "TX Toolkit";

    public const string DefaultLayer = "Lighting controls - TRILUX";
    public const string FloorsLayer = "Lighting controls - TRILUX - Floors";
    public const string PirCoverageLayer = "PIR coverage";

    public static readonly string[] ManagedLayers = { DefaultLayer, FloorsLayer, PirCoverageLayer };

    public const string RegAppName = "TXTK_LL";
    public const string NodDictName = "TXTK_LIVELINK";
    public const string NodProjectKey = "PROJECT_JSON";

    public const string ArialStyleName = "TX_ARIAL";
    public const string Cat6LinetypeName = "CAT6_DASHED";

    public const string BlockPb4 = "TX_LL_PB4";
    public const string BlockLblGear = "TX_LL_LBL_GEAR";
    public const string BlockLblEm = "TX_LL_LBL_EM";
    public const string BlockLblPb4 = "TX_LL_LBL_PB4";
    public const string BlockLblSensor = "TX_LL_LBL_SENSOR";
    public const string BlockWiring = "TX_LL_WIRING_SCHEMATIC";

    public const short AciGear = 30;
    public const short AciPb4 = 250;
    public const short AciSensor = 150;
    public const short AciCoverageRadial = 150;
    public const short AciCoverageTan = 251;
    public const short AciCoverageTanSquare = 250;
    public const short AciFloor = 140;
    public const short AciWhite = 7;

    // AI:30% transparency = 70% opacity -> alpha 179 (0=invisible, 255=opaque)
    public const byte FloorLabelAlpha = 179;

    public static readonly (byte R, byte G, byte B) RgbEmergency = (0, 130, 60);
    public static readonly (byte R, byte G, byte B) RgbWhite = (255, 255, 255);
    public static readonly (byte R, byte G, byte B) RgbSquareTan = (48, 48, 48);
    public static readonly (byte R, byte G, byte B) RgbZoneMaskBg = (30, 33, 38);
    public static readonly (byte R, byte G, byte B) RgbZoneFrame = (78, 84, 94);
    public static readonly (byte R, byte G, byte B) RgbBrandRed = (230, 0, 34);

    public const double ZoneLineWidthMm = 35.0;
    public const double FloorLineWidthMm = 50.0;
    public const double LabelCircleRadiusMm = 50.0;
    public const double Pb4SizeMm = 200.0;
    public const double Pb4CornerRadiusMm = 30.0;
    public const double Pb4TextHeightMm = 52.0;
    public const double SensorLabelWidthMm = 360.0;
    public const double SensorLabelHeightMm = 128.0;
    public const double SensorLabelCornerMm = 22.0;
    public const double SensorBodyOuterRadiusMm = 50.0;
    public const double SensorBodyInnerRadiusMm = 12.5;
}
