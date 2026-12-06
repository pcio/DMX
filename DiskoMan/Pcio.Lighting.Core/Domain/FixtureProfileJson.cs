using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pcio.Lighting.Core.Domain;

public static class FixtureProfileJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };

    public static FixtureProfile Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        RejectDuplicateProperties(document.RootElement);
        var data = JsonSerializer.Deserialize<ProfileDocument>(json, Options)
            ?? throw new JsonException("A profile must be a JSON object.");
        Validate(data);
        return new FixtureProfile(data.Id, data.Family, data.Manufacturer, data.Model, data.Mode,
            data.Channels.Select(channel => new DmxChannelDefinition(channel.Offset, channel.Name, channel.Description, channel.Ranges.ToArray())
            {
                DefaultValue = channel.DefaultValue, Minimum = channel.Minimum, Maximum = channel.Maximum, FineOffset = channel.FineOffset
            }).ToArray(), data.DimmerOffset, data.RedOffset, data.GreenOffset, data.BlueOffset,
            data.PanOffset, data.TiltOffset, data.ColourWheelOffset);
    }

    public static string Serialize(FixtureProfile profile)
    {
        var data = new ProfileDocument
        {
            Version = 1, Id = profile.Id, Family = profile.Family, Manufacturer = profile.Manufacturer,
            Model = profile.Model, Mode = profile.Mode, ChannelCount = profile.ChannelCount,
            DimmerOffset = profile.DimmerOffset, RedOffset = profile.RedOffset, GreenOffset = profile.GreenOffset, BlueOffset = profile.BlueOffset,
            PanOffset = profile.PanOffset, TiltOffset = profile.TiltOffset, ColourWheelOffset = profile.ColourWheelOffset,
            Channels = profile.Channels.Select(channel => new ChannelDocument
            {
                Offset = channel.Offset, Name = channel.Name, Description = channel.Description,
                DefaultValue = channel.DefaultValue, Minimum = channel.Minimum, Maximum = channel.Maximum,
                FineOffset = channel.FineOffset, Ranges = channel.Ranges.ToArray()
            }).ToArray()
        };
        Validate(data);
        return JsonSerializer.Serialize(data, Options);
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException($"Duplicate profile property '{property.Name}'.");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
        }
    }

    private static void Validate(ProfileDocument data)
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new JsonException(message);
        }
        Require(data.Version == 1, "Unsupported profile version; expected version 1.");
        Require(!string.IsNullOrWhiteSpace(data.Id) && !string.IsNullOrWhiteSpace(data.Family)
            && !string.IsNullOrWhiteSpace(data.Manufacturer) && !string.IsNullOrWhiteSpace(data.Model)
            && !string.IsNullOrWhiteSpace(data.Mode), "Profile identity, family, manufacturer, model and mode are required.");
        Require(data.ChannelCount is >= 1 and <= 512 && data.Channels is not null && data.Channels.Length == data.ChannelCount,
            "Channel count must be 1-512 and match the channels array.");
        var channels = data.Channels!;
        Require(channels.All(channel => channel is not null), "Null channels are not allowed.");
        Require(channels.Select(channel => channel.Offset).Order().SequenceEqual(Enumerable.Range(0, data.ChannelCount)),
            "Channel offsets must be unique and cover 0 through channelCount - 1.");
        Require(channels.Select(channel => channel.Offset).SequenceEqual(Enumerable.Range(0, data.ChannelCount)),
            "Channels must be ordered by offset.");
        foreach (var channel in channels)
        {
            Require(!string.IsNullOrWhiteSpace(channel.Name) && !string.IsNullOrWhiteSpace(channel.Description), "Channel names and descriptions are required.");
            Require(channel.Minimum >= 0 && channel.Maximum <= 255 && channel.Minimum <= channel.Maximum
                && channel.DefaultValue >= channel.Minimum && channel.DefaultValue <= channel.Maximum,
                $"Channel {channel.Offset}: invalid limits or default value.");
            Require(channel.Ranges is not null && channel.Ranges.All(range => range is not null), $"Channel {channel.Offset}: invalid ranges array.");
            var end = -1;
            foreach (var range in channel.Ranges!.OrderBy(range => range.Minimum))
            {
                Require(range.Minimum >= channel.Minimum && range.Maximum <= channel.Maximum && range.Minimum <= range.Maximum
                    && range.Minimum > end && !string.IsNullOrWhiteSpace(range.Label), $"Channel {channel.Offset}: invalid or overlapping named ranges.");
                end = range.Maximum;
            }
            if (channel.FineOffset is { } fine)
            {
                Require(fine == channel.Offset + 1 && fine < data.ChannelCount, $"Channel {channel.Offset}: fine channel must immediately follow its coarse channel.");
                Require(channels[fine].FineOffset is null, "Fine channels cannot themselves have a fine channel.");
            }
        }
        var offsets = new[] { data.DimmerOffset, data.RedOffset, data.GreenOffset, data.BlueOffset,
            data.PanOffset, data.TiltOffset, data.ColourWheelOffset }.Where(offset => offset.HasValue).Select(offset => offset!.Value).ToArray();
        Require(offsets.All(offset => offset >= 0 && offset < data.ChannelCount) && offsets.Distinct().Count() == offsets.Length,
            "Semantic offsets must be valid, distinct channel references.");
        var fineOffsets = channels.Where(channel => channel.FineOffset.HasValue).Select(channel => channel.FineOffset!.Value).ToArray();
        Require(!offsets.Intersect(fineOffsets).Any(), "Semantic offsets must reference coarse channels, not fine channels.");
        var rgbCount = new[] { data.RedOffset, data.GreenOffset, data.BlueOffset }.Count(offset => offset.HasValue);
        Require(rgbCount is 0 or 3, "RGB profiles must specify all three component offsets.");
        Require(data.PanOffset.HasValue == data.TiltOffset.HasValue, "Movement profiles must specify both pan and tilt offsets.");
        if (data.ColourWheelOffset is { } wheel)
            Require(channels[wheel].Ranges.Length > 0, "A colour wheel must define named value ranges.");
    }

    private sealed class ProfileDocument
    {
        public required int Version { get; init; }
        public required string Id { get; init; }
        public required string Family { get; init; }
        public required string Manufacturer { get; init; }
        public required string Model { get; init; }
        public required string Mode { get; init; }
        public required int ChannelCount { get; init; }
        public required ChannelDocument[] Channels { get; init; }
        public int? DimmerOffset { get; init; }
        public int? RedOffset { get; init; }
        public int? GreenOffset { get; init; }
        public int? BlueOffset { get; init; }
        public int? PanOffset { get; init; }
        public int? TiltOffset { get; init; }
        public int? ColourWheelOffset { get; init; }
    }

    private sealed class ChannelDocument
    {
        public required int Offset { get; init; }
        public required string Name { get; init; }
        public required string Description { get; init; }
        public int DefaultValue { get; init; }
        public int Minimum { get; init; }
        public int Maximum { get; init; } = 255;
        public int? FineOffset { get; init; }
        public DmxValueRange[] Ranges { get; init; } = [];
    }
}
