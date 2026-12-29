using System.Text.Json;

namespace SLHomeBudgetManager.Data;

public sealed class AppSettingsStore
{
    public const string FileName = "settings.json";

    public AppSettingsStore(string filePath)
    {
        FilePath = filePath;
    }

    public string FilePath { get; }

    public static string DefaultFilePath
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SLHomeBudgetManager",
            FileName);

    public static AppSettingsStore CreateDefault() => new(DefaultFilePath);

    public static AppSettingsStore ForBudgetFile(string budgetFilePath)
    {
        var directory = Path.GetDirectoryName(budgetFilePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return CreateDefault();
        }

        return new AppSettingsStore(Path.Combine(directory, FileName));
    }

    public bool LoadHideBulkAssignHint()
    {
        if (!File.Exists(FilePath))
        {
            return false;
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var document = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettingsDocument);
            return document?.HideBulkAssignHint == true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void SaveHideBulkAssignHint(bool hideBulkAssignHint)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var document = new AppSettingsDocument
        {
            HideBulkAssignHint = hideBulkAssignHint
        };
        var json = JsonSerializer.Serialize(document, AppSettingsJsonContext.Default.AppSettingsDocument);
        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, FilePath, overwrite: true);
        File.Delete(tempPath);
    }
}
