using System.Windows;

namespace Pcio.Lighting.App.Controls;

public static class MovementInput
{
    public static double Drag(double current, double pixelDelta, double fineStep) =>
        Math.Clamp(current + pixelDelta * fineStep, 0, 1);
}

public sealed class MovementWheel
{
    private int _delta;
    private bool _fine;

    public double Adjust(double value, int delta, bool fine, double fineStep)
    {
        if (_fine != fine) _delta = 0;
        _fine = fine;
        _delta += delta;
        var steps = _delta / 120;
        _delta %= 120;
        return Math.Clamp(value + steps * (fine ? fineStep : 1d / 255), 0, 1);
    }
}
