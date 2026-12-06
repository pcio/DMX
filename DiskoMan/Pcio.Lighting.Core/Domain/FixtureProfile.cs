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
        int? blueOffset = null,
        int? panOffset = null,
        int? tiltOffset = null,
        int? colourWheelOffset = null)
    {
        Id = id;
        Family = family;
        Manufacturer = manufacturer;
        Model = model;
        Mode = mode;
        Channels = Array.AsReadOnly(channels.ToArray());
        DimmerOffset = dimmerOffset;
        RedOffset = redOffset;
        GreenOffset = greenOffset;
        BlueOffset = blueOffset;
        PanOffset = panOffset;
        TiltOffset = tiltOffset;
        ColourWheelOffset = colourWheelOffset;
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
    public int? PanOffset { get; }
    public int? TiltOffset { get; }
    public int? ColourWheelOffset { get; }
    public string DisplayName => $"{Manufacturer} {Model} · {Mode}";

    public override string ToString() => DisplayName;
}
