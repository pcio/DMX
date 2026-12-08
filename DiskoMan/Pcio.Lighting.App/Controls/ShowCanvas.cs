using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.Controls;

public sealed class ShowCanvas : FrameworkElement
{
    private readonly ShowEditorViewModel _editor;
    private readonly IReadOnlyDictionary<string, FixtureProfile> _profiles;
    private readonly IReadOnlyDictionary<string, string> _fixtureNames;
    private double _scale = 1;
    private Vector _pan = new(50, 50);
    private Point _last;
    private bool _moving, _resizing, _panning;
    public ShowState? SelectedState { get; private set; }
    public ShowTransition? SelectedTransition { get; private set; }
    public bool IsReadOnly { get; set; }
    public bool CanSelectStates { get; set; }
    public Guid? ActiveStateId { get; set; }
    public Guid? ActiveTransitionId { get; set; }
    public event EventHandler? SelectionChanged;
    public event EventHandler? StateEditRequested;
    public event EventHandler? TransitionEditRequested;

    public ShowCanvas(ShowEditorViewModel editor, IEnumerable<FixtureProfile> profiles, IEnumerable<FixtureInstance> fixtures)
    {
        _editor = editor;
        _profiles = profiles.ToDictionary(profile => profile.Id);
        _fixtureNames = fixtures.ToDictionary(fixture => fixture.Id, fixture => fixture.Name);
        Focusable = true;
        ClipToBounds = true;
        AllowDrop = true;
    }

