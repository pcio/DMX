using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Pcio.Lighting.App.Controls;

public static class SliderWheelInput
{
    private static readonly ConditionalWeakTable<Slider, WheelAccumulator> Accumulators = new();

    public static void Handle(Slider slider, MouseWheelEventArgs e)
    {
        if (!slider.IsEnabled || e.Delta == 0) return;
        var accumulator = Accumulators.GetValue(slider, static _ => new WheelAccumulator());
        accumulator.Delta += e.Delta;
        var steps = accumulator.Delta / 120;
        accumulator.Delta %= 120;
        if (steps != 0)
            slider.SetCurrentValue(RangeBase.ValueProperty, Math.Clamp(slider.Value + steps, slider.Minimum, slider.Maximum));
        e.Handled = true;
    }

    private sealed class WheelAccumulator { public int Delta { get; set; } }
}
