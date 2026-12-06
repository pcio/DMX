namespace Pcio.Lighting.Core.Domain;

public sealed class FixtureProfile
{
    public FixtureProfile(
        string id,
        string family,
        string manufacturer,
        string model,
        string mode,
        IReadOnlyList<DmxChannelDefinition> channels,
        int? dimmerOffset = null,
        int? redOffset = null,
        int? greenOffset = null,
        int? blueOffset = null)
    {
        Id = id;
        Family = family;
        Manufacturer = manufacturer;
        Model = model;
        Mode = mode;
        Channels = channels;
        DimmerOffset = dimmerOffset;
        RedOffset = redOffset;
        GreenOffset = greenOffset;
        BlueOffset = blueOffset;
    }

    public string Id { get; }
    public string Family { get; }
    public string Manufacturer { get; }
    public string Model { get; }
    public string Mode { get; }
    public IReadOnlyList<DmxChannelDefinition> Channels { get; }
    public int ChannelCount => Channels.Count;
    public int? DimmerOffset { get; }
    public int? RedOffset { get; }
    public int? GreenOffset { get; }
    public int? BlueOffset { get; }
    public string DisplayName => $"{Manufacturer} {Model} · {Mode}";

    public override string ToString() => DisplayName;
}
