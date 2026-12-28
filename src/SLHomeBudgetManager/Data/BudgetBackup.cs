using System.Globalization;
using System.Text.Json;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class BudgetBackup
{
    public const string FileNamePrefix = "SLHomeBudget-Backup-";

    private static readonly string[] RequiredCategoryIds =
    [
        SampleBudget.IncomeId,
        SampleBudget.LivingExpensesId,
        SampleBudget.DebtId,
        SampleBudget.SavingsId,
        SampleBudget.CharityId,
        SampleBudget.EntertainmentId
    ];

    public static string SuggestedFileName(DateTime? date = null)
        => FileNamePrefix + (date ?? DateTime.Now).ToString("yyyy-MM-dd") + ".json";

    public static string Serialize(BudgetArchive archive)
        => JsonSerializer.Serialize(BudgetStore.ToDocument(archive), BudgetJsonContext.Default.BudgetDocument);

    public static void WriteFile(string filePath, BudgetArchive archive)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = Serialize(archive);
        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, filePath, overwrite: true);
        File.Delete(tempPath);
    }

    public static bool TryReadFile(string filePath, out BudgetArchive? archive, out string error)
    {
        archive = null;
        error = string.Empty;

        try
        {
            if (!File.Exists(filePath))
            {
                error = "Could not read the backup file.";
                return false;
            }

            var json = File.ReadAllText(filePath);
            return TryParse(json, out archive, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Could not read the backup file.";
            return false;
        }
    }

    public static bool TryParse(string json, out BudgetArchive? archive, out string error)
    {
        archive = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "This file is not a valid budget backup.";
            return false;
        }

        BudgetDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, BudgetJsonContext.Default.BudgetDocument);
        }
        catch (JsonException)
        {
            error = "This file is not a valid budget backup.";
            return false;
        }

        if (document is null)
        {
            error = "This file is not a valid budget backup.";
            return false;
        }

        if (!TryValidate(document, out error))
        {
            return false;
        }

        archive = BudgetStore.ApplyDocument(document);
        return true;
    }

    public static int CountItems(BudgetSnapshot snapshot)
    {
        var count = snapshot.Income.ItemCount;
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            count += snapshot.OutgoingCategories[i].ItemCount;
        }

        return count;
    }

    public static int CountItems(BudgetArchive archive)
    {
        var count = 0;
        var years = archive.GetYears();
        for (var i = 0; i < years.Count; i++)
        {
            var snapshot = archive.GetYear(years[i]);
            if (snapshot is not null)
            {
                count += CountItems(snapshot);
            }
        }

        return count;
    }

    public static string FormatYearItemSummary(int yearCount, int itemCount)
    {
        var yearLabel = yearCount == 1 ? "1 year" : yearCount + " years";
        var itemLabel = itemCount == 1 ? "1 item" : itemCount + " items";
        return yearLabel + ", " + itemLabel;
    }

    private static bool TryValidate(BudgetDocument document, out string error)
    {
        error = string.Empty;

        if (document.Version < 1 || document.Version > BudgetStore.CurrentDocumentVersion)
        {
            error = "This backup is missing required budget data.";
            return false;
        }

        if (document.Years is not null && document.Years.Count > 0)
        {
            var validYears = 0;
            foreach (var pair in document.Years)
            {
                if (!int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
                    || !BudgetArchive.IsValidYear(year)
                    || pair.Value is null)
                {
                    error = "This backup is missing required budget data.";
                    return false;
                }

                if (!TryValidateCategories(pair.Value.Categories, out error))
                {
                    return false;
                }

                validYears++;
            }

            if (validYears == 0)
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            if (document.ActiveYear is int activeYear
                && (!BudgetArchive.IsValidYear(activeYear)
                    || !document.Years.ContainsKey(activeYear.ToString(CultureInfo.InvariantCulture))))
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            return true;
        }

        return TryValidateCategories(document.Categories, out error);
    }

    private static bool TryValidateCategories(List<BudgetCategoryDocument>? categories, out string error)
    {
        error = string.Empty;

        if (categories is null || categories.Count == 0)
        {
            error = "This backup is missing required budget data.";
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < categories.Count; i++)
        {
            var category = categories[i];
            if (category is null || string.IsNullOrWhiteSpace(category.Id))
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            if (!IsRequiredCategory(category.Id) || !seen.Add(category.Id))
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            if (category.Items is null || category.Subcategories is null)
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            if (!TryValidateItems(category.Items, out error) || !TryValidateSubcategories(category.Subcategories, out error))
            {
                return false;
            }
        }

        for (var i = 0; i < RequiredCategoryIds.Length; i++)
        {
            if (!seen.Contains(RequiredCategoryIds[i]))
            {
                error = "This backup is missing required budget data.";
                return false;
            }
        }

        return true;
    }

    private static bool TryValidateSubcategories(List<BudgetSubcategoryDocument> subcategories, out string error)
    {
        error = string.Empty;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < subcategories.Count; i++)
        {
            var subcategory = subcategories[i];
            if (subcategory is null
                || string.IsNullOrWhiteSpace(subcategory.Id)
                || BudgetCategory.IsUncategorizedId(subcategory.Id)
                || !seen.Add(subcategory.Id)
                || subcategory.Items is null)
            {
                error = "This backup is missing required budget data.";
                return false;
            }

            if (!TryValidateItems(subcategory.Items, out error))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryValidateItems(List<BudgetItemDocument> items, out string error)
    {
        error = string.Empty;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null
                || string.IsNullOrWhiteSpace(item.Name)
                || item.Amount < 0m
                || (!string.IsNullOrWhiteSpace(item.Period) && !MoneyMath.TryParsePeriod(item.Period, out _)))
            {
                error = "This backup is missing required budget data.";
                return false;
            }
        }

        return true;
    }

    private static bool IsRequiredCategory(string categoryId)
    {
        for (var i = 0; i < RequiredCategoryIds.Length; i++)
        {
            if (string.Equals(RequiredCategoryIds[i], categoryId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
