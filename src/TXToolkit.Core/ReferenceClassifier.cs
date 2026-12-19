using System.Text.RegularExpressions;

namespace TXToolkit.Core;

public static partial class ReferenceClassifier
{
    private static readonly string[] ExcludedLayerTokens =
    {
        "grid", "axis", "axes", "achse", "raster", "col-grid", "s-grid", "a-grid", "x-grid", "g-grid",
        "defpoints", "viewport", "vport", "title", "border", "tblock", "frame", "hatch",
        "lighting controls - trilux", "pir coverage", "tx-ll", "ashade"
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "UP","DN","WC","OK","NO","OR","IN","ON","OF","TO","BY","AT","IS","IT","AS","AN","IF","SO","DO",
        "MM","CM","KM","M2","M3","SQ","KW","KV","VA","HZ","DB","AC","DC","PH","PF","LM","LX","CD",
        "EQ","TYP","NTS","REV","DWG","MIN","MAX","QTY","REF","TOC","YES","TBC","TBD","TBN","N/A","NA",
        "FFL","SSL","SFL","TOC","CL","FL","GL","RL","EL","IL","BL","TL","DL","SL","WH","CH","MH",
        "UK","GB","DE","EU","US","NR","ID","NO.","ALL","AND","THE","FOR","NOT","NEW","OLD","END",
        "LED","RAL","IP20","IP40","IP44","IP50","IP54","IP65","IP66","IP67","IP68","IK08","IK10",
        "CAT5","CAT6","DALI","KNX","DMX","BMS","CCTV","HVAC","FIRE","DATA","FUSE","DIST","PIPE","DUCT",
        "WALL","DOOR","LIFT","ROOM","HALL","ROOF","AREA","ZONE","NOTE","SPEC","PLAN","VOID","CORE",
        "STAIR","PLANT","STORE","RISER","LOBBY","STAFF","MALE","FEMALE","OFFICE","KITCHEN","TOILET",
        "NORTH","SOUTH","EAST","WEST","LEVEL","FLOOR","GRID","AXIS","SCALE","DATE","SHEET","TITLE",
        "SECTION","DETAIL","ELEV","VIEW","KEY","LEGEND","NOTES","CLIENT","PROJECT","ISSUE","DRAFT",
        "FINAL","CHECK","DRAWN","SPARE","FEED","LIVE","NEUTRAL","EARTH","SWITCH","SOCKET","PANEL",
        "A0","A1S","A2S","A3S","A4S","C10","C16","B10","B16","B20","B32","B6","C6"
    };

    [GeneratedRegex(@"^[A-Z]{1,4}\d{0,3}[A-Z]?(?:[/\-](?:E|EM|EM3|EM1|DST|D|C|W|S|B|G|H|L|R|\d{1,2}|[A-Z]{1,2}\d?))?$", RegexOptions.Compiled)]
    private static partial Regex RefShapeRx();

    [GeneratedRegex(@"^(?:EX|EXT)\d*[A-Z]?$", RegexOptions.Compiled)]
    private static partial Regex ExteriorRx();

    [GeneratedRegex(@"^(?:E\d+[A-Z]?|EM\d*[A-Z]?|EXIT\d*|EMERG\d*|ES\d+|EB\d+|EL\d+|SE\d+|FE\d+)$", RegexOptions.Compiled)]
    private static partial Regex StandaloneEmRx();

    [GeneratedRegex(@"^(?:.+[/\-](?:E|EM|EM1|EM3|DST)|[ABCFGJKLMNPQRTUVWXYZ]E|[A-Z]{1,2}\d+E)$", RegexOptions.Compiled)]
    private static partial Regex CombinedEmRx();

    [GeneratedRegex(@"^(?:PIR|PS|PD|PD4|PD4N|PD4G|OS|OCC|SEN|SENS|SENSOR|DET|MWS|INTUSENSE|QUATTRO|IS345|IS3360|IR4360|DUALHF|SENSOTEC|PC)\d*[A-Z]?$", RegexOptions.Compiled)]
    private static partial Regex SensorRx();

    [GeneratedRegex(@"^(?:PB4|LLPB4)\d*$", RegexOptions.Compiled)]
    private static partial Regex Pb4Rx();

    [GeneratedRegex(@"^MTEXT|^\\|\\[A-Za-z][^;]*;|[{}]|\\P", RegexOptions.Compiled)]
    private static partial Regex MTextFormatRx();

