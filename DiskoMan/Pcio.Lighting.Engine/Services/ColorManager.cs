namespace Pcio.Lighting.Engine.Services;

public static class ColorManager
{
    public static (byte Red, byte Green, byte Blue) FromHsv(double hue, double saturation, double brightness)
    {
        if (!double.IsFinite(hue) || !double.IsFinite(saturation) || !double.IsFinite(brightness))
            throw new ArgumentOutOfRangeException(nameof(hue), "HSV components must be finite.");
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        brightness = Math.Clamp(brightness, 0, 1);
        var chroma = brightness * saturation;
        var secondary = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var minimum = brightness - chroma;
        var (red, green, blue) = hue switch
        {
            < 60 => (chroma, secondary, 0d),
            < 120 => (secondary, chroma, 0d),
            < 180 => (0d, chroma, secondary),
            < 240 => (0d, secondary, chroma),
            < 300 => (secondary, 0d, chroma),
            _ => (chroma, 0d, secondary)
        };
        return ((byte)Math.Round((red + minimum) * 255), (byte)Math.Round((green + minimum) * 255), (byte)Math.Round((blue + minimum) * 255));
    }

    public static (double Hue, double Saturation, double Brightness) ToHsv(byte red, byte green, byte blue)
    {
        var maximum = Math.Max(red, Math.Max(green, blue));
        var minimum = Math.Min(red, Math.Min(green, blue));
        var difference = maximum - minimum;
        var hue = difference == 0 ? 0 : maximum == red ? 60d * (green - blue) / difference
            : maximum == green ? 120 + 60d * (blue - red) / difference : 240 + 60d * (red - green) / difference;
        return ((hue + 360) % 360, maximum == 0 ? 0 : difference / (double)maximum, maximum / 255d);
    }
}
