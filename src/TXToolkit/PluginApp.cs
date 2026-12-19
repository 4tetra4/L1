using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Windows;
using TXToolkit.Ribbon;
using TXToolkit.UI;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(TXToolkit.PluginApp))]

namespace TXToolkit;

public sealed class PluginApp : IExtensionApplication
{
    public void Initialize()
    {
        AssemblyResolver.EnsureInitialized();
        AssemblyResolver.HookCoreAssembly();

        ComponentManager.ItemInitialized += OnRibbonItemInitialized;
        AcadApp.Idle += OnAppIdle;
        AcadApp.SystemVariableChanged += OnSysVarChanged;
        AcadApp.DocumentManager.DocumentCreated += OnDocCreated;
        AcadApp.DocumentManager.DocumentActivated += OnDocActivated;

        TryBuildRibbon();
        foreach (Document d in AcadApp.DocumentManager)
            LiveLinkService.Instance.AttachDocument(d);
    }

    public void Terminate()
    {
        try { ComponentManager.ItemInitialized -= OnRibbonItemInitialized; } catch { }
        try { AcadApp.Idle -= OnAppIdle; } catch { }
        try { AcadApp.SystemVariableChanged -= OnSysVarChanged; } catch { }
        try { AcadApp.DocumentManager.DocumentCreated -= OnDocCreated; } catch { }
        try { AcadApp.DocumentManager.DocumentActivated -= OnDocActivated; } catch { }
        try { LiveLinkService.Instance.Shutdown(); } catch { }
    }

    private static void OnDocCreated(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document != null) LiveLinkService.Instance.AttachDocument(e.Document);
    }

    private static void OnDocActivated(object? sender, DocumentCollectionEventArgs e)
    {
        LiveLinkService.Instance.OnDocumentActivated(e.Document);
    }

    private static void OnRibbonItemInitialized(object? sender, RibbonItemEventArgs e)
    {
        if (ComponentManager.Ribbon != null)
        {
            ComponentManager.ItemInitialized -= OnRibbonItemInitialized;
            TryBuildRibbon();
        }
    }

    private static void OnAppIdle(object? sender, EventArgs e)
    {
        try
        {
            if (ComponentManager.Ribbon != null && ComponentManager.Ribbon.FindTab(Constants.RibbonTabId) == null)
                TryBuildRibbon();
            LiveLinkService.Instance.OnIdle();
        }
        catch { }
    }

    private static void OnSysVarChanged(object sender, SystemVariableChangedEventArgs e)
    {
        try
        {
            var name = e.Name?.ToUpperInvariant();
            if (name == "COLORTHEME")
            {
                AcadTheme.NotifyChanged();
                RibbonBuilder.RefreshIcons();
            }
            else if (name == "WSCURRENT")
            {
                TryBuildRibbon();
            }
        }
        catch { }
    }

    private static void TryBuildRibbon()
    {
        try { RibbonBuilder.BuildOrRefresh(); } catch { }
    }
}