    public void Select(ShowState? state) { SelectedState = state; SelectedTransition = null; SelectionChanged?.Invoke(this, EventArgs.Empty); InvalidateVisual(); }
    public void SelectTransition(ShowTransition? edge) { SelectedTransition = edge; SelectedState = null; SelectionChanged?.Invoke(this, EventArgs.Empty); InvalidateVisual(); }
    public Point WorldPoint(Point screen) => new((screen.X - _pan.X) / _scale, (screen.Y - _pan.Y) / _scale);
    public ShowTransition? TransitionAt(Point screen)
    {
        var show = _editor.Show;
        if (show is null) return null;
        var world = WorldPoint(screen);
        return show.Transitions.LastOrDefault(item => EdgePath(show, item) is { } path && path.Geometry.StrokeContains(new Pen(Brushes.Black, Math.Max(12 / _scale, 4)), world));
    }
    public void Refresh() => InvalidateVisual();
    public void FocusState(ShowState state)
    {
        Select(state);
        Center(new Point(state.X + state.Width / 2, state.Y + state.Height / 2));
    }
    public void FocusTransition(ShowTransition edge)
    {
        SelectTransition(edge);
        if (_editor.Show is { } show && EdgePath(show, edge) is { } path) Center(path.Label);
    }
    private void Center(Point world)
    {
        _pan = new Vector(ActualWidth / 2 - world.X * _scale, ActualHeight / 2 - world.Y * _scale);
        InvalidateVisual();
    }
    public void ResetView() { _scale = 1; _pan = new Vector(50, 50); InvalidateVisual(); }
    public void Fit()
    {
        var states = _editor.Show?.States;
        if (states is null || states.Count == 0) { ResetView(); return; }
        var left = states.Min(state => state.X); var top = states.Min(state => state.Y);
        var right = states.Max(state => state.X + state.Width); var bottom = states.Max(state => state.Y + state.Height);
        _scale = Math.Clamp(Math.Min(Math.Max(1, ActualWidth - 80) / Math.Max(1, right - left), Math.Max(1, ActualHeight - 80) / Math.Max(1, bottom - top)), 0.1, 4);
        _pan = new Vector(40 - left * _scale, 40 - top * _scale);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17, 23, 34)), null, new Rect(RenderSize));
        dc.PushTransform(new MatrixTransform(_scale, 0, 0, _scale, _pan.X, _pan.Y));
        var show = _editor.Show;
        if (show is not null)
        {
            foreach (var edge in show.Transitions)
            {
                var path = EdgePath(show, edge);
                if (path is null) continue;
                var (geometry, label, end, tangent) = path.Value;
                var active = edge.Id == ActiveTransitionId || ReferenceEquals(edge, SelectedTransition);
                var brush = active ? Brushes.Gold : Brushes.MediumAquamarine;
                dc.DrawGeometry(null, new Pen(brush, active ? 4 : 2), geometry);
                if (tangent.Length > 0)
                {
                    tangent.Normalize(); var normal = new Vector(-tangent.Y, tangent.X);
                    dc.DrawLine(new Pen(brush, 2), end, end - tangent * 12 + normal * 5);
                    dc.DrawLine(new Pen(brush, 2), end, end - tangent * 12 - normal * 5);
                }
                Text(dc, $"{edge.Title} ({edge.DurationSeconds:g}s)", label, 11, Brushes.White);
            }
            foreach (var state in show.States)
            {
                var rectangle = new Rect(state.X, state.Y, state.Width, state.Height);
                var activeState = state.Id == ActiveStateId;
                var startState = state.Id == show.StartStateId;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(36, 47, 62)), new Pen(activeState ? Brushes.Gold : ReferenceEquals(state, SelectedState) ? Brushes.MediumAquamarine : Brushes.SlateGray, activeState ? 4 : 2), rectangle, 10, 10);
                if (startState)
                {
                    var badge = new Rect(state.X + state.Width - 62, state.Y + 7, 52, 18);
                    dc.DrawRoundedRectangle(Brushes.Gold, null, badge, 5, 5);
                    Text(dc, "START", new Point(badge.X + 5, badge.Y + 2), 9, Brushes.Black, 44);
                }
                Text(dc, state.Name, new Point(state.X + 10, state.Y + 8), 13, Brushes.White, state.Width - (startState ? 82 : 20));
                var columnCount = Math.Max(1, (int)((state.Width - 20) / 44));
                for (var index = 0; index < state.Scene.Fixtures.Count; index++)
                {
                    var fixture = state.Scene.Fixtures[index];
                    var x = state.X + 20 + index % columnCount * 44;
                    var y = state.Y + 47 + index / columnCount * 34;
                    if (y + 12 > state.Y + state.Height - 8) { Text(dc, "…", new Point(x - 5, y - 10), 12, Brushes.White); break; }
                    dc.DrawEllipse(Preview(fixture), new Pen(Brushes.LightGray, 1), new Point(x, y), 10, 10);
                    if (state.Width >= 170) Text(dc, (index + 1).ToString(CultureInfo.InvariantCulture), new Point(x - 3, y + 11), 9, Brushes.LightGray);
                }
                Text(dc, "↘", new Point(state.X + state.Width - 20, state.Y + state.Height - 23), 14, Brushes.LightGray);
            }
        }
        dc.Pop();
    }

    private static (StreamGeometry Geometry, Point Label, Point End, Vector Tangent)? EdgePath(LightingShow show, ShowTransition edge)
    {
        var source = show.States.FirstOrDefault(state => state.Id == edge.SourceStateId);
        var target = show.States.FirstOrDefault(state => state.Id == edge.DestinationStateId);
        if (source is null || target is null) return null;
        var siblings = show.Transitions.Where(item => (item.SourceStateId == edge.SourceStateId && item.DestinationStateId == edge.DestinationStateId) ||
            (item.SourceStateId == edge.DestinationStateId && item.DestinationStateId == edge.SourceStateId)).ToList();
        var index = siblings.IndexOf(edge);
        Point a, b, control;
        if (source.Id == target.Id)
        {
            a = new Point(source.X + source.Width * .3, source.Y); b = new Point(source.X + source.Width * .7, source.Y);
            control = new Point(source.X + source.Width / 2, source.Y - 100 - index * 45);
        }
        else
        {
            var centerA = new Point(source.X + source.Width / 2, source.Y + source.Height / 2);
            var centerB = new Point(target.X + target.Width / 2, target.Y + target.Height / 2);
            var direction = centerB - centerA;
            if (direction.Length < .001) direction = new Vector(1, 0);
            direction.Normalize();
            var normal = new Vector(-direction.Y, direction.X);
            var sign = edge.SourceStateId.CompareTo(edge.DestinationStateId) < 0 ? 1 : -1;
            var bend = (index - (siblings.Count - 1) / 2d) * 55 * sign;
            control = centerA + (centerB - centerA) * .5 + normal * bend;
            a = Boundary(source, control - centerA); b = Boundary(target, control - centerB);
        }
        var geometry = new StreamGeometry();
        using (var context = geometry.Open()) { context.BeginFigure(a, false, false); context.QuadraticBezierTo(control, b, true, false); }
        geometry.Freeze();
        var label = new Point((a.X + 2 * control.X + b.X) / 4, (a.Y + 2 * control.Y + b.Y) / 4);
        return (geometry, label, b, b - control);
    }
    private static Point Boundary(ShowState state, Vector direction)
    {
        var center = new Point(state.X + state.Width / 2, state.Y + state.Height / 2);
        if (direction.Length < .001) direction = new Vector(1, 0);
        var x = Math.Abs(direction.X) < .001 ? double.PositiveInfinity : state.Width / 2 / Math.Abs(direction.X);
        var y = Math.Abs(direction.Y) < .001 ? double.PositiveInfinity : state.Height / 2 / Math.Abs(direction.Y);
        return center + direction * Math.Min(x, y);
    }
    private Brush Preview(FixtureSceneState fixture)
    {
        if (_profiles.TryGetValue(fixture.ProfileId, out var profile) && fixture.Values.Length == profile.ChannelCount
            && profile.RedOffset is int red && profile.GreenOffset is int green && profile.BlueOffset is int blue)
            return new SolidColorBrush(Color.FromRgb((byte)fixture.Values[red], (byte)fixture.Values[green], (byte)fixture.Values[blue]));
        return Brushes.Gray;
    }
    private void Text(DrawingContext dc, string text, Point point, double size, Brush brush, double maxWidth = 1000)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, maxWidth), Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
        dc.DrawText(formatted, point);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var point = e.GetPosition(this); var world = WorldPoint(point);
        _scale = Math.Clamp(_scale * Math.Pow(1.15, e.Delta / 120d), 0.1, 4);
        _pan = new Vector(point.X - world.X * _scale, point.Y - world.Y * _scale);
        InvalidateVisual(); e.Handled = true;
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e); Focus(); _last = e.GetPosition(this);
        var world = WorldPoint(_last);
        var show = _editor.Show;
        var state = show?.States.LastOrDefault(item => new Rect(item.X, item.Y, item.Width, item.Height).Contains(world));
        if (IsReadOnly)
        {
            if (CanSelectStates && state is not null) Select(state);
            else { _panning = true; CaptureMouse(); }
            e.Handled = true; return;
        }
        if (state is null && show is not null)
        {
            var edge = TransitionAt(_last);
            if (edge is not null)
            {
                SelectTransition(edge);
                if (e.ClickCount == 2) TransitionEditRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true; return;
            }
        }
        Select(state);
        if (state is not null && e.ClickCount == 2)
        {
            StateEditRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (state is null) _panning = true;
        else if (world.X >= state.X + state.Width - 25 && world.Y >= state.Y + state.Height - 25) _resizing = true;
        else _moving = true;
        CaptureMouse(); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
        {
            var hovered = _editor.Show?.States.LastOrDefault(item => new Rect(item.X, item.Y, item.Width, item.Height).Contains(WorldPoint(e.GetPosition(this))));
            ToolTip = hovered is null ? null : string.Join("\n", hovered.Scene.Fixtures.Select((fixture, index) =>
                $"{index + 1}. {(_fixtureNames.TryGetValue(fixture.Id, out var name) ? name : fixture.Id)} · {fixture.ProfileId}"));
            return;
        }
        var point = e.GetPosition(this); var delta = point - _last; _last = point;
        if (_panning) _pan += delta;
        if (SelectedState is { } state)
        {
            if (_moving) _editor.SetGeometry(state, state.X + delta.X / _scale, state.Y + delta.Y / _scale, state.Width, state.Height);
            if (_resizing) _editor.SetGeometry(state, state.X, state.Y, Math.Max(140, state.Width + delta.X / _scale), Math.Max(90, state.Height + delta.Y / _scale));
        }
        InvalidateVisual(); e.Handled = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (IsMouseCaptured) { ReleaseMouseCapture(); e.Handled = true; } }
    protected override void OnLostMouseCapture(MouseEventArgs e) { _panning = _moving = _resizing = false; base.OnLostMouseCapture(e); }
    protected override void OnDragOver(DragEventArgs e) { e.Effects = !IsReadOnly && _editor.Show is not null && e.Data.GetDataPresent(typeof(LightingScene)) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (!IsReadOnly && _editor.Show is not null && e.Data.GetData(typeof(LightingScene)) is LightingScene scene)
        {
            var point = WorldPoint(e.GetPosition(this));
            Select(_editor.AddScene(scene, point.X, point.Y));
            e.Handled = true;
        }
    }
}
