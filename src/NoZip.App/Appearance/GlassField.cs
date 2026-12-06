using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

// Shared by NoPlayer and NoZip; both repositories keep an identical copy (see docs/DESIGN.md).
namespace No.Appearance;

/// <summary>
/// The ground of the liquid glass style: solid without the glass, the window's clearest glass with it. It fills its
/// bounds with <see cref="Fill"/> except where a pane floats or an opening lies, and draws a 1 px <see cref="Outline"/>
/// just outside each pane. Panes and openings draw their own layers, so no layer lies over another. Put it first in the
/// window's root panel, across all of it. A pane is a visible <see cref="Border"/> in <see cref="Panes"/>, with its own
/// margin and corner radius; an opening is a visible control in <see cref="Openings"/>, such as the content area. It
/// draws again only when one of them moves, resizes, changes shape, shows or hides; never per frame. Input passes
/// through it.
/// </summary>
public sealed class GlassField : Control
{
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<GlassField, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> OutlineProperty =
        AvaloniaProperty.Register<GlassField, IBrush?>(nameof(Outline));

    private IReadOnlyList<Border> _panes = [];
    private IReadOnlyList<Control> _openings = [];
    private List<(Rect Bounds, double Radius, bool Pane)> _holes = [];
    private TopLevel? _topLevel;

    static GlassField()
    {
        AffectsRender<GlassField>(FillProperty, OutlineProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<GlassField>(false);
        FocusableProperty.OverrideDefaultValue<GlassField>(false);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Outline
    {
        get => GetValue(OutlineProperty);
        set => SetValue(OutlineProperty, value);
    }

    /// <summary>The panes the field leaves open, each with the outline around it.</summary>
    public IReadOnlyList<Border> Panes
    {
        get => _panes;
        set
        {
            _panes = value ?? [];
            Update();
        }
    }

    /// <summary>The other areas the field leaves open, without an outline: those that draw their own layer.</summary>
    public IReadOnlyList<Control> Openings
    {
        get => _openings;
        set
        {
            _openings = value ?? [];
            Update();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NoneAutomationPeer(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
            _topLevel.LayoutUpdated += OnLayoutUpdated;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null)
            _topLevel.LayoutUpdated -= OnLayoutUpdated;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            Update();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (Fill is { } fill)
        {
            var field = new StreamGeometry();
            using (var geometry = field.Open())
            {
                geometry.SetFillRule(FillRule.EvenOdd);
                AddShape(geometry, bounds, 0);
                foreach (var (hole, radius, _) in _holes)
                    AddShape(geometry, hole, radius);
            }
            context.DrawGeometry(fill, null, field);
        }
        if (Outline is { } outline)
        {
            var pen = new Pen(outline, 1);
            foreach (var (hole, radius, pane) in _holes)
            {
                if (pane)
                    context.DrawRectangle(null, pen, new RoundedRect(hole.Inflate(0.5), radius + 0.5, radius + 0.5));
            }
        }
    }

    private void OnLayoutUpdated(object? sender, EventArgs e) => Update();

    // Redraws only when the places or shapes of the panes and openings changed since the last drawing.
    private void Update()
    {
        if (!IsVisible)
            return;
        var holes = new List<(Rect, double, bool)>();
        foreach (var pane in _panes)
        {
            if (pane.IsEffectivelyVisible && pane.TranslatePoint(default, this) is { } origin)
                holes.Add((new Rect(origin, pane.Bounds.Size), pane.CornerRadius.TopLeft, true));
        }
        foreach (var opening in _openings)
        {
            if (opening.IsEffectivelyVisible && opening.TranslatePoint(default, this) is { } origin)
                holes.Add((new Rect(origin, opening.Bounds.Size), opening is Border border ? border.CornerRadius.TopLeft : 0, false));
        }
        if (holes.SequenceEqual(_holes))
            return;
        _holes = holes;
        InvalidateVisual();
    }

    private static void AddShape(StreamGeometryContext geometry, Rect rect, double radius)
    {
        radius = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
        if (radius <= 0)
        {
            geometry.BeginFigure(rect.TopLeft, true);
            geometry.LineTo(rect.TopRight);
            geometry.LineTo(rect.BottomRight);
            geometry.LineTo(rect.BottomLeft);
            geometry.EndFigure(true);
            return;
        }
        var corner = new Size(radius, radius);
        geometry.BeginFigure(new Point(rect.Left + radius, rect.Top), true);
        geometry.LineTo(new Point(rect.Right - radius, rect.Top));
        geometry.ArcTo(new Point(rect.Right, rect.Top + radius), corner, 0, false, SweepDirection.Clockwise);
        geometry.LineTo(new Point(rect.Right, rect.Bottom - radius));
        geometry.ArcTo(new Point(rect.Right - radius, rect.Bottom), corner, 0, false, SweepDirection.Clockwise);
        geometry.LineTo(new Point(rect.Left + radius, rect.Bottom));
        geometry.ArcTo(new Point(rect.Left, rect.Bottom - radius), corner, 0, false, SweepDirection.Clockwise);
        geometry.LineTo(new Point(rect.Left, rect.Top + radius));
        geometry.ArcTo(new Point(rect.Left + radius, rect.Top), corner, 0, false, SweepDirection.Clockwise);
        geometry.EndFigure(true);
    }
}
