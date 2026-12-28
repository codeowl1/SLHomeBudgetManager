using System.Text.Json;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

public sealed class BudgetStore
{
    public const int CurrentDocumentVersion = 2;

    public BudgetStore(string filePath)
    {
        FilePath = filePath;
    }

    public string FilePath { get; }

    public static string DefaultFilePath
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SLHomeBudgetManager",
            "budget.json");

    public static BudgetStore CreateDefault() => new(DefaultFilePath);

    public BudgetSnapshot LoadOrSeed()
    {
        if (!File.Exists(FilePath))
        {
            var seeded = SampleBudget.Create();
            Save(seeded);
            return seeded;
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var document = JsonSerializer.Deserialize(json, BudgetJsonContext.Default.BudgetDocument);
            if (document is null)
            {
                var seeded = SampleBudget.Create();
                Save(seeded);
                return seeded;
            }

            return ApplyDocument(document);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            var seeded = SampleBudget.Create();
            Save(seeded);
            return seeded;
        }
    }

    public void Save(BudgetSnapshot snapshot)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(ToDocument(snapshot), BudgetJsonContext.Default.BudgetDocument);
        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, FilePath, overwrite: true);
        File.Delete(tempPath);
    }

    internal static BudgetDocument ToDocument(BudgetSnapshot snapshot)
    {
        var document = new BudgetDocument
        {
            Version = CurrentDocumentVersion,
            Title = snapshot.Title,
            IsSampleData = snapshot.IsSampleData
        };

        document.Categories.Add(ToCategoryDocument(snapshot.Income));
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            document.Categories.Add(ToCategoryDocument(snapshot.OutgoingCategories[i]));
        }

        return document;
    }

    internal static BudgetSnapshot ApplyDocument(BudgetDocument document)
    {
        var snapshot = SampleBudget.Create();
        for (var i = 0; i < document.Categories.Count; i++)
        {
            var categoryDocument = document.Categories[i];
            var category = snapshot.FindCategory(categoryDocument.Id);
            if (category is null)
            {
                continue;
            }

            if (category.HasSubcategories)
            {
                ApplySubcategories(category, categoryDocument, document.Version);
            }
            else
            {
                category.ReplaceItems(ToItems(categoryDocument.Items));
            }
        }

        snapshot.IsSampleData = document.IsSampleData;
        snapshot.Recalculate();
        return snapshot;
    }

    private static void ApplySubcategories(
        BudgetCategory category,
        BudgetCategoryDocument categoryDocument,
        int documentVersion)
    {
        if (ShouldSeedDefaultSubcategories(categoryDocument, documentVersion))
        {
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                var subcategoryDocument = FindSubcategory(categoryDocument, subcategory.Id);
                subcategory.ReplaceItems(subcategoryDocument is null
                    ? []
                    : ToItems(subcategoryDocument.Items));
            }

            return;
        }

        var rebuilt = new List<BudgetSubcategory>(categoryDocument.Subcategories.Count);
        for (var s = 0; s < categoryDocument.Subcategories.Count; s++)
        {
            var subcategoryDocument = categoryDocument.Subcategories[s];
            if (string.IsNullOrWhiteSpace(subcategoryDocument.Id))
            {
                continue;
            }

            var fallback = category.FindSubcategory(subcategoryDocument.Id);
            var name = FirstNonEmpty(subcategoryDocument.Name, fallback?.Name, subcategoryDocument.Id);
            var fillHex = FirstNonEmpty(subcategoryDocument.FillHex, fallback?.FillHex, SubcategoryPalette.Default.FillHex);
            var accentHex = FirstNonEmpty(
                subcategoryDocument.AccentHex,
                fallback?.AccentHex,
                SubcategoryPalette.AccentForFill(fillHex));

            rebuilt.Add(new BudgetSubcategory(
                subcategoryDocument.Id,
                name,
                fillHex,
                accentHex,
                ToItems(subcategoryDocument.Items)));
        }

        category.ReplaceSubcategories(rebuilt);
    }

    private static bool ShouldSeedDefaultSubcategories(BudgetCategoryDocument categoryDocument, int documentVersion)
    {
        if (categoryDocument.Subcategories.Count == 0)
        {
            return documentVersion < CurrentDocumentVersion;
        }

        if (documentVersion >= CurrentDocumentVersion)
        {
            return false;
        }

        for (var i = 0; i < categoryDocument.Subcategories.Count; i++)
        {
            var subcategory = categoryDocument.Subcategories[i];
            if (!string.IsNullOrWhiteSpace(subcategory.Name) || !string.IsNullOrWhiteSpace(subcategory.FillHex))
            {
                return false;
            }
        }

        return true;
    }

    private static BudgetCategoryDocument ToCategoryDocument(BudgetCategory category)
    {
        var document = new BudgetCategoryDocument { Id = category.Id };
        if (category.HasSubcategories)
        {
            for (var i = 0; i < category.Subcategories.Count; i++)
            {
                var subcategory = category.Subcategories[i];
                var subcategoryDocument = new BudgetSubcategoryDocument
                {
                    Id = subcategory.Id,
                    Name = subcategory.Name,
                    FillHex = subcategory.FillHex,
                    AccentHex = subcategory.AccentHex
                };
                AddItems(subcategoryDocument.Items, subcategory.Items);
                document.Subcategories.Add(subcategoryDocument);
            }
        }
        else
        {
            AddItems(document.Items, category.Items);
        }

        return document;
    }

    private static void AddItems(List<BudgetItemDocument> target, IReadOnlyList<BudgetItem> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            target.Add(new BudgetItemDocument
            {
                Id = item.Id,
                Name = item.Name,
                Amount = item.InputAmount,
                Period = MoneyMath.FormatPeriod(item.InputPeriod)
            });
        }
    }

    private static List<BudgetItem> ToItems(List<BudgetItemDocument> documents)
    {
        var items = new List<BudgetItem>(documents.Count);
        for (var i = 0; i < documents.Count; i++)
        {
            var document = documents[i];
            if (string.IsNullOrWhiteSpace(document.Name) || document.Amount < 0m)
            {
                continue;
            }

            if (!MoneyMath.TryParsePeriod(document.Period, out var period))
            {
                period = BudgetPeriod.Yearly;
            }

            items.Add(new BudgetItem(
                document.Id,
                document.Name.Trim(),
                MoneyMath.YearlyFromPeriod(document.Amount, period),
                document.Amount,
                period));
        }

        return items;
    }

    private static BudgetSubcategoryDocument? FindSubcategory(BudgetCategoryDocument category, string subcategoryId)
    {
        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            if (string.Equals(category.Subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                return category.Subcategories[i];
            }
        }

        return null;
    }

    private static string FirstNonEmpty(string? first, string? second, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first.Trim();
        }

        if (!string.IsNullOrWhiteSpace(second))
        {
            return second.Trim();
        }

        return fallback;
    }
}
