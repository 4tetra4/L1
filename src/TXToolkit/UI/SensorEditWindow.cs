using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using TXToolkit.Core;

namespace TXToolkit.UI;

public sealed record SensorEditResult(string? SensorTypeId, string? ProfileId, double? MountingHeightM);

public static class SensorEditWindow
{
    public static SensorEditResult? Prompt(int selectedCount, string? commonTypeId, string? commonProfileId, double? commonHeightM)
    {
        var w = AcadTheme.CreateWindow($"Edit Sensor{(selectedCount == 1 ? "" : "s")} ({selectedCount} selected)", 450);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(AcadTheme.Label("Leave a field as <keep current> to preserve existing values on mixed selections. Coverage blocks and labels regenerate automatically.", muted: true, size: 11));

        var typeCb = AcadTheme.MakeCombo();
        typeCb.Margin = new Thickness(0, 4, 0, 10);
        var typeIds = new List<string?> { null };
        typeCb.Items.Add("<keep current>");
        foreach (var sp in Catalog.Sensors)
        {
            typeIds.Add(sp.Id);
            typeCb.Items.Add($"{sp.Name} ({sp.CurrentMa} mA)");
        }
        typeCb.SelectedIndex = commonTypeId != null ? Math.Max(0, typeIds.IndexOf(commonTypeId)) : 0;

        var profCb = AcadTheme.MakeCombo();
        profCb.Margin = new Thickness(0, 4, 0, 10);
        var profIds = new List<string?>();

        var mhTb = AcadTheme.Input(commonHeightM.HasValue ? commonHeightM.Value.ToString("0.##", CultureInfo.InvariantCulture) : "", 110, "Mounting height in meters");
        var previewLbl = AcadTheme.Label("", muted: true, size: 11);
        previewLbl.Margin = new Thickness(0, 6, 0, 12);

        void RebuildProfiles()
        {
            profCb.Items.Clear();
            profIds.Clear();
            var selType = typeIds[Math.Max(0, typeCb.SelectedIndex)];
            profIds.Add(null);
            profCb.Items.Add(selType == null ? "<keep current>" : "<default optic>");
            var list = selType != null ? Catalog.GetProfilesForSensor(selType) : Catalog.CoverageProfiles;
            foreach (var p in list)
            {
                profIds.Add(p.Id);
                profCb.Items.Add(p.DisplayName);
            }
            profCb.SelectedIndex = commonProfileId != null && profIds.Contains(commonProfileId) ? profIds.IndexOf(commonProfileId) : 0;
        }

        void UpdatePreview()
        {
            var selType = typeIds[Math.Max(0, typeCb.SelectedIndex)] ?? commonTypeId ?? "intusense";
            var selProf = profCb.SelectedIndex >= 0 && profCb.SelectedIndex < profIds.Count ? profIds[profCb.SelectedIndex] : null;
            var profile = Catalog.GetProfile(selProf ?? commonProfileId, selType);
            var raw = mhTb.Text.Trim().Replace(',', '.');
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double h) && h > 0)
                previewLbl.Text = $"Coverage preview: {SensorCoverage.DescribeCoverage(profile, h)}\nBlue line: Radial coverage | Grey line: Tangential coverage";
            else if (commonHeightM.HasValue)
                previewLbl.Text = $"Coverage preview: {SensorCoverage.DescribeCoverage(profile, commonHeightM.Value)}";
            else
                previewLbl.Text = "Enter a mounting height to preview coverage (or leave blank to keep each sensor's current height).";
        }

        typeCb.SelectionChanged += (_, _) => { commonProfileId = null; RebuildProfiles(); UpdatePreview(); };
        profCb.SelectionChanged += (_, _) => UpdatePreview();
        mhTb.TextChanged += (_, _) => UpdatePreview();

        var l1 = AcadTheme.Label("Sensor type", muted: true, size: 10.5, uppercase: true); l1.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(l1);
        root.Children.Add(typeCb);

        root.Children.Add(AcadTheme.Label("Optic / coverage profile", muted: true, size: 10.5, uppercase: true));
        root.Children.Add(profCb);

        root.Children.Add(AcadTheme.Label("Mounting height (m)", muted: true, size: 10.5, uppercase: true));
        var mhRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        mhRow.Children.Add(mhTb);
        var ul = AcadTheme.Label(commonHeightM.HasValue ? "m" : "m  (blank = keep current)", muted: true, size: 11);
        ul.Margin = new Thickness(8, 0, 0, 0);
        mhRow.Children.Add(ul);
        root.Children.Add(mhRow);
        root.Children.Add(previewLbl);

        RebuildProfiles();
        UpdatePreview();

        double? parsedH = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = AcadTheme.MakeButton("Cancel"); cancel.Margin = new Thickness(0, 0, 8, 0);
        cancel.Click += (_, _) => w.DialogResult = false;
        var ok = AcadTheme.MakeButton("Apply & Regenerate", primary: true); ok.IsDefault = true;
        ok.Click += (_, _) =>
        {
            var raw = mhTb.Text.Trim().Replace(',', '.');
            if (!string.IsNullOrEmpty(raw))
            {
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double h) || h <= 0 || h > 50)
                {
                    PromptDialog.Info("Invalid height", "Enter a height between 0.5 and 50 m (or leave blank to keep current).");
                    return;
                }
                parsedH = h;
            }
            w.DialogResult = true;
        };
        row.Children.Add(cancel); row.Children.Add(ok);
        root.Children.Add(row);
        w.Content = root;

        if (AcadTheme.ShowModal(w) != true) return null;
        var chosenType = typeIds[Math.Max(0, typeCb.SelectedIndex)];
        var chosenProf = profCb.SelectedIndex >= 0 && profCb.SelectedIndex < profIds.Count ? profIds[profCb.SelectedIndex] : null;
        return new SensorEditResult(chosenType, chosenProf, parsedH);
    }
}
