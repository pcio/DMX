namespace Pcio.Lighting.Core.Domain;

public sealed class LightingSettings
{
    public int Version { get; set; } = 1;
    public List<FixturePatchSettings> Fixtures { get; set; } = [];
    public string? AdapterSerialNumber { get; set; }
    public uint AdapterDeviceId { get; set; }
    public bool ReconnectOnStartup { get; set; }
}

public sealed class FixturePatchSettings
{
    public string Id { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
    public int StartAddress { get; set; }
}