    public static bool IsExcludedLayer(string? layerName)
    {
        if (string.IsNullOrWhiteSpace(layerName)) return false;
        var low = layerName.ToLowerInvariant();
        foreach (var tok in ExcludedLayerTokens)
        {
            if (low.Contains(tok, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public static string CleanText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = MTextFormatRx().Replace(raw, " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.ToUpperInvariant();
    }

    public static bool IsCandidateRef(string? raw, out string normalized)
    {
        normalized = CleanText(raw);
        if (normalized.Length < 2 || normalized.Length > 10) return false;
        if (normalized.Contains(' ')) return false;
        if (StopWords.Contains(normalized)) return false;
        if (!normalized.Any(char.IsLetter)) return false;
        if (!RefShapeRx().IsMatch(normalized)) return false;
        // AI:reject plain 3-4 letter words with no digits unless known sensor/PB4/EXIT/BE
        bool hasDigit = normalized.Any(char.IsDigit);
        bool hasSlash = normalized.Contains('/') || normalized.Contains('-');
        if (!hasDigit && !hasSlash && !SensorRx().IsMatch(normalized) && !Pb4Rx().IsMatch(normalized) &&
            !StandaloneEmRx().IsMatch(normalized) && !CombinedEmRx().IsMatch(normalized))
            return false;
        return true;
    }

    public static bool IsSuspectedExterior(string normalized) =>
        ExteriorRx().IsMatch(normalized) && !normalized.Contains("/E") && !normalized.Contains("-E");

    public static bool IsSuspectedStandaloneEmergency(string normalized) =>
        !IsSuspectedExterior(normalized) && StandaloneEmRx().IsMatch(normalized);

    public static bool IsSuspectedCombinedEmergency(string normalized) =>
        !IsSuspectedExterior(normalized) && !IsSuspectedStandaloneEmergency(normalized) && CombinedEmRx().IsMatch(normalized);

    public static bool IsSuspectedEmergency(string normalized) =>
        IsSuspectedStandaloneEmergency(normalized) || IsSuspectedCombinedEmergency(normalized);

    public static ReferenceRule Classify(string rawRef, EmergencyMode emMode)
    {
        var norm = CleanText(rawRef);
        var rule = new ReferenceRule
        {
            Id = ProjectState.NewId("ref"),
            Ref = norm,
            AutoMatchText = true
        };

        if (Pb4Rx().IsMatch(norm))
        {
            rule.Kind = ReferenceKind.Pb4;
            rule.IsDali = true;
            rule.DaliQty = 1;
            return rule;
        }

        if (SensorRx().IsMatch(norm))
        {
            rule.Kind = ReferenceKind.Sensor;
            rule.IsDali = true;
            rule.DaliQty = 1;
            rule.SensorTypeId = GuessSensorType(norm);
            rule.SensorProfileId = Catalog.GetSensor(rule.SensorTypeId).DefaultProfileId;
            return rule;
        }

        rule.Kind = ReferenceKind.Luminaire;
        if (IsSuspectedStandaloneEmergency(norm))
        {
            rule.IsDali = false;
            rule.DaliQty = 1;
            rule.IsDst = emMode == EmergencyMode.Dali;
        }
        else if (IsSuspectedCombinedEmergency(norm))
        {
            rule.IsDali = true;
            rule.DaliQty = 1;
            rule.IsDst = emMode == EmergencyMode.Dali;
        }
        else
        {
            rule.IsDali = true;
            rule.DaliQty = 1;
            rule.IsDst = false;
        }
        return rule;
    }

    public static string GuessSensorType(string norm)
    {
        if (norm.Contains("QUATTRO")) return "quattro";
        if (norm.Contains("IS345")) return norm.Contains("MX") || norm.Contains("HB") ? "is345-mx" : "is345";
        if (norm.Contains("IS3360")) return "is3360";
        if (norm.Contains("IR4360")) return "ir4360";
        if (norm.Contains("DUALHF")) return "dual-hf";
        if (norm.Contains("PD4N")) return "beg-pd4n";
        if (norm.Contains("PD4G")) return "beg-pd4g";
        if (norm.Contains("SENSOTEC")) return norm.Contains("HF") ? "sensotec-hf" : "sensotec-pir";
        return "intusense";
    }

    public static void ApplyEmergencyModeToggle(List<ReferenceRule> rules, EmergencyMode newMode)
    {
        foreach (var r in rules)
        {
            if (r.Kind != ReferenceKind.Luminaire) continue;
            if (newMode == EmergencyMode.Dali && !r.DstUserEdited && IsSuspectedEmergency(r.Ref))
                r.IsDst = true;
        }
    }

    public static void SortAlphabetically(List<ReferenceRule> rules) =>
        rules.Sort((a, b) => string.Compare(a.Ref, b.Ref, StringComparison.OrdinalIgnoreCase));
}
