using System.Text.Json;
using System.Text.Json.Serialization;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Infrastructure.Persistence;

public sealed class ShowRepository
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public ShowRepository(string? directoryPath = null) => DirectoryPath = directoryPath
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcioLighting", "Shows");
    public string DirectoryPath { get; }

    public IReadOnlyList<LightingShow> LoadAll()
    {
        if (!Directory.Exists(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*.json").Select(LoadFile).OrderBy(show => show.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public LightingShow Load(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Show ID must not be empty.", nameof(id));
        var show = LoadFile(PathFor(id));
        if (show.Id != id) throw new InvalidDataException("Show file ID does not match its filename.");
        return show;
    }

    public void Save(LightingShow show)
    {
        ArgumentNullException.ThrowIfNull(show);
        LightingShowValidation.Validate(show);
        Directory.CreateDirectory(DirectoryPath);
        var path = PathFor(show.Id);
        var temporary = Path.Combine(DirectoryPath, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(show, Options));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public void Delete(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Show ID must not be empty.", nameof(id));
        var path = PathFor(id);
        if (!File.Exists(path)) throw new FileNotFoundException("Show not found.", path);
        File.Delete(path);
    }

    private string PathFor(Guid id) => Path.Combine(DirectoryPath, id.ToString("D") + ".json");

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException($"Duplicate show property '{property.Name}'.");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }

    private static LightingShow LoadFile(string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            using var document = JsonDocument.Parse(json);
            RejectDuplicateProperties(document.RootElement);
            var show = JsonSerializer.Deserialize<LightingShow>(json, Options)
                ?? throw new InvalidDataException("The show file is empty.");
            LightingShowValidation.Validate(show);
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "D", out var fileId) || fileId != show.Id)
                throw new InvalidDataException("Show ID does not match its filename.");
            return show;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid show JSON in '{Path.GetFileName(path)}': {exception.Message}", exception);
        }
    }
}
