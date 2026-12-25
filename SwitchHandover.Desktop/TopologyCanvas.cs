using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;

namespace SwitchHandover.Desktop;

/// <summary>
/// A light topology view with the look of the Visio Creator canvas: device cards, coloured cables, port
/// labels, zoom, pan and highlighting. Devices can be moved; nothing can be added, edited or deleted here.
/// </summary>
public sealed class TopologyCanvas : Control
{
    /// <summary>Pixels per layout inch at 100 % zoom.</summary>
    public const double UnitScale = 70;
    public const double MinScale = 0.5, MaxScale = 140;

    public static readonly StyledProperty<DiagramLayout?> DiagramProperty =
        AvaloniaProperty.Register<TopologyCanvas, DiagramLayout?>(nameof(Diagram));
    public static readonly StyledProperty<double> ScaleProperty =
        AvaloniaProperty.Register<TopologyCanvas, double>(nameof(Scale), UnitScale);
    public static readonly StyledProperty<TopologyGraph?> GraphProperty =
        AvaloniaProperty.Register<TopologyCanvas, TopologyGraph?>(nameof(Graph));

    public DiagramLayout? Diagram { get => GetValue(DiagramProperty); set => SetValue(DiagramProperty, value); }
    public double Scale { get => GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public TopologyGraph? Graph { get => GetValue(GraphProperty); set => SetValue(GraphProperty, value); }

    /// <summary>The highlighted device, or null.</summary>
    public string? SelectedNodeId { get; private set; }
    /// <summary>The highlighted cable, or null.</summary>
    public DiagramLink? SelectedLink { get; private set; }

    static readonly Typeface TextFace = new("Inter");
    static readonly Typeface BoldFace = new("Inter", FontStyle.Normal, FontWeight.Bold);
    static readonly Typeface CodeFace = new("Cascadia Code, Consolas, Menlo, monospace");
    static readonly IBrush ChannelBrush = Brush("#8B5CF6"), FiberBrush = Brush("#E5A93C"), CopperBrush = Brush("#5C768D"),
        ApBrush = Brush("#10B981"), PhoneBrush = Brush("#F59E0B"), SelectBrush = Brush("#0891B2"), HaloBrush = Brush("#5000B8D9"),
        ShadowBrush = Brush("#28000000"), SiteBrush = Brush("#1464748B"), SitePenBrush = Brush("#6494A3B8"), OvalBrush = Brush("#268B5CF6");

    Dictionary<string, Device> _devices = new(StringComparer.OrdinalIgnoreCase);
    DiagramNode? _drag;
    Point _grip;            // pointer position inside the dragged device, in layout units
    long _routeTime;        // milliseconds the last search for cable routes took
    bool _routesBehind;
    bool _panning;
    bool _clearOnRelease;
    Point _panStart;
    Vector _panOffset;

    static TopologyCanvas()
    {
        AffectsRender<TopologyCanvas>(DiagramProperty, ScaleProperty, GraphProperty);
        AffectsMeasure<TopologyCanvas>(DiagramProperty, ScaleProperty);
    }

    static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex)).ToImmutable();

    ScrollViewer? Viewer => this.FindAncestorOfType<ScrollViewer>();
    double Zoom => Scale / UnitScale;

    IBrush ThemeBrush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DiagramProperty)
        {
            _drag = null;
            _routeTime = 0;
            _routesBehind = false;
            SelectedNodeId = null;
            SelectedLink = null;
        }
        else if (change.Property == GraphProperty)
        {
            _devices = new(StringComparer.OrdinalIgnoreCase);
            foreach (var device in Graph?.Nodes.Values ?? Enumerable.Empty<Device>())
                _devices.TryAdd(HostKey.Of(device.Hostname), device);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnThemeChanged;
        // Only what is in view is drawn, so scrolling and resizing need a new drawing.
        if (Viewer is { } viewer) viewer.ScrollChanged += OnScrollChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnThemeChanged;
        if (Viewer is { } viewer) viewer.ScrollChanged -= OnScrollChanged;
        base.OnDetachedFromVisualTree(e);
    }

    void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();
    void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => InvalidateVisual();

    protected override Size MeasureOverride(Size available) =>
        Diagram is { } d ? new(Math.Max(400, d.Width * Scale), Math.Max(300, d.Height * Scale)) : new(600, 400);

    /// <summary>Zooms so that the whole diagram is in view.</summary>
    public void Fit()
    {
        if (Diagram is not { Width: > 0, Height: > 0 } d || Viewer is not { } viewer) return;
        var view = viewer.Bounds.Size;
        if (view.Width < 100 || view.Height < 100) return;
        // Rounded down, so rounding never brings the scroll bars back. Very large sites need steps below one.
        double fit = Math.Min((view.Width - 16) / d.Width, (view.Height - 16) / d.Height);
        SetCurrentValue(ScaleProperty, Math.Clamp(fit >= 4 ? Math.Floor(fit) : Math.Floor(fit * 10) / 10, MinScale, 105));
        viewer.Offset = default;
    }

    /// <summary>One cable per port-channel, with the number of members; every other link on its own.</summary>
    IEnumerable<(DiagramLink Link, int Members)> Cables()
    {
        if (Diagram is not { } d) yield break;
        var sizes = d.Links.Where(l => l.BundleIndex.HasValue).GroupBy(l => l.BundleIndex!.Value).ToDictionary(g => g.Key, g => g.Count());
        var seen = new HashSet<int>();
        foreach (var link in d.Links)
        {
            if (link.BundleIndex is not { } bundle) yield return (link, 1);
            else if (seen.Add(bundle)) yield return (link, sizes[bundle]);
        }
    }

    Point At(RoutePoint p) => new(p.X * Scale, p.Y * Scale);
    Rect CardOf(DiagramNode n) => new(n.X * Scale, n.Y * Scale, n.W * Scale, n.H * Scale);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var primary = ThemeBrush("TextFillColorPrimaryBrush", Brushes.Black);
        var secondary = ThemeBrush("TextFillColorSecondaryBrush", Brushes.DimGray);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(ThemeBrush("SolidBackgroundFillColorBaseBrush", Brushes.White), bounds);
        if (Diagram is not { } d)
        {
            Text(context, "Analyze captures to draw the topology", new Point(24, 24), primary, 15, TextFace);
            return;
        }

        var view = Viewer is { } viewer ? new Rect(new Point(viewer.Offset.X, viewer.Offset.Y), viewer.Viewport).Intersect(bounds) : bounds;
        if (view.Width <= 0 || view.Height <= 0) view = bounds;
        double z = Zoom;
        DrawDots(context, view, z);

        foreach (var site in d.Containers)
        {
            var rect = new Rect(site.X * Scale, site.Y * Scale, site.W * Scale, site.H * Scale);
            if (!view.Intersects(rect)) continue;
            context.DrawRectangle(SiteBrush, new Pen(SitePenBrush, 1), rect, 8 * z, 8 * z);
            Text(context, site.Name, new(rect.X + 12 * z, rect.Y + 8 * z), primary, 12 * z, BoldFace, rect.Width - 24 * z);
        }

        var cables = Cables().ToList();
        // Port labels cannot be read on a small, crowded drawing and only slow it down.
        bool ports = z >= 0.55 || cables.Count < 40;
        foreach (var (link, members) in cables)
            if (!ReferenceEquals(link, SelectedLink)) DrawCable(context, view, link, members, z, ports, selected: false);
        foreach (var (link, members) in cables)
            if (ReferenceEquals(link, SelectedLink)) DrawCable(context, view, link, members, z, ports, selected: true);

        // Ovals mark a channel whose members are drawn as separate cables.
        var bundled = d.Links.Where(l => l.BundleIndex.HasValue).Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var oval in d.Highlights.Where(h => !h.MemberLinkIds.Any(bundled.Contains)))
        {
            var rect = new Rect(oval.X * Scale, oval.Y * Scale, oval.W * Scale, oval.H * Scale);
            if (view.Intersects(rect)) context.DrawEllipse(OvalBrush, new Pen(ChannelBrush, 1.75 * z), rect);
        }

        var cardFill = ThemeBrush("SolidBackgroundFillColorTertiaryBrush", Brushes.White);
        var cardPen = new Pen(ThemeBrush("ControlStrongStrokeColorDefaultBrush", Brushes.Gray), Math.Max(0.6, z));
        foreach (var node in d.Nodes.Values)
        {
            var rect = CardOf(node);
            if (!view.Intersects(rect.Inflate(6))) continue;
            bool selected = SameId(node.Id, SelectedNodeId);
            bool endpoint = SelectedLink is { } link && (SameId(node.Id, link.A) || SameId(node.Id, link.B));
            DrawCard(context, node, rect, z, cardFill, selected || endpoint ? new Pen(SelectBrush, Math.Max(1.5, 2.4 * z)) : cardPen,
                selected || endpoint, primary, secondary);
        }
    }

    static bool SameId(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    void DrawDots(DrawingContext context, Rect view, double z)
    {
        double step = 28 * z;
        if (step < 14) return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
            for (double x = Math.Max(1, Math.Floor(view.X / step)) * step; x <= view.Right; x += step)
                for (double y = Math.Max(1, Math.Floor(view.Y / step)) * step; y <= view.Bottom; y += step)
                {
                    g.BeginFigure(new(x - 1, y - 1), true);
                    g.LineTo(new(x + 1, y - 1));
                    g.LineTo(new(x + 1, y + 1));
                    g.LineTo(new(x - 1, y + 1));
                    g.EndFigure(true);
                }
        context.DrawGeometry(ThemeBrush("ControlStrokeColorDefaultBrush", Brushes.LightGray), null, geometry);
    }

    void DrawCable(DrawingContext context, Rect view, DiagramLink link, int members, double z, bool ports, bool selected)
    {
        if (link.Points.Count < 2) return;
        IPen pen = selected ? new Pen(SelectBrush, Math.Max(2, 3.2 * z))
            : link.IsPortChannel ? new Pen(ChannelBrush, Math.Max(1, 2.1 * z))
            : link.Kind is "AP" or "Campus AP" ? new Pen(ApBrush, Math.Max(1, 1.6 * z), DashStyle.Dash)
            : link.Kind is "Phone" or "IP Phone" or "IP Phones" ? new Pen(PhoneBrush, Math.Max(1, 1.6 * z), DashStyle.Dash)
            : link.IsFiber ? new Pen(FiberBrush, Math.Max(1, 2 * z))
            : new Pen(CopperBrush, Math.Max(1, 1.4 * z));
        var halo = selected ? new Pen(HaloBrush, Math.Max(5, 8 * z)) : null;
        for (int i = 0; i + 1 < link.Points.Count; i++)
        {
            Point a = At(link.Points[i]), b = At(link.Points[i + 1]);
            if (!view.Intersects(new Rect(a, b).Normalize().Inflate(4))) continue;
            if (halo is not null) context.DrawLine(halo, a, b);
            context.DrawLine(pen, a, b);
        }
        if (!ports && !selected) return;
        DrawPort(context, view, PortText(link.AChannelLabel, link.APort, link, members), link.ASide, At(link.Points[0]), link, z, selected);
        DrawPort(context, view, PortText(link.BChannelLabel, link.BPort, link, members), link.BSide, At(link.Points[^1]), link, z, selected);
    }

    static string PortText(string channel, string port, DiagramLink link, int members) =>
        link.BundleIndex.HasValue && channel.Length > 0 ? channel : members > 1 ? $"{members} links" : port;

    void DrawPort(DrawingContext context, Rect view, string text, string side, Point end, DiagramLink link, double z, bool selected)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var (fill, border, ink) = selected ? ("#0E7490", "#22D3EE", "#FFFFFF")
            : link.IsPortChannel ? ("#EDE9FE", "#8B5CF6", "#5B21B6")
            : link.IsFiber ? ("#FEF9C3", "#CA8A04", "#854D0E")
            : link.Kind is "AP" or "Campus AP" ? ("#DCFCE7", "#16A34A", "#14532D")
            : link.Kind is "Phone" or "IP Phone" or "IP Phones" ? ("#FEF3C7", "#D97706", "#78350F")
            : ("#E0F2FE", "#0284C7", "#075985");
        var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldFace, 9, Brush(ink));
        double length = Math.Max(38, label.Width + 12), thick = Math.Max(16, label.Height + 4), l = length * z, t = thick * z, gap = 4 * z;
        bool upright = side is "top" or "bottom";
        var origin = side switch
        {
            "top" => new Point(end.X - t / 2, end.Y - gap - l),
            "bottom" => new Point(end.X - t / 2, end.Y + gap),
            "left" => new Point(end.X - gap - l, end.Y - t / 2),
            _ => new Point(end.X + gap, end.Y - t / 2)
        };
        if (!view.Intersects(new Rect(origin, upright ? new Size(t, l) : new Size(l, t)))) return;
        var place = Matrix.CreateScale(z, z) * (upright
            ? Matrix.CreateRotation(Math.PI / 2) * Matrix.CreateTranslation(origin.X + t, origin.Y)
            : Matrix.CreateTranslation(origin.X, origin.Y));
        using (context.PushTransform(place))
        {
            context.DrawRectangle(Brush(fill), new Pen(Brush(border), 1), new Rect(0, 0, length, thick), 3, 3);
            context.DrawText(label, new Point((length - label.Width) / 2, (thick - label.Height) / 2));
        }
    }

    void DrawCard(DrawingContext context, DiagramNode node, Rect rect, double z, IBrush fill, IPen border, bool lit, IBrush primary, IBrush secondary)
    {
        _devices.TryGetValue(HostKey.Of(node.Id), out var device);
        var role = Brush(node.Role switch
        {
            "Core" or "Core Switch" => "#0284C7",
            "Distribution" or "Distribution Switch" => "#3730A3",
            "AP" or "Campus AP" => "#059669",
            "Phone" or "IP Phones" or "IP Phone" => "#B45309",
            "WLC" or "WLC Controller" => "#0F766E",
            "Router" or "Firewall" => "#DC2626",
            _ => "#546E7A"
        });
        context.DrawRectangle(lit ? HaloBrush : ShadowBrush, null, lit ? rect.Inflate(4 * z) : rect.Translate(new Vector(2 * z, 3 * z)), 7 * z, 7 * z);
        context.DrawRectangle(fill, border, rect, 6 * z, 6 * z);
        using (context.PushClip(new RoundedRect(rect, 6 * z)))
        {
            context.FillRectangle(role, new Rect(rect.X, rect.Y, rect.Width, Math.Max(3, 5 * z)));
            double left = rect.X + 9 * z, width = rect.Width - 18 * z, y = rect.Y + 12 * z;
            y += Text(context, device?.Hostname ?? node.Id, new(left, y), primary, 12 * z, BoldFace, width) + 2 * z;
            if (!string.IsNullOrWhiteSpace(device?.IpAddress))
                Text(context, device.IpAddress, new(left, y), secondary, 10 * z, CodeFace, width);
            var model = string.IsNullOrWhiteSpace(device?.Model) ? node.Role : device.Model;
            var label = new FormattedText(model, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldFace, 9 * z, Brushes.White)
            { MaxTextWidth = Math.Max(1, width - 12 * z), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            var pill = new Rect(rect.Right - 9 * z - label.Width - 12 * z, rect.Bottom - 8 * z - label.Height - 5 * z, label.Width + 12 * z, label.Height + 5 * z);
            context.DrawRectangle(role, null, pill, 3 * z, 3 * z);
            context.DrawText(label, new(pill.X + 6 * z, pill.Y + 2.5 * z));
        }
    }

    static double Text(DrawingContext context, string value, Point at, IBrush brush, double size, Typeface face, double width = 0)
    {
        var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, Math.Max(0.5, size), brush);
        if (width > 0)
        {
            text.MaxTextWidth = width;
            text.MaxLineCount = 1;
            text.Trimming = TextTrimming.CharacterEllipsis;
        }
        context.DrawText(text, at);
        return text.Height;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Diagram is null || Viewer is not { } viewer || e.Delta.Y == 0) return;
        e.Handled = true;
        double before = Scale, after = Math.Clamp(Math.Round(before * (e.Delta.Y > 0 ? 1.12 : 1 / 1.12), 1), MinScale, MaxScale);
        if (after == before) return;
        // Keep the spot under the pointer where it is.
        Point inView = e.GetPosition(viewer), onCanvas = e.GetPosition(this);
        SetCurrentValue(ScaleProperty, after);
        viewer.UpdateLayout();
        viewer.Offset = new Vector(Math.Max(0, onCanvas.X * after / before - inView.X), Math.Max(0, onCanvas.Y * after / before - inView.Y));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var buttons = e.GetCurrentPoint(this).Properties;
        if (Diagram is not { } d || !(buttons.IsLeftButtonPressed || buttons.IsMiddleButtonPressed)) return;
        var p = e.GetPosition(this);
        e.Handled = true;
        e.Pointer.Capture(this);
        if (buttons.IsLeftButtonPressed)
        {
            _drag = d.Nodes.Values.LastOrDefault(n => CardOf(n).Contains(p));
            var cable = _drag is null ? Cables().Select(c => c.Link).LastOrDefault(l => IsNear(l, p)) : null;
            if (_drag is not null) _grip = new(p.X / Scale - _drag.X, p.Y / Scale - _drag.Y);
            if (_drag is not null || cable is not null)
            {
                Select(_drag?.Id, cable);
                return;
            }
            // Only a click on the background ends the highlight; moving the view keeps it.
            _clearOnRelease = true;
        }
        if (Viewer is not { } viewer) return;
        _panning = true;
        _panStart = e.GetPosition(viewer);
        _panOffset = viewer.Offset;
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_panning && Viewer is { } viewer)
        {
            var moved = e.GetPosition(viewer) - _panStart;
            if (Math.Max(Math.Abs(moved.X), Math.Abs(moved.Y)) >= 3) _clearOnRelease = false;
            viewer.Offset = new Vector(Math.Max(0, _panOffset.X - moved.X), Math.Max(0, _panOffset.Y - moved.Y));
            return;
        }
        if (_drag is null || Diagram is not { } d) return;
        var p = e.GetPosition(this);
        double x = Math.Clamp(p.X / Scale - _grip.X, .6, 500), y = Math.Clamp(p.Y / Scale - _grip.Y, .6, 500);
        // A click that shakes by a pixel or two must not move the device.
        if (Math.Max(Math.Abs(x - _drag.X), Math.Abs(y - _drag.Y)) * Scale < 3) return;
        _drag.X = x;
        _drag.Y = y;
        // On a very large site finding new routes takes too long for every step; the cables then follow on release.
        _routesBehind = _routeTime > 60;
        if (!_routesBehind) Reroute(d);
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_clearOnRelease) Select(null, null);
        StopPointer();
        e.Pointer.Capture(null);
        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        StopPointer();
        base.OnPointerCaptureLost(e);
    }

    void Reroute(DiagramLayout d)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        DiagramLayoutEngine.Reroute(d);
        _routeTime = clock.ElapsedMilliseconds;
    }

    void Select(string? node, DiagramLink? cable)
    {
        SelectedNodeId = node;
        SelectedLink = cable;
        InvalidateVisual();
    }

    void StopPointer()
    {
        _drag = null;
        _clearOnRelease = false;
        if (_routesBehind && Diagram is { } d)
        {
            _routesBehind = false;
            Reroute(d);
            InvalidateMeasure();
            InvalidateVisual();
        }
        if (!_panning) return;
        _panning = false;
        Cursor = null;
    }

    bool IsNear(DiagramLink link, Point p)
    {
        for (int i = 0; i + 1 < link.Points.Count; i++)
        {
            // Cables only run straight along or across, so a widened box is an exact enough test.
            if (new Rect(At(link.Points[i]), At(link.Points[i + 1])).Normalize().Inflate(6).Contains(p)) return true;
        }
        return false;
    }
}
