using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public static class SummaryGenerator
{
    public static string Create(FixtureInstance fixture, int masterDimmer)
    {
        if (masterDimmer == 0)
        {
            return "Blackout · output suppressed";
        }

        return fixture.Profile.Family switch
        {
            "QTX PAR-100" => CreateParSummary(fixture, masterDimmer),
            "Eurolite TMH-13" => CreateMovingHeadSummary(fixture, masterDimmer),
            "QTX Tetra" => CreateTetraSummary(fixture),
            _ => "No summary available for this profile."
        };
    }

    public static string GetPreviewColor(FixtureInstance fixture, int masterDimmer)
    {
        if (masterDimmer == 0)
        {
            return "#18202D";
        }

        if (fixture.Profile.RedOffset is int red && fixture.Profile.GreenOffset is int green && fixture.Profile.BlueOffset is int blue)
        {
            var dimmerMultiplier = fixture.Profile.DimmerOffset is int dimmer
                ? GetValue(fixture, dimmer) / 255d * masterDimmer / 255d
                : masterDimmer / 255d;
            return ToHex(Scale(GetValue(fixture, red), dimmerMultiplier), Scale(GetValue(fixture, green), dimmerMultiplier), Scale(GetValue(fixture, blue), dimmerMultiplier));
        }

        if (fixture.Profile.Family == "Eurolite TMH-13")
        {
            if (fixture.Profile.Mode is not ("9-channel" or "11-channel")) return "#18202D";
            if (GetValue(fixture, fixture.Profile.DimmerOffset!.Value) == 0)
            {
                return "#18202D";
            }

            var offset = fixture.Profile.Mode == "11-channel" ? 4 : 2;
            return GetValue(fixture, offset) switch
            {
                < 10 => "#FFFFFF",
                < 20 => "#FF303F",
                < 30 => "#32CD32",
                < 40 => "#1E90FF",
                < 50 => "#FFFF00",
                < 60 => "#00FFFF",
                < 70 => "#FFA500",
                < 80 => "#FF00FF",
                _ => "#9370DB"
            };
        }

        if (fixture.Profile.Family == "QTX Tetra")
        {
            for (var index = 0; index < 5; index++)
            {
                var label = fixture.Channels[index].ValueDescription;
                if (label.Contains("Red", StringComparison.OrdinalIgnoreCase)) return "#FF4500";
                if (label.Contains("Green", StringComparison.OrdinalIgnoreCase)) return "#32CD32";
                if (label.Contains("Blue", StringComparison.OrdinalIgnoreCase)) return "#1E90FF";
                if (label.Contains("White", StringComparison.OrdinalIgnoreCase)) return "#FFFFFF";
            }
        }

        return "#18202D";
    }

    private static string CreateParSummary(FixtureInstance fixture, int masterDimmer)
    {
        var red = GetValue(fixture, fixture.Profile.RedOffset!.Value);
        var green = GetValue(fixture, fixture.Profile.GreenOffset!.Value);
        var blue = GetValue(fixture, fixture.Profile.BlueOffset!.Value);
        var brightness = fixture.Profile.DimmerOffset is int offset
            ? GetValue(fixture, offset) * masterDimmer / 65025d
            : Math.Max(red, Math.Max(green, blue)) * masterDimmer / 65025d;
        var color = red == 0 && green == 0 && blue == 0 ? "Off" : $"RGB {red}, {green}, {blue}";
        var level = fixture.Profile.DimmerOffset is null ? "output" : "dimmer";
        return $"{color} · {brightness:P0} {level}";
    }

    private static string CreateMovingHeadSummary(FixtureInstance fixture, int masterDimmer)
    {
        if (fixture.Profile.Mode is not ("9-channel" or "11-channel"))
        {
            return string.Join(" · ", fixture.Channels.Select(channel => $"{channel.Name}: {channel.ValueDescription}"));
        }
        var colorOffset = fixture.Profile.Mode == "11-channel" ? 4 : 2;
        var color = fixture.Channels.First(channel => channel.Offset == colorOffset).ValueDescription;
        var brightness = GetValue(fixture, fixture.Profile.DimmerOffset!.Value) * masterDimmer / 65025d;
        var pan = fixture.Profile.Mode == "11-channel"
            ? ((GetValue(fixture, 0) << 8) | GetValue(fixture, 1)) / 65535d
            : GetValue(fixture, 0) / 255d;
        var tilt = fixture.Profile.Mode == "11-channel"
            ? ((GetValue(fixture, 2) << 8) | GetValue(fixture, 3)) / 65535d
            : GetValue(fixture, 1) / 255d;
        return $"{color} · {brightness:P0} dimmer · pan {pan:P0}, tilt {tilt:P0}";
    }

    private static string CreateTetraSummary(FixtureInstance fixture)
    {
        var active = fixture.Channels.Take(5)
            .Select(channel => (channel.Name, channel.ValueDescription))
            .Where(item => item.ValueDescription != "Off")
            .Select(item => $"{item.Name}: {item.ValueDescription}")
            .ToArray();
        var program = fixture.Channels[10].ValueDescription;
        return active.Length == 0 ? $"No emitter selected · {program}" : $"{string.Join(" · ", active)} · {program}";
    }

    private static int GetValue(FixtureInstance fixture, int offset) =>
        fixture.Channels.FirstOrDefault(channel => channel.Offset == offset)?.Value ?? 0;

    private static int Scale(int value, double multiplier) => Math.Clamp((int)Math.Round(value * multiplier), 0, 255);

    private static string ToHex(int red, int green, int blue) => $"#{red:X2}{green:X2}{blue:X2}";
}
