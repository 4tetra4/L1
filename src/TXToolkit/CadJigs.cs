using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using TXToolkit.Core;
using AcadPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace TXToolkit;

public sealed class RectJig : DrawJig
{
    private readonly Point3d _p0;
    private readonly string _prompt;
    private readonly Action<Pt2, Pt2>? _onMove;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private long _lastMs = -100;
    public short LiveAciColor { get; set; }
    public Point3d Corner { get; private set; }
    public string? ChosenKeyword { get; private set; }
    private readonly string[] _keywords;

    public RectJig(Point3d p0, string prompt, short aciColor, Action<Pt2, Pt2>? onMove = null, params string[] keywords)
    {
        _p0 = p0;
        Corner = p0;
        _prompt = prompt;
        LiveAciColor = aciColor;
        _onMove = onMove;
        _keywords = keywords;
    }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        var opts = new JigPromptPointOptions("\n" + _prompt)
        {
            BasePoint = _p0,
            UseBasePoint = true,
            UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted
        };
        foreach (var kw in _keywords) opts.Keywords.Add(kw);
        var res = prompts.AcquirePoint(opts);
        if (res.Status == PromptStatus.Keyword)
        {
            ChosenKeyword = res.StringResult;
            return SamplerStatus.OK;
        }
        if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;
        if (res.Value.DistanceTo(Corner) < 1e-2) return SamplerStatus.NoChange;
        Corner = res.Value;
        if (_onMove != null && _sw.ElapsedMilliseconds - _lastMs >= 45)
        {
            _lastMs = _sw.ElapsedMilliseconds;
            _onMove(new Pt2(_p0.X, _p0.Y), new Pt2(Corner.X, Corner.Y));
        }
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        var pts = new Point3dCollection
        {
            new(_p0.X, _p0.Y, 0),
            new(Corner.X, _p0.Y, 0),
            new(Corner.X, Corner.Y, 0),
            new(_p0.X, Corner.Y, 0),
            new(_p0.X, _p0.Y, 0)
        };
        draw.SubEntityTraits.Color = LiveAciColor;
        draw.Geometry.Polyline(pts, Vector3d.ZAxis, IntPtr.Zero);
        return true;
    }
}

public sealed class PolyVertexJig : DrawJig
{
    private readonly List<Point3d> _pts;
    private readonly string _prompt;
    private readonly short _aciColor;
    private readonly Action<List<Pt2>>? _onMove;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private long _lastMs = -100;
    public Point3d Current { get; private set; }
    public string? Keyword { get; private set; }

    public PolyVertexJig(List<Point3d> pts, string prompt, short aciColor, Action<List<Pt2>>? onMove)
    {
        _pts = pts;
        Current = pts[^1];
        _prompt = prompt;
        _aciColor = aciColor;
        _onMove = onMove;
    }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        var opts = new JigPromptPointOptions("\n" + _prompt)
        {
            BasePoint = _pts[^1],
            UseBasePoint = true,
            UserInputControls = UserInputControls.NullResponseAccepted | UserInputControls.Accept3dCoordinates
        };
        if (_pts.Count >= 3) opts.Keywords.Add("Close");
        if (_pts.Count >= 2) opts.Keywords.Add("Undo");
        var res = prompts.AcquirePoint(opts);
        if (res.Status == PromptStatus.Keyword) { Keyword = res.StringResult; return SamplerStatus.OK; }
        if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;
        if (res.Value.DistanceTo(Current) < 1e-2) return SamplerStatus.NoChange;
        Current = res.Value;
        if (_onMove != null && _pts.Count >= 2 && _sw.ElapsedMilliseconds - _lastMs >= 55)
        {
            _lastMs = _sw.ElapsedMilliseconds;
            var poly = _pts.Select(p => new Pt2(p.X, p.Y)).Append(new Pt2(Current.X, Current.Y)).ToList();
            _onMove(poly);
        }
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        var col = new Point3dCollection();
        foreach (var p in _pts) col.Add(new Point3d(p.X, p.Y, 0));
        col.Add(new Point3d(Current.X, Current.Y, 0));
        if (_pts.Count >= 2) col.Add(new Point3d(_pts[0].X, _pts[0].Y, 0));
        draw.SubEntityTraits.Color = _aciColor;
        draw.Geometry.Polyline(col, Vector3d.ZAxis, IntPtr.Zero);
        return true;
    }
}

public sealed class BlockPlaceJig : EntityJig
{
    private readonly string _prompt;
    public Point3d Position { get; private set; }
    private readonly Action<Pt2>? _onMove;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private long _lastMs = -100;

    public BlockPlaceJig(BlockReference br, string prompt, Action<Pt2>? onMove = null) : base(br)
    {
        _prompt = prompt;
        Position = br.Position;
        _onMove = onMove;
    }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        var opts = new JigPromptPointOptions("\n" + _prompt)
        {
            UserInputControls = UserInputControls.Accept3dCoordinates
        };
        var res = prompts.AcquirePoint(opts);
        if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;
        if (res.Value.DistanceTo(Position) < 1e-2) return SamplerStatus.NoChange;
        Position = res.Value;
        if (_onMove != null && _sw.ElapsedMilliseconds - _lastMs >= 60)
        {
            _lastMs = _sw.ElapsedMilliseconds;
            _onMove(new Pt2(Position.X, Position.Y));
        }
        return SamplerStatus.OK;
    }

    protected override bool Update()
    {
        ((BlockReference)Entity).Position = Position;
        return true;
    }
}
