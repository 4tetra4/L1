using System.Windows.Controls;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Windows;

namespace TXToolkit.UI;

// AI:shared native right-dockable PaletteSet wrapper (KeepFocus=false, fixed GUID per tool, auto-closes on X/Done/non-allowed commands, keeps latest callback ref)
public sealed class DockablePaletteHost<TControl> where TControl : UserControl
{
    public static readonly string[] BaseAllowedCommands =
    {
        "ZOOM", "PAN", "RTZOOM", "RTPAN", "REGEN", "REGENALL", "REGEN3", "REDRAW", "REDRAWALL",
        "QSAVE", "SAVE", "SAVEAS", "VIEW", "VPORTS", "3DORBIT", "U", "UNDO", "MREDO", "REDO",
        "TXLL_TOGGLECOV", ""
    };

    private readonly Func<TControl> _factory;
    private readonly string _title;
    private readonly string _tabName;
    private readonly Guid _guid;
    private readonly int _minWidth;
    private readonly int _defaultWidth;
    private readonly HashSet<string> _allowedCommands;

    private PaletteSet? _ps;
    private TControl? _ctrl;
    private Document? _boundDoc;
    private CommandEventHandler? _cmdHandler;
    private Action? _onClosed;
    private bool _suppressClose;

    public bool SuspendAutoClose { get; set; }
    public bool IsOpen => _ps is { Visible: true };
    public TControl Control => _ctrl ??= _factory();

    public DockablePaletteHost(Func<TControl> factory, string title, string tabName, Guid guid, int minWidth, int defaultWidth, IEnumerable<string> extraAllowedCommands)
    {
        _factory = factory;
        _title = title;
        _tabName = tabName;
        _guid = guid;
        _minWidth = minWidth;
        _defaultWidth = defaultWidth;
        _allowedCommands = new HashSet<string>(BaseAllowedCommands, StringComparer.OrdinalIgnoreCase);
        foreach (var c in extraAllowedCommands) _allowedCommands.Add(c);
    }

    public void Show(Document doc, Action onClosed, bool preserveDwgFocus = false)
    {
        _onClosed = onClosed;
        EnsureCreated();
        AttachDoc(doc);

        bool wasVisible = _ps!.Visible;
        _suppressClose = true;
        try
        {
            if (!wasVisible)
            {
                _ps.Visible = true;
                try { _ps.Dock = DockSides.Right; } catch { }
            }
            _ps.RolledUp = false;
        }
        finally { _suppressClose = false; }

        if (preserveDwgFocus)
            CadHelpers.ReturnFocusToDrawing(doc);
    }

    public void Close(bool invokeCallback = true)
    {
        DetachDoc();
        SuspendAutoClose = false;
        bool wasVisible = _ps is { Visible: true };
        if (_ps != null && wasVisible)
        {
            _suppressClose = true;
            try { _ps.Visible = false; }
            catch { }
            finally { _suppressClose = false; }
        }
        if (invokeCallback && wasVisible)
        {
            var cb = _onClosed;
            try { cb?.Invoke(); } catch { }
        }
    }

    private void EnsureCreated()
    {
        if (_ps != null) return;
        _ctrl ??= _factory();
        _ps = new PaletteSet(_title, _guid)
        {
            Style = PaletteSetStyles.ShowCloseButton | PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowPropertiesMenu,
            DockEnabled = DockSides.Left | DockSides.Right | DockSides.None,
            KeepFocus = false
        };
        try
        {
            _ps.DeviceIndependentMinimumSize = new System.Drawing.Size(_minWidth, 360);
            _ps.DeviceIndependentSize = new System.Windows.Size(_defaultWidth, 640);
        }
        catch { }
        _ps.AddVisual(_tabName, _ctrl);
        _ps.StateChanged += (_, e) =>
        {
            if (_suppressClose || SuspendAutoClose) return;
            if (e.NewState == StateEventIndex.Hide)
            {
                DetachDoc();
                var cb = _onClosed;
                try { cb?.Invoke(); } catch { }
            }
        };
    }

    private void AttachDoc(Document doc)
    {
        DetachDoc();
        if (doc == null || doc.IsDisposed) return;
        _boundDoc = doc;
        _cmdHandler = (_, e) =>
        {
            if (SuspendAutoClose || !IsOpen) return;
            var cmd = (e.GlobalCommandName ?? "").Trim().TrimStart('_', '.', '\'');
            if (!_allowedCommands.Contains(cmd))
                Close(invokeCallback: true);
        };
        doc.CommandWillStart += _cmdHandler;
    }

    private void DetachDoc()
    {
        if (_boundDoc != null && _cmdHandler != null)
        {
            try
            {
                if (!_boundDoc.IsDisposed) _boundDoc.CommandWillStart -= _cmdHandler;
            }
            catch { }
        }
        _boundDoc = null;
        _cmdHandler = null;
    }
}
