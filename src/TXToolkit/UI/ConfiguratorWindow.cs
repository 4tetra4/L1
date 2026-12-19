using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TXToolkit.Core;

namespace TXToolkit.UI;

// AI:hosts embedded livelink-configurator.html (no header/footer) via WebView2 virtual host + %LOCALAPPDATA% userDataFolder; configures SetLoaderDllFolderPath + probes Edge/WebView2 runtimes
public sealed class ConfiguratorWindow
{
    private Window? _win;
    private WebView2? _wv;
    private bool _ready;
    private string? _pendingJson;
    private Action<HtmlProjectDto>? _onStateChanged;
    private Action<string>? _onCircuitClicked;
    private Action? _onExportExcel;
    private Action? _onExportLlp;

    public bool IsOpen => _win is { IsVisible: true };

    public void Show(
        ProjectState state,
        Action<HtmlProjectDto> onStateChanged,
        Action<string> onCircuitClicked,
        Action? onExportExcel = null,
        Action? onExportLlp = null)
    {
        AssemblyResolver.EnsureInitialized();
        _onStateChanged = onStateChanged;
        _onCircuitClicked = onCircuitClicked;
        _onExportExcel = onExportExcel;
        _onExportLlp = onExportLlp;
        var dtoJson = JsonSerializer.Serialize(LiveLinkCalculator.ToHtmlDto(state));

        if (_win != null && _win.IsVisible)
        {
            PushJson(dtoJson);
            _win.Activate();
            return;
        }

        _ready = false;
        _pendingJson = dtoJson;
        var wa = SystemParameters.WorkArea;
        double winW = wa.Width > 0 ? Math.Clamp(wa.Width * 0.92, 1280, 2100) : 1680;
        double winH = wa.Height > 0 ? Math.Clamp(wa.Height * 0.92, 820, 1280) : 960;
        _win = AcadTheme.CreateWindow("TX Toolkit - LiveLink Configurator", winW, winH, resizable: true);
        _win.MinWidth = 1024;
        _win.MinHeight = 680;
        _win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var host = new Grid { Background = AcadTheme.Current.Bg };
        var loadingPanel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 560,
            Margin = new Thickness(32)
        };
        var loading = AcadTheme.Label("Loading LiveLink Configurator...", muted: true, size: 13);
        loading.TextAlignment = TextAlignment.Center;
        loadingPanel.Children.Add(loading);
        var fallbackBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0),
            Visibility = Visibility.Collapsed
        };
        var retryBtn = AcadTheme.MakeButton("Retry", primary: true);
        retryBtn.Margin = new Thickness(0, 0, 8, 0);
        var llpBtn = AcadTheme.MakeButton("Export .llp for Browser");
        llpBtn.Click += (_, _) => _onExportLlp?.Invoke();
        fallbackBtns.Children.Add(retryBtn);
        fallbackBtns.Children.Add(llpBtn);
        loadingPanel.Children.Add(fallbackBtns);
        host.Children.Add(loadingPanel);

        async Task InitWebViewAsync()
        {
            loading.Text = "Loading LiveLink Configurator...";
            fallbackBtns.Visibility = Visibility.Collapsed;
            try
            {
                if (_wv != null) { host.Children.Remove(_wv); try { _wv.Dispose(); } catch { } }
                _wv = new WebView2 { Visibility = Visibility.Collapsed };
                host.Children.Add(_wv);

                var loaderDir = AssemblyResolver.FindWebView2LoaderFolder();
                if (!string.IsNullOrEmpty(loaderDir))
                {
                    try { CoreWebView2Environment.SetLoaderDllFolderPath(loaderDir); }
                    catch (InvalidOperationException) { /* already loaded by AutoCAD */ }
                }

                var userData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TXToolkit", "WebView2");
                Directory.CreateDirectory(userData);

                CoreWebView2Environment env;
                try
                {
                    env = await CoreWebView2Environment.CreateAsync(null, userData);
                }
                catch (WebView2RuntimeNotFoundException)
                {
                    var browserDir = FindFallbackBrowserFolder();
                    if (string.IsNullOrEmpty(browserDir)) throw;
                    env = await CoreWebView2Environment.CreateAsync(browserDir, userData);
                }

                await _wv.EnsureCoreWebView2Async(env);
                _wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                _wv.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _wv.CoreWebView2.WebMessageReceived += (_, e) => OnWebMessage(e.TryGetWebMessageAsString());

                var resDir = EnsureHtmlOnDisk();
                _wv.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "txtoolkit.local", resDir, CoreWebView2HostResourceAccessKind.Allow);
                _wv.CoreWebView2.Navigate("https://txtoolkit.local/livelink-configurator.html?v=3");
                _wv.Visibility = Visibility.Visible;
                loadingPanel.Visibility = Visibility.Collapsed;
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                loading.Text =
                    "Microsoft Edge WebView2 Runtime was not found on this PC.\n\n" +
                    "Install the Evergreen WebView2 Runtime (x64), or export the project as .llp to open it in a web browser.\n\n" +
                    $"Details: {ex.Message}";
                fallbackBtns.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException != null ? $" | {ex.InnerException.GetType().Name}: {ex.InnerException.Message}" : "";
                loading.Text =
                    $"Could not initialize the embedded LiveLink Configurator ({ex.GetType().Name}).\n\n" +
                    $"{ex.Message}{inner}\n\n" +
                    $"Plugin folder: {AssemblyResolver.PluginDir}\n" +
                    "All CAD tools, Load Scope, Excel export, .llp export, and Wiring diagram export continue to work natively.";
                fallbackBtns.Visibility = Visibility.Visible;
            }
        }

        retryBtn.Click += async (_, _) => await InitWebViewAsync();
        _win.Content = host;
        _win.Loaded += async (_, _) => await InitWebViewAsync();

        _win.Closed += (_, _) =>
        {
            _ready = false;
            try { _wv?.Dispose(); } catch { }
            _wv = null;
            _win = null;
        };

        AcadTheme.ShowModeless(_win);
    }

    private static string? FindFallbackBrowserFolder()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        var rels = new[]
        {
            Path.Combine("Microsoft", "EdgeWebView", "Application"),
            Path.Combine("Microsoft", "Edge", "Application")
        };
        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root)) continue;
            foreach (var rel in rels)
            {
                var appDir = Path.Combine(root, rel);
                if (!Directory.Exists(appDir)) continue;
                try
                {
                    var verDirs = Directory.GetDirectories(appDir)
                        .Select(d => (Dir: d, Name: Path.GetFileName(d)))
                        .Where(x => Version.TryParse(x.Name, out _))
                        .OrderByDescending(x => Version.Parse(x.Name));
                    foreach (var v in verDirs)
                    {
                        if (File.Exists(Path.Combine(v.Dir, "msedgewebview2.exe")) ||
                            File.Exists(Path.Combine(v.Dir, "msedge.exe")))
                            return v.Dir;
                    }
                }
                catch { }
            }
        }
        return null;
    }

    public void PushState(ProjectState state)
    {
        if (!IsOpen) return;
        PushJson(JsonSerializer.Serialize(LiveLinkCalculator.ToHtmlDto(state)));
    }

    private void PushJson(string json)
    {
        _pendingJson = json;
        if (!_ready || _wv?.CoreWebView2 == null) return;
        var literal = JsonSerializer.Serialize(json);
        _win?.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                if (_wv?.CoreWebView2 != null)
                    await _wv.CoreWebView2.ExecuteScriptAsync($"window.TXBridge && window.TXBridge.setProject({literal});");
            }
            catch { }
        });
    }

    private void OnWebMessage(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var type = doc.RootElement.GetProperty("type").GetString();
            switch (type)
            {
                case "ready":
                    _ready = true;
                    if (_pendingJson != null) PushJson(_pendingJson);
                    break;
                case "stateChanged":
                    if (doc.RootElement.TryGetProperty("project", out var projEl))
                    {
                        var dto = JsonSerializer.Deserialize<HtmlProjectDto>(projEl.GetRawText());
                        if (dto != null) _onStateChanged?.Invoke(dto);
                    }
                    break;
                case "circuitClicked":
                    if (doc.RootElement.TryGetProperty("areaId", out var aidEl))
                    {
                        var aid = aidEl.GetString();
                        if (!string.IsNullOrEmpty(aid)) _onCircuitClicked?.Invoke(aid);
                    }
                    break;
                case "exportExcel":
                    _win?.Dispatcher.BeginInvoke(() => _onExportExcel?.Invoke());
                    break;
                case "escape":
                    _win?.Dispatcher.BeginInvoke(() => _win?.Close());
                    break;
            }
        }
        catch { }
    }

    private static string EnsureHtmlOnDisk()
    {
        var bundleRes = Path.Combine(AssemblyResolver.PluginDir, "Resources");
        if (!string.IsNullOrEmpty(AssemblyResolver.PluginDir) &&
            File.Exists(Path.Combine(bundleRes, "livelink-configurator.html")))
            return bundleRes;

        var cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TXToolkit", "WebAssets");
        Directory.CreateDirectory(cacheDir);
        var outPath = Path.Combine(cacheDir, "livelink-configurator.html");
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TXToolkit.Resources.livelink-configurator.html")
            ?? throw new FileNotFoundException("Embedded livelink-configurator.html missing.");
        using var fs = File.Create(outPath);
        s.CopyTo(fs);
        return cacheDir;
    }

    public void Close() => _win?.Close();
}
