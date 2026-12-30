using System.Text.Json.Serialization;

namespace SLHomeBudgetManager.Data;

internal sealed class BudgetDocument
{
    public int Version { get; set; } = 1;

    public string Title { get; set; } = string.Empty;

    public bool IsSampleData { get; set; }

    public string? SampleDataUpdatedAt { get; set; }

    public int? ActiveYear { get; set; }

    public string? UpdatedAt { get; set; }

    public Dictionary<string, BudgetYearDocument>? Years { get; set; }

    public List<BudgetCategoryDocument> Categories { get; set; } = [];

    public List<BudgetTombstoneDocument>? Tombstones { get; set; }
}

internal sealed class BudgetYearDocument
{
    public string? Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public bool IsSampleData { get; set; }

    public string? SampleDataUpdatedAt { get; set; }

    public string? UpdatedAt { get; set; }

    public List<BudgetCategoryDocument> Categories { get; set; } = [];
}

internal sealed class BudgetCategoryDocument
{
    public string Id { get; set; } = string.Empty;

    public bool? SubcategoriesEnabled { get; set; }

    public string? UpdatedAt { get; set; }

    public List<BudgetItemDocument> Items { get; set; } = [];

    public List<BudgetSubcategoryDocument> Subcategories { get; set; } = [];
}

internal sealed class BudgetSubcategoryDocument
{
    public string Id { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? FillHex { get; set; }

    public string? AccentHex { get; set; }

    public string? UpdatedAt { get; set; }

    public List<BudgetItemDocument> Items { get; set; } = [];
}

internal sealed class BudgetItemDocument
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Period { get; set; } = "Yearly";

    public string? SubcategoryId { get; set; }

    public string? SubcategoryName { get; set; }

    public string? UpdatedAt { get; set; }
}

internal sealed class BudgetTombstoneDocument
{
    public string Kind { get; set; } = string.Empty;

    public string Id { get; set; } = string.Empty;

    public string DeletedAt { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string? CategoryId { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BudgetDocument))]
[JsonSerializable(typeof(BudgetYearDocument))]
[JsonSerializable(typeof(BudgetCategoryDocument))]
[JsonSerializable(typeof(BudgetSubcategoryDocument))]
[JsonSerializable(typeof(BudgetItemDocument))]
[JsonSerializable(typeof(BudgetTombstoneDocument))]
[JsonSerializable(typeof(Dictionary<string, BudgetYearDocument>))]
[JsonSerializable(typeof(List<BudgetCategoryDocument>))]
[JsonSerializable(typeof(List<BudgetSubcategoryDocument>))]
[JsonSerializable(typeof(List<BudgetItemDocument>))]
[JsonSerializable(typeof(List<BudgetTombstoneDocument>))]
internal partial class BudgetJsonContext : JsonSerializerContext
{
}
