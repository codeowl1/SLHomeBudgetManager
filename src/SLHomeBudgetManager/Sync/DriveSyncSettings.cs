using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLHomeBudgetManager.Sync;

internal sealed class DriveSyncSettings
{
    public bool Connected { get; set; }

    public string? AccountEmail { get; set; }

    public string? FolderId { get; set; }

    public string? FileId { get; set; }

    public string? ETag { get; set; }

    public string? Version { get; set; }

    public string? LastSyncedAt { get; set; }

    public static string DefaultPath
        => Path.Combine(TokenProtector.DefaultDirectory, "drive-sync.json");

    public static DriveSyncSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new DriveSyncSettings();
            }

            return JsonSerializer.Deserialize(File.ReadAllText(path), DriveSyncJsonContext.Default.DriveSyncSettings)
                ?? new DriveSyncSettings();
        }
        catch (Exception)
        {
            return new DriveSyncSettings();
        }
    }

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(this, DriveSyncJsonContext.Default.DriveSyncSettings);
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, path, overwrite: true);
        File.Delete(tempPath);
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DriveSyncSettings))]
internal partial class DriveSyncJsonContext : JsonSerializerContext
{
}
