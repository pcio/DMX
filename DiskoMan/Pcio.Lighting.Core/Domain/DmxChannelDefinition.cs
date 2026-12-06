namespace Pcio.Lighting.Core.Domain;

public sealed record DmxValueRange(int Minimum, int Maximum, string Label);

public sealed class DmxChannelDefinition
{
    public DmxChannelDefinition(int offset, string name, string description, params DmxValueRange[] ranges)
    {
        Offset = offset;
        Name = name;
        Description = description;
        Ranges = Array.AsReadOnly((DmxValueRange[])ranges.Clone());
    }

    public int DefaultValue { get; init; }
    public int Minimum { get; init; }
    public int Maximum { get; init; } = 255;
    public int? FineOffset { get; init; }
    public int Offset { get; }
    public string Name { get; }
    public string Description { get; }
    public IReadOnlyList<DmxValueRange> Ranges { get; }

    public string Describe(int value)
    {
        var range = Ranges.FirstOrDefault(item => value >= item.Minimum && value <= item.Maximum);
        return range?.Label ?? $"{value / 255d:P0}";
    }
}
