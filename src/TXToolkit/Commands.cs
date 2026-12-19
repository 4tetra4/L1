using Autodesk.AutoCAD.Runtime;
using TXToolkit.Ribbon;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(TXToolkit.Commands))]

namespace TXToolkit;

public sealed class Commands
{
    private static Autodesk.AutoCAD.ApplicationServices.Document? Doc => AcadApp.DocumentManager.MdiActiveDocument;

    [CommandMethod("TXLL_SETUP", CommandFlags.Modal)]
    public void Setup() { if (Doc is { } d) LiveLinkService.Instance.RunSetup(d); }

    [CommandMethod("TXLL_REFS", CommandFlags.Modal)]
    public void References() { if (Doc is { } d) LiveLinkService.Instance.OpenReferences(d); }

    [CommandMethod("TXLL_PICKREF", CommandFlags.Modal)]
    public void PickRef() { if (Doc is { } d) LiveLinkService.Instance.RunPickForReference(d); }

    [CommandMethod("TXLL_FLOORS", CommandFlags.Modal)]
    public void Floors() { if (Doc is { } d) LiveLinkService.Instance.OpenFloors(d); }

    [CommandMethod("TXLL_ADDFLOOR", CommandFlags.Modal)]
    public void AddFloor() { if (Doc is { } d) LiveLinkService.Instance.RunAddFloorCommand(d); }

    [CommandMethod("TXLL_REDRAWFLOOR", CommandFlags.Modal)]
    public void RedrawFloor() { if (Doc is { } d) LiveLinkService.Instance.RunRedrawFloorCommand(d); }

    [CommandMethod("TXLL_ZONES", CommandFlags.Modal)]
    public void Zones() { if (Doc is { } d) LiveLinkService.Instance.OpenZones(d); }

    [CommandMethod("TXLL_DRAWZONE", CommandFlags.Modal)]
    public void DrawZone() { if (Doc is { } d) LiveLinkService.Instance.RunDrawZoneCommand(d); }

    [CommandMethod("TXLL_MANADDR", CommandFlags.Modal)]
    public void ManualAddress() { if (Doc is { } d) LiveLinkService.Instance.OpenManualAddress(d); }

    [CommandMethod("TXLL_MANADDR_PLACE", CommandFlags.Modal)]
    public void ManualAddressPlace() { if (Doc is { } d) LiveLinkService.Instance.RunManualAddressPlacement(d); }

    [CommandMethod("TXLL_PB4", CommandFlags.Modal)]
    public void Pb4() { if (Doc is { } d) LiveLinkService.Instance.RunPb4Placement(d); }

    [CommandMethod("TXLL_SENSORCOV", CommandFlags.Modal | CommandFlags.UsePickSet)]
    public void SensorCoverage() { if (Doc is { } d) LiveLinkService.Instance.RunSensorCoverage(d); }

    [CommandMethod("TXLL_TOGGLECOV", CommandFlags.Modal)]
    public void ToggleCoverage() { if (Doc is { } d) LiveLinkService.Instance.ToggleCoverageVisible(d); }

    [CommandMethod("TXLL_LABEL", CommandFlags.Modal)]
    public void Label() { if (Doc is { } d) LiveLinkService.Instance.RunLabelRegeneration(d); }

    [CommandMethod("TXLL_CONFIG", CommandFlags.Modal)]
    public void Configurator() { if (Doc is { } d) LiveLinkService.Instance.OpenConfigurator(d); }

    [CommandMethod("TXLL_EXCEL", CommandFlags.Modal)]
    public void ExcelExport() { if (Doc is { } d) LiveLinkService.Instance.RunExcelExport(d); }

    [CommandMethod("TXLL_WIRING", CommandFlags.Modal)]
    public void WiringExport() { if (Doc is { } d) LiveLinkService.Instance.RunWiringExport(d); }

    [CommandMethod("TXLL_LLP", CommandFlags.Modal)]
    public void LlpExport() { if (Doc is { } d) LiveLinkService.Instance.RunLlpExport(d); }

    [CommandMethod("TXLL_RIBBON", CommandFlags.Modal)]
    public void RebuildRibbon() => RibbonBuilder.BuildOrRefresh();
}
