using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Pcio.Lighting.App.Controls;

public sealed class RotaryValueControl : FrameworkElement
{
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(nameof(Minimum), typeof(int), typeof(RotaryValueControl), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(RotaryValueControl), new FrameworkPropertyMetadata(255, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(int), typeof(RotaryValueControl), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    private Point _lastPoint;
    private int _wheelDelta;

    public RotaryValueControl()
    {
        Focusable = true;
        Cursor = Cursors.Hand;
    }

    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2 - 8);
        drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(27, 36, 49)), new Pen(IsKeyboardFocused ? Brushes.White : Brushes.SlateGray, 2), centre, radius, radius);
        var fraction = Maximum == Minimum ? 0 : Math.Clamp((Value - Minimum) / (double)(Maximum - Minimum), 0, 1);
        var angle = (135 + fraction * 270) * Math.PI / 180;
        var tip = new Point(centre.X + Math.Cos(angle) * radius * 0.83, centre.Y + Math.Sin(angle) * radius * 0.83);
        var start = new Point(centre.X + Math.Cos(angle) * radius * 0.62, centre.Y + Math.Sin(angle) * radius * 0.62);
        drawing.DrawLine(new Pen(Brushes.MediumAquamarine, 5), start, tip);
        var text = new FormattedText(Value.ToString("000", CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface("Consolas"), 24, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, new Point(centre.X - text.Width / 2, centre.Y - text.Height / 2));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _lastPoint = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(this);
        var steps = (int)(_lastPoint.Y - point.Y);
        if (steps == 0) return;
        Adjust(steps);
        _lastPoint = point;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _wheelDelta += e.Delta;
        var steps = _wheelDelta / 120;
        _wheelDelta %= 120;
        Adjust(steps);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Up: case Key.Right: Adjust(1); break;
            case Key.Down: case Key.Left: Adjust(-1); break;
            case Key.Home: SetCurrentValue(ValueProperty, Minimum); break;
            case Key.End: SetCurrentValue(ValueProperty, Maximum); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    private void Adjust(int steps) => SetCurrentValue(ValueProperty, Math.Clamp(Value + steps * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1), Minimum, Maximum));
}
