using System.Globalization;
using System.Text.Json;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

public sealed class BudgetStore
{
    public const int CurrentDocumentVersion = 4;
    private const int SubcategoryMetadataVersion = 3;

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

    public BudgetArchive LoadOrSeed()
    {
        if (!File.Exists(FilePath))
        {
            var seeded = SampleBudget.CreateArchive();
            Save(seeded);
            return seeded;
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var document = JsonSerializer.Deserialize(json, BudgetJsonContext.Default.BudgetDocument);
            if (document is null)
            {
                var seeded = SampleBudget.CreateArchive();
                Save(seeded);
                return seeded;
            }

            var archive = ApplyDocument(document);
            if (NeedsRewrite(document))
            {
                Save(archive);
            }

            return archive;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            var seeded = SampleBudget.CreateArchive();
            Save(seeded);
            return seeded;
        }
    }

    public void Save(BudgetArchive archive)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(ToDocument(archive), BudgetJsonContext.Default.BudgetDocument);
        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, FilePath, overwrite: true);
        File.Delete(tempPath);
    }

    internal static BudgetDocument ToDocument(BudgetArchive archive)
    {
        var active = archive.ActiveSnapshot;
        var document = new BudgetDocument
        {
            Version = CurrentDocumentVersion,
            Title = active.Title,
            IsSampleData = active.IsSampleData,
            ActiveYear = archive.ActiveYear,
            Years = new Dictionary<string, BudgetYearDocument>(StringComparer.Ordinal)
        };

        var years = archive.GetYears();
        for (var i = 0; i < years.Count; i++)
        {
            var year = years[i];
            var snapshot = archive.GetYear(year);
            if (snapshot is null)
            {
                continue;
            }

            document.Years[year.ToString(CultureInfo.InvariantCulture)] = ToYearDocument(snapshot);
        }

        CopyCategories(document.Categories, ToYearDocument(active).Categories);
        return document;
    }

    internal static BudgetArchive ApplyDocument(BudgetDocument document)
    {
        if (document.Years is not null && document.Years.Count > 0)
        {
            var years = new Dictionary<int, BudgetSnapshot>();
            foreach (var pair in document.Years)
            {
                if (!int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
                    || !BudgetArchive.IsValidYear(year)
                    || pair.Value is null)
                {
                    continue;
                }

                years[year] = ApplyYearDocument(pair.Value, document.Version);
            }

            if (years.Count > 0)
            {
                var activeYear = document.ActiveYear ?? BudgetArchive.CurrentCalendarYear;
                return new BudgetArchive(activeYear, years);
            }
        }

        var migratedYear = BudgetArchive.CurrentCalendarYear;
        var snapshot = ApplyLegacyDocument(document);
        return BudgetArchive.FromSingleYear(snapshot, migratedYear);
    }

    internal static BudgetSnapshot ApplyLegacyDocument(BudgetDocument document)
        => ApplyYearDocument(
            new BudgetYearDocument
            {
                Title = document.Title,
                IsSampleData = document.IsSampleData,
                Categories = document.Categories
            },
            document.Version);

    private static bool NeedsRewrite(BudgetDocument document)
        => document.Version < CurrentDocumentVersion
            || document.Years is null
            || document.Years.Count == 0
            || document.ActiveYear is null;

    private static BudgetYearDocument ToYearDocument(BudgetSnapshot snapshot)
    {
        var document = new BudgetYearDocument
        {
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

    private static BudgetSnapshot ApplyYearDocument(BudgetYearDocument document, int documentVersion)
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

            ApplyCategory(category, categoryDocument, documentVersion);
        }

        snapshot.IsSampleData = document.IsSampleData;
        snapshot.Recalculate();
        return snapshot;
    }

    private static void ApplyCategory(
        BudgetCategory category,
        BudgetCategoryDocument categoryDocument,
        int documentVersion)
    {
        var enabled = categoryDocument.SubcategoriesEnabled
            ?? BudgetCategory.DefaultSubcategoriesEnabled(category.Id);
        category.SetSubcategoriesEnabled(enabled);

        ApplySubcategories(category, categoryDocument, documentVersion);
        ApplyUngroupedItems(category, categoryDocument);
        category.StampSubcategoryAssignments();
        category.Recalculate();
    }

    private static void ApplySubcategories(
        BudgetCategory category,
        BudgetCategoryDocument categoryDocument,
        int documentVersion)
    {
        if (ShouldSeedDefaultSubcategories(category, categoryDocument, documentVersion))
        {
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                var subcategoryDocument = FindSubcategory(categoryDocument, subcategory.Id);
                subcategory.ReplaceItems(subcategoryDocument is null
                    ? []
                    : ToItems(subcategoryDocument.Items, subcategory.Id, subcategory.Name));
            }

            return;
        }

        var rebuilt = new List<BudgetSubcategory>(categoryDocument.Subcategories.Count);
        for (var s = 0; s < categoryDocument.Subcategories.Count; s++)
        {
            var subcategoryDocument = categoryDocument.Subcategories[s];
            if (string.IsNullOrWhiteSpace(subcategoryDocument.Id)
                || BudgetCategory.IsUncategorizedId(subcategoryDocument.Id))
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
                ToItems(subcategoryDocument.Items, subcategoryDocument.Id, name)));
        }

        category.ReplaceSubcategories(rebuilt);
    }

    private static void ApplyUngroupedItems(BudgetCategory category, BudgetCategoryDocument categoryDocument)
    {
        var ungrouped = new List<BudgetItem>();
        var documents = categoryDocument.Items;
        for (var i = 0; i < documents.Count; i++)
        {
            var item = ToItem(documents[i]);
            if (item is null)
            {
                continue;
            }

            var subcategoryId = documents[i].SubcategoryId;
            if (!string.IsNullOrWhiteSpace(subcategoryId)
                && !BudgetCategory.IsUncategorizedId(subcategoryId))
            {
                var subcategory = category.FindSubcategory(subcategoryId);
                if (subcategory is not null && subcategory.FindItem(item.Id) is null)
                {
                    item.AssignSubcategory(subcategory.Id, subcategory.Name);
                    subcategory.AddItem(item);
                    continue;
                }
            }

            ungrouped.Add(item);
        }

        category.ReplaceItems(ungrouped);
    }

    private static bool ShouldSeedDefaultSubcategories(
        BudgetCategory category,
        BudgetCategoryDocument categoryDocument,
        int documentVersion)
    {
        if (!string.Equals(category.Id, SampleBudget.LivingExpensesId, StringComparison.Ordinal))
        {
            return false;
        }

        if (categoryDocument.Subcategories.Count == 0)
        {
            return documentVersion < SubcategoryMetadataVersion;
        }

        if (documentVersion >= SubcategoryMetadataVersion)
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
        category.StampSubcategoryAssignments();
        var document = new BudgetCategoryDocument
        {
            Id = category.Id,
            SubcategoriesEnabled = category.SubcategoriesEnabled
        };

        AddItems(document.Items, category.Items, subcategoryId: null, subcategoryName: null);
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
            AddItems(subcategoryDocument.Items, subcategory.Items, subcategory.Id, subcategory.Name);
            document.Subcategories.Add(subcategoryDocument);
        }

        return document;
    }

    private static void AddItems(
        List<BudgetItemDocument> target,
        IReadOnlyList<BudgetItem> items,
        string? subcategoryId,
        string? subcategoryName)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            target.Add(new BudgetItemDocument
            {
                Id = item.Id,
                Name = item.Name,
                Amount = item.InputAmount,
                Period = MoneyMath.FormatPeriod(item.InputPeriod),
                SubcategoryId = subcategoryId ?? item.SubcategoryId,
                SubcategoryName = subcategoryName ?? item.SubcategoryName
            });
        }
    }

    private static List<BudgetItem> ToItems(
        List<BudgetItemDocument> documents,
        string subcategoryId,
        string subcategoryName)
    {
        var items = new List<BudgetItem>(documents.Count);
        for (var i = 0; i < documents.Count; i++)
        {
            var item = ToItem(documents[i]);
            if (item is null)
            {
                continue;
            }

            item.AssignSubcategory(subcategoryId, subcategoryName);
            items.Add(item);
        }

        return items;
    }

    private static BudgetItem? ToItem(BudgetItemDocument document)
    {
        if (string.IsNullOrWhiteSpace(document.Name) || document.Amount < 0m)
        {
            return null;
        }

        if (!MoneyMath.TryParsePeriod(document.Period, out var period))
        {
            period = BudgetPeriod.Yearly;
        }

        return new BudgetItem(
            document.Id,
            document.Name.Trim(),
            MoneyMath.YearlyFromPeriod(document.Amount, period),
            document.Amount,
            period,
            document.SubcategoryId,
            document.SubcategoryName);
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

    private static void CopyCategories(List<BudgetCategoryDocument> target, List<BudgetCategoryDocument> source)
    {
        target.Clear();
        for (var i = 0; i < source.Count; i++)
        {
            target.Add(source[i]);
        }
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
