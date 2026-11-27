using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Stopbars.Controller.Core;
using Stopbars.Protocol;

/// <summary>
/// Schematic airport map: runways, taxiways and one marker per stopbar (red = on, green = released).
/// Mouse wheel zooms, dragging pans, a click on a marker switches that stopbar. Data (c) OpenStreetMap contributors.
/// </summary>
sealed class MapView : Control
{
    readonly ControllerCore _core;
    readonly AirportMap _map;
    readonly double _lat0, _lon0, _kx;                         // local equirectangular projection around the airport centre
    double _scale = 1, _offX, _offY;                           // pixels per metre, screen offset of the airport centre
    Point? _drag; Point _dragStart; bool _moved;
    string? _hover;

    static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#0D1117"));
    static readonly Pen RunwayPen = new(new SolidColorBrush(Color.Parse("#6B7684")), 7, lineCap: PenLineCap.Round);
    static readonly Pen TaxiPen = new(new SolidColorBrush(Color.Parse("#3A4452")), 2.2, lineCap: PenLineCap.Round);
    static readonly IBrush OnBrush = new SolidColorBrush(Color.Parse("#F04438"));
    static readonly IBrush OffBrush = new SolidColorBrush(Color.Parse("#12B76A"));
    static readonly IBrush Label = new SolidColorBrush(Color.Parse("#8E98A3"));
    static readonly Typeface Face = new("Segoe UI");

    public MapView(ControllerCore core, AirportMap map)
    {
        _core = core; _map = map;
        var pts = map.Runways.Concat(map.Taxiways).SelectMany(l => l.Points).Concat(map.Bars.Select(b => (b.Lat, b.Lon))).ToList();
        _lat0 = pts.Count == 0 ? 0 : (pts.Min(p => p.Lat) + pts.Max(p => p.Lat)) / 2;
        _lon0 = pts.Count == 0 ? 0 : (pts.Min(p => p.Lon) + pts.Max(p => p.Lon)) / 2;
        _kx = Math.Cos(_lat0 * Math.PI / 180);
        ClipToBounds = true; Focusable = true;
    }

    /// <summary>meters east/north of the centre</summary>
    (double X, double Y) Project(double lat, double lon) => ((lon - _lon0) * 111320 * _kx, (lat - _lat0) * 110540);
    Point ToScreen(double lat, double lon) { var (x, y) = Project(lat, lon); return new Point(Bounds.Width / 2 + _offX + x * _scale, Bounds.Height / 2 + _offY - y * _scale); }

    void Fit()
    {
        var all = _map.Runways.Concat(_map.Taxiways).SelectMany(l => l.Points).Select(p => Project(p.Lat, p.Lon)).ToList();
        if (all.Count == 0 || Bounds.Width < 10) return;
        double w = all.Max(p => p.X) - all.Min(p => p.X), h = all.Max(p => p.Y) - all.Min(p => p.Y);
        _scale = 0.92 * Math.Min(Bounds.Width / Math.Max(w, 1), Bounds.Height / Math.Max(h, 1));
        _offX = -(all.Max(p => p.X) + all.Min(p => p.X)) / 2 * _scale; _offY = (all.Max(p => p.Y) + all.Min(p => p.Y)) / 2 * _scale;
    }

    bool _fitted;
    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Bg, new Rect(Bounds.Size));
        if (!_fitted && Bounds.Width > 10) { Fit(); _fitted = true; }
        foreach (var t in _map.Taxiways) ctx.DrawGeometry(null, TaxiPen, Line(t));
        foreach (var r in _map.Runways) ctx.DrawGeometry(null, RunwayPen, Line(r));
        var bars = _core.Stopbars;
        var radius = Math.Clamp(_scale * 9, 4, 11);
        foreach (var b in _map.Bars)
        {
            if (!bars.TryGetValue(b.Id, out var st)) continue;
            var p = ToScreen(b.Lat, b.Lon);
            ctx.DrawEllipse(st == StopbarState.On ? OnBrush : OffBrush, new Pen(b.Id == _hover ? Brushes.White : Brushes.Black, b.Id == _hover ? 2 : 1), p, radius, radius);
            if (_scale > 0.9 || b.Id == _hover) Text(ctx, b.Id, p + new Point(radius + 3, -7), 11, b.Id == _hover ? Brushes.White : Label);
        }
        Text(ctx, "Map data © OpenStreetMap contributors (ODbL)", new Point(8, Bounds.Height - 18), 10, Label);
    }

    StreamGeometry Line(MapLine l)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        for (var i = 0; i < l.Points.Count; i++)
        {
            var p = ToScreen(l.Points[i].Lat, l.Points[i].Lon);
            if (i == 0) c.BeginFigure(p, false); else c.LineTo(p);
        }
        c.EndFigure(false);
        return g;
    }

    static void Text(DrawingContext ctx, string text, Point at, double size, IBrush brush) =>
        ctx.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush), at);

    MapBar? BarAt(Point p)
    {
        var r = Math.Clamp(_scale * 9, 4, 11) + 3;
        return _map.Bars.Where(b => _core.Stopbars.ContainsKey(b.Id)).Select(b => (b, d: Distance(ToScreen(b.Lat, b.Lon), p))).Where(x => x.d <= r).OrderBy(x => x.d).Select(x => x.b).FirstOrDefault();
    }
    static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var f = e.Delta.Y > 0 ? 1.2 : 1 / 1.2;
        var m = e.GetPosition(this);
        var cx = Bounds.Width / 2 + _offX; var cy = Bounds.Height / 2 + _offY;          // keep the point under the mouse fixed
        _offX += (m.X - cx) * (1 - f); _offY += (m.Y - cy) * (1 - f); _scale *= f;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) { _drag = e.GetPosition(this); _dragStart = _drag.Value; _moved = false; e.Pointer.Capture(this); }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_drag is { } d)
        {
            if (Distance(p, _dragStart) > 4) _moved = true;
            _offX += p.X - d.X; _offY += p.Y - d.Y; _drag = p; InvalidateVisual();
            return;
        }
        var h = BarAt(p)?.Id;
        if (h != _hover) { _hover = h; Cursor = new Cursor(h is null ? StandardCursorType.Arrow : StandardCursorType.Hand); InvalidateVisual(); }
    }

    protected override async void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var wasDrag = _moved; _drag = null; e.Pointer.Capture(null);
        if (wasDrag || !_core.CanSwitch) return;
        if (BarAt(e.GetPosition(this)) is { } b)
            await _core.SetStopbarAsync(b.Id, _core.Stopbars.GetValueOrDefault(b.Id) == StopbarState.On ? StopbarState.Off : StopbarState.On);
    }

    public void Redraw() => InvalidateVisual();
}
