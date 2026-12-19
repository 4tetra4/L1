namespace TXToolkit.UI;

public enum WiringExportTarget
{
    None,
    SaveDxf,
    PlaceInDrawing
}

public static class WiringExportWindow
{
    public static WiringExportTarget Prompt()
    {
        return PromptDialog.Choice("Wiring Diagram Export",
            "How would you like to export the LiveLink Premium wiring schematic?\nAll elements are placed on a single layer 'Lighting controls - TRILUX' preserving original component colours.",
            new (WiringExportTarget, string, string?)[]
            {
                (WiringExportTarget.PlaceInDrawing, "Place in current drawing", "Pick an insertion point in the active AutoCAD drawing (with live preview)."),
                (WiringExportTarget.SaveDxf, "Save as DXF file", "Export a standalone A3-ready AutoCAD DXF schematic file.")
            });
    }
}
