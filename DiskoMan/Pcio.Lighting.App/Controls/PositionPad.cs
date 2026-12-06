using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Pcio.Lighting.App.Controls;

public sealed class PositionPad : FrameworkElement
{
    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(nameof(Position), typeof(Point), typeof(PositionPad),
        new FrameworkPropertyMetadata(new Point(), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FineStepProperty = DependencyProperty.Register(nameof(FineStep), typeof(Point), typeof(PositionPad),
        new PropertyMetadata(new Point(1d / 255, 1d / 255)));
    private Point _lastPoint;

    public PositionPad()
    {
        Focusable = true;
        Cursor = Cursors.Cross;
        ToolTip = "Click or drag to position. Ctrl + drag: fine movement without jumping. Arrow keys: coarse; Shift: ten steps; Ctrl: fine. Top = minimum tilt.";
    }

    public Point FineStep { get => (Point)GetValue(FineStepProperty); set => SetValue(FineStepProperty, value); }
    public Point Position { get => (Point)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    private Rect Pad => new(8, 8, Math.Max(1, ActualWidth - 16), Math.Max(1, ActualHeight - 16));

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var pad = Pad;
        drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(17, 23, 34)), new Pen(IsKeyboardFocused ? Brushes.White : Brushes.SlateGray, 1), pad);
        var grid = new Pen(new SolidColorBrush(Color.FromRgb(45, 57, 74)), 1);
        for (var index = 1; index < 4; index++)
        {
            var x = pad.Left + pad.Width * index / 4;
            var y = pad.Top + pad.Height * index / 4;
            drawing.DrawLine(grid, new Point(x, pad.Top), new Point(x, pad.Bottom));
            drawing.DrawLine(grid, new Point(pad.Left, y), new Point(pad.Right, y));
        }
        var point = new Point(pad.Left + Math.Clamp(Position.X, 0, 1) * pad.Width, pad.Top + Math.Clamp(Position.Y, 0, 1) * pad.Height);
        drawing.DrawLine(new Pen(Brushes.MediumAquamarine, 1), new Point(point.X, pad.Top), new Point(point.X, pad.Bottom));
        drawing.DrawLine(new Pen(Brushes.MediumAquamarine, 1), new Point(pad.Left, point.Y), new Point(pad.Right, point.Y));
        drawing.DrawEllipse(Brushes.MediumAquamarine, new Pen(Brushes.White, 2), point, 6, 6);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _lastPoint = e.GetPosition(this);
        if (CaptureMouse() && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) SetPosition(_lastPoint);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) SetPosition(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        SetPosition(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var coarse = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10d / 255 : 1d / 255;
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? FineStep : new Point(coarse, coarse);
        var delta = e.Key switch
        {
            Key.Left => new Vector(-step.X, 0), Key.Right => new Vector(step.X, 0),
            Key.Up => new Vector(0, -step.Y), Key.Down => new Vector(0, step.Y), _ => new Vector()
        };
        if (delta.Length == 0) return;
        SetCurrentValue(PositionProperty, new Point(Math.Clamp(Position.X + delta.X, 0, 1), Math.Clamp(Position.Y + delta.Y, 0, 1)));
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    private void SetPosition(Point point)
    {
        var pad = Pad;
        var position = Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
            ? new Point(MovementInput.Drag(Position.X, point.X - _lastPoint.X, FineStep.X), MovementInput.Drag(Position.Y, point.Y - _lastPoint.Y, FineStep.Y))
            : new Point(Math.Clamp((point.X - pad.Left) / pad.Width, 0, 1), Math.Clamp((point.Y - pad.Top) / pad.Height, 0, 1));
        _lastPoint = point;
        SetCurrentValue(PositionProperty, position);
    }
}
