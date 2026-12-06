using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.Controls;

public sealed class ColourPicker : FrameworkElement
{
    public static readonly DependencyProperty ColourProperty = DependencyProperty.Register(nameof(Colour), typeof(Color), typeof(ColourPicker),
        new FrameworkPropertyMetadata(Colors.Black, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender, ColourChanged));
    private double _hue;
    private double _saturation = 1;
    private double _brightness;
    private bool _draggingHue;
    private bool _picking;

    public ColourPicker()
    {
        Focusable = true;
        Cursor = Cursors.Cross;
        ToolTip = "Click or drag: saturation / brightness above, hue below. Arrow keys change saturation / brightness; Page Up / Down change hue.";
    }

    public Color Colour { get => (Color)GetValue(ColourProperty); set => SetValue(ColourProperty, value); }
    private Rect Square => new(8, 8, Math.Max(1, ActualWidth - 16), Math.Max(1, ActualHeight - 50));
    private Rect HueStrip => new(8, Math.Max(10, ActualHeight - 30), Math.Max(1, ActualWidth - 16), 22);

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var rgb = ColorManager.FromHsv(_hue, 1, 1);
        var hue = Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue);
        drawing.DrawRectangle(new LinearGradientBrush(Colors.White, hue, 0), null, Square);
        drawing.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), new Pen(IsKeyboardFocused ? Brushes.White : Brushes.SlateGray, 1), Square);
        var spectrum = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        Color[] colours = [Colors.Red, Colors.Yellow, Colors.Lime, Colors.Cyan, Colors.Blue, Colors.Magenta, Colors.Red];
        for (var index = 0; index < colours.Length; index++) spectrum.GradientStops.Add(new GradientStop(colours[index], index / 6d));
        drawing.DrawRectangle(spectrum, new Pen(Brushes.SlateGray, 1), HueStrip);
        drawing.DrawEllipse(null, new Pen(Brushes.Black, 4), new Point(Square.Left + _saturation * Square.Width, Square.Top + (1 - _brightness) * Square.Height), 5, 5);
        drawing.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(Square.Left + _saturation * Square.Width, Square.Top + (1 - _brightness) * Square.Height), 5, 5);
        var x = HueStrip.Left + _hue / 360 * HueStrip.Width;
        drawing.DrawRectangle(null, new Pen(Brushes.White, 2), new Rect(x - 2, HueStrip.Top, 4, HueStrip.Height));
    }

    private static void ColourChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var picker = (ColourPicker)sender;
        if (picker._picking) return;
        var colour = (Color)e.NewValue;
        var hsv = ColorManager.ToHsv(colour.R, colour.G, colour.B);
        // Black/grey have no hue; keep the user's chosen hue when brightness is reduced.
        if (hsv.Saturation > 0) picker._hue = hsv.Hue;
        if (hsv.Brightness > 0) picker._saturation = hsv.Saturation;
        picker._brightness = hsv.Brightness;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var point = e.GetPosition(this);
        if (!Square.Contains(point) && !HueStrip.Contains(point)) return;
        Focus();
        _draggingHue = HueStrip.Contains(point);
        if (CaptureMouse()) Pick(point);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Pick(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        Pick(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Left: _saturation = Math.Max(0, _saturation - 0.01); break;
            case Key.Right: _saturation = Math.Min(1, _saturation + 0.01); break;
            case Key.Up: _brightness = Math.Min(1, _brightness + 0.01); break;
            case Key.Down: _brightness = Math.Max(0, _brightness - 0.01); break;
            case Key.PageUp: _hue = (_hue + 5) % 360; break;
            case Key.PageDown: _hue = (_hue + 355) % 360; break;
            default: return;
        }
        ApplyColour();
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    private void Pick(Point point)
    {
        if (_draggingHue) _hue = Math.Clamp((point.X - HueStrip.Left) / HueStrip.Width, 0, 1) * 359.999;
        else
        {
            _saturation = Math.Clamp((point.X - Square.Left) / Square.Width, 0, 1);
            _brightness = 1 - Math.Clamp((point.Y - Square.Top) / Square.Height, 0, 1);
        }
        ApplyColour();
    }

    private void ApplyColour()
    {
        var rgb = ColorManager.FromHsv(_hue, _saturation, _brightness);
        _picking = true;
        try { SetCurrentValue(ColourProperty, Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue)); }
        finally { _picking = false; }
        InvalidateVisual();
    }
}
