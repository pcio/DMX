using System.Text.Json;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Infrastructure.Persistence;

public sealed class SettingsRepository
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public string FilePath { get; }

    public SettingsRepository(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcioLighting", "settings.json");
    }

    public LightingSettings Load()
    {
        if (!File.Exists(FilePath)) return new LightingSettings();
        var settings = JsonSerializer.Deserialize<LightingSettings>(File.ReadAllText(FilePath), Options)
            ?? throw new InvalidDataException("The lighting settings file is empty.");
        if (settings.Version != 1 || settings.Fixtures is null || settings.Fixtures.Any(fixture => fixture is null)
            || settings.ReconnectOnStartup && (string.IsNullOrWhiteSpace(settings.AdapterSerialNumber) || settings.AdapterDeviceId != 0x04036001))
        {
            throw new InvalidDataException("The lighting settings are unsupported or invalid. Automatic USB connection is disabled.");
        }
        return settings;
    }

    public void Save(LightingSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        var temporaryPath = FilePath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, Options));
            File.Move(temporaryPath, FilePath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
