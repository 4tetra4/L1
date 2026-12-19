using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace TXToolkit;

// AI:registers managed + unmanaged DLL probing across Default ALC, plugin ALC, TXToolkit.Core ALC, and AppDomain.AssemblyResolve before AutoCAD runs any command (fixes ClosedXML & WebView2Loader under AutoCAD 2027's non-default ALC)
internal static class AssemblyResolver
{
    private static int _initialized;
    private static readonly object _alcLock = new();
    private static readonly HashSet<AssemblyLoadContext> _hookedAlcs = new();
    private static readonly ThreadLocal<HashSet<string>> _inProgress = new(() => new(StringComparer.OrdinalIgnoreCase));
    private static AssemblyDependencyResolver? _depResolver;

    public static string PluginDir { get; private set; } = "";

    private static readonly string[] HostPrefixes =
    {
        "AcCoreMgd", "AcDbMgd", "AcMgd", "AcWindows", "AdWindows", "AcCui", "AcDx", "AcMr", "AcTcMgd", "AcSeamless", "Autodesk.AutoCAD"
    };

#pragma warning disable CA2255 // AI:AutoCAD loads TXToolkit.dll as an application plugin; ModuleInitializer ensures dependency resolver runs before any command/JIT
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void EnsureInitialized()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0) return;

        var loc = typeof(AssemblyResolver).Assembly.Location;
        PluginDir = !string.IsNullOrEmpty(loc) ? Path.GetDirectoryName(loc) ?? "" : "";
        if (string.IsNullOrEmpty(PluginDir) || !Directory.Exists(PluginDir))
        {
            var fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk", "ApplicationPlugins", "TXToolkit.bundle", "Contents");
            if (Directory.Exists(fallback)) PluginDir = fallback;
        }

        if (!string.IsNullOrEmpty(loc) && File.Exists(loc))
        {
            try { _depResolver = new AssemblyDependencyResolver(loc); } catch { }
        }

        HookAlc(AssemblyLoadContext.Default);
        HookAlc(AssemblyLoadContext.GetLoadContext(typeof(AssemblyResolver).Assembly));
        AppDomain.CurrentDomain.AssemblyResolve += OnAppDomainAssemblyResolve;
        AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoaded;

        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                var n = loaded.GetName().Name;
                if (string.Equals(n, "TXToolkit.Core", StringComparison.OrdinalIgnoreCase))
                    HookAlc(AssemblyLoadContext.GetLoadContext(loaded));
                else if (string.Equals(n, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
                    TryHookWebView2Native(loaded);
            }
            catch { }
        }
    }

    public static void HookCoreAssembly()
    {
        try { HookAlc(AssemblyLoadContext.GetLoadContext(typeof(TXToolkit.Core.ProjectState).Assembly)); } catch { }
    }

    private static void HookAlc(AssemblyLoadContext? alc)
    {
        if (alc == null) return;
        lock (_alcLock)
        {
            if (!_hookedAlcs.Add(alc)) return;
            alc.Resolving += ResolveManaged;
            alc.ResolvingUnmanagedDll += ResolveUnmanaged;
        }
    }

    private static void OnAssemblyLoaded(object? sender, AssemblyLoadEventArgs args)
    {
        try
        {
            var asm = args.LoadedAssembly;
            var n = asm.GetName().Name;
            bool inPluginDir = !asm.IsDynamic && !string.IsNullOrEmpty(PluginDir) &&
                               !string.IsNullOrEmpty(asm.Location) &&
                               asm.Location.StartsWith(PluginDir, StringComparison.OrdinalIgnoreCase);
            if (inPluginDir ||
                string.Equals(n, "TXToolkit.Core", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "ClosedXML", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "DocumentFormat.OpenXml", StringComparison.OrdinalIgnoreCase))
                HookAlc(AssemblyLoadContext.GetLoadContext(asm));
            if (string.Equals(n, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
                TryHookWebView2Native(asm);
        }
        catch { }
    }

    private static bool IsHostAssembly(string simpleName)
    {
        foreach (var p in HostPrefixes)
            if (simpleName.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                simpleName.StartsWith(p + ".", StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static string? FindManagedPath(AssemblyName name)
    {
        if (string.IsNullOrEmpty(name.Name) || IsHostAssembly(name.Name)) return null;
        if (name.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;

        try
        {
            var resolved = _depResolver?.ResolveAssemblyToPath(name);
            if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved)) return resolved;
        }
        catch { }

        if (!string.IsNullOrEmpty(PluginDir))
        {
            var direct = Path.Combine(PluginDir, name.Name + ".dll");
            if (File.Exists(direct)) return direct;
        }
        return null;
    }

    private static Assembly? ResolveManaged(AssemblyLoadContext alc, AssemblyName name)
    {
        var key = name.Name;
        if (string.IsNullOrEmpty(key) || IsHostAssembly(key)) return null;
        var guard = _inProgress.Value!;
        if (!guard.Add(key)) return null;
        try
        {
            // Reuse if already loaded in the same ALC
            foreach (var a in alc.Assemblies)
                if (string.Equals(a.GetName().Name, key, StringComparison.OrdinalIgnoreCase))
                    return a;

            var path = FindManagedPath(name);
            if (path == null) return null;
            var loaded = alc.LoadFromAssemblyPath(path);
            if (string.Equals(key, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
                TryHookWebView2Native(loaded);
            return loaded;
        }
        catch { return null; }
        finally { guard.Remove(key); }
    }

    private static Assembly? OnAppDomainAssemblyResolve(object? sender, ResolveEventArgs args)
    {
        try
        {
            var an = new AssemblyName(args.Name);
            var targetAlc = (args.RequestingAssembly != null
                ? AssemblyLoadContext.GetLoadContext(args.RequestingAssembly)
                : null) ?? AssemblyLoadContext.GetLoadContext(typeof(AssemblyResolver).Assembly) ?? AssemblyLoadContext.Default;
            return ResolveManaged(targetAlc, an);
        }
        catch { return null; }
    }

    public static string? FindWebView2LoaderFolder()
    {
        if (string.IsNullOrEmpty(PluginDir)) return null;
        var nativeSub = Path.Combine(PluginDir, "runtimes", "win-x64", "native");
        if (File.Exists(Path.Combine(nativeSub, "WebView2Loader.dll"))) return nativeSub;
        if (File.Exists(Path.Combine(PluginDir, "WebView2Loader.dll"))) return PluginDir;
        return null;
    }

    public static string? FindNativePath(string libraryName)
    {
        if (string.IsNullOrEmpty(libraryName) || string.IsNullOrEmpty(PluginDir)) return null;
        string file = libraryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? libraryName : libraryName + ".dll";
        var candidates = new[]
        {
            Path.Combine(PluginDir, "runtimes", "win-x64", "native", file),
            Path.Combine(PluginDir, file)
        };
        foreach (var c in candidates)
            if (File.Exists(c)) return c;
        try
        {
            var resolved = _depResolver?.ResolveUnmanagedDllToPath(libraryName);
            if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved)) return resolved;
        }
        catch { }
        return null;
    }

    private static IntPtr ResolveUnmanaged(Assembly assembly, string unmanagedDllName)
    {
        var path = FindNativePath(unmanagedDllName);
        if (path != null && NativeLibrary.TryLoad(path, out var handle))
            return handle;
        return IntPtr.Zero;
    }

    private static void TryHookWebView2Native(Assembly wvAsm)
    {
        try
        {
            NativeLibrary.SetDllImportResolver(wvAsm, (name, asm, path) =>
            {
                if (name.Contains("WebView2Loader", StringComparison.OrdinalIgnoreCase))
                {
                    // Prefer already-loaded WebView2Loader if AutoCAD host already initialized it
                    var existing = GetModuleHandle("WebView2Loader.dll");
                    if (existing != IntPtr.Zero) return existing;
                    var p = FindNativePath("WebView2Loader.dll");
                    if (p != null && NativeLibrary.TryLoad(p, out var h)) return h;
                }
                return IntPtr.Zero;
            });
        }
        catch { }
    }

    private static readonly object _excelLock = new();
    private static IsolatedExcelAlc? _excelAlc;
    private static MethodInfo? _excelExportMethod;

    // AI:isolated ALC overrides Load() BEFORE Default/TPA so AutoCAD's bundled older ClosedXML & DocumentFormat.OpenXml cannot shadow plugin 0.105.1 / 3.1.1
    private sealed class IsolatedExcelAlc(string dir) : AssemblyLoadContext("TXToolkit.Excel", isCollectible: false)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var n = assemblyName.Name;
            if (string.IsNullOrEmpty(n) || n.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) || IsHostAssembly(n))
                return null;
            var candidate = Path.Combine(dir, n + ".dll");
            if (File.Exists(candidate))
                return LoadFromAssemblyPath(candidate);
            return null;
        }
    }

    public static void ExportExcelIsolated(string stateJson, string outputPath)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(PluginDir) || !Directory.Exists(PluginDir))
            throw new DirectoryNotFoundException($"Plugin folder not found: '{PluginDir}'.");

        var corePath = Path.Combine(PluginDir, "TXToolkit.Core.dll");
        var cxmlPath = Path.Combine(PluginDir, "ClosedXML.dll");
        if (!File.Exists(cxmlPath))
            throw new FileNotFoundException($"ClosedXML.dll is missing from '{PluginDir}'. Re-run Install-TXToolkit.bat to copy the full TXToolkit.bundle.", cxmlPath);

        MethodInfo exportMethod;
        lock (_excelLock)
        {
            if (_excelExportMethod == null)
            {
                _excelAlc = new IsolatedExcelAlc(PluginDir);
                var coreAsm = _excelAlc.LoadFromAssemblyPath(corePath);
                var expType = coreAsm.GetType("TXToolkit.Core.ExcelExporter", throwOnError: true)!;
                _excelExportMethod = expType.GetMethod("ExportBytesFromJson", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) })
                    ?? throw new MissingMethodException("TXToolkit.Core.ExcelExporter.ExportBytesFromJson");
            }
            exportMethod = _excelExportMethod;
        }

        try
        {
            var bytes = (byte[])exportMethod.Invoke(null, new object[] { stateJson })!;
            File.WriteAllBytes(outputPath, bytes);
        }
        catch (TargetInvocationException tie) when (tie.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);
}
