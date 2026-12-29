using System.Text.Json.Serialization;

namespace SLHomeBudgetManager.Data;

internal sealed class AppSettingsDocument
{
    public bool HideBulkAssignHint { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettingsDocument))]
internal partial class AppSettingsJsonContext : JsonSerializerContext
{
}
