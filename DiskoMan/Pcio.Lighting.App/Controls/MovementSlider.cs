using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pcio.Lighting.App.Controls;

public sealed class MovementSlider : Slider
{
    public static readonly DependencyProperty FineStepProperty = DependencyProperty.Register(nameof(FineStep), typeof(double), typeof(MovementSlider), new PropertyMetadata(1d / 255));
    private readonly MovementWheel _wheel = new();
    private Point _lastPoint;
    private bool _fineDragging;

    public double FineStep { get => (double)GetValue(FineStepProperty); set => SetValue(FineStepProperty, value); }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (!IsEnabled || e.Delta == 0) return;
        SetCurrentValue(ValueProperty, _wheel.Adjust(Value, e.Delta, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), FineStep));
        e.Handled = true;
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            base.OnPreviewMouseLeftButtonDown(e);
            return;
        }
        Focus();
        _lastPoint = e.GetPosition(this);
        _fineDragging = CaptureMouse();
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if (!_fineDragging) { base.OnPreviewMouseMove(e); return; }
        if (e.LeftButton == MouseButtonState.Pressed) MoveFine(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_fineDragging) { base.OnPreviewMouseLeftButtonUp(e); return; }
        MoveFine(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _fineDragging = false;
        base.OnLostMouseCapture(e);
    }

    private void MoveFine(Point point)
    {
        SetCurrentValue(ValueProperty, MovementInput.Drag(Value, point.X - _lastPoint.X, FineStep));
        _lastPoint = point;
    }
}
