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

    public static string Serialize(BudgetSnapshot snapshot)
        => JsonSerializer.Serialize(BudgetStore.ToDocument(snapshot), BudgetJsonContext.Default.BudgetDocument);

    public static void WriteFile(string filePath, BudgetSnapshot snapshot)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = Serialize(snapshot);
        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Copy(tempPath, filePath, overwrite: true);
        File.Delete(tempPath);
    }

    public static bool TryReadFile(string filePath, out BudgetSnapshot? snapshot, out string error)
    {
        snapshot = null;
        error = string.Empty;

        try
        {
            if (!File.Exists(filePath))
            {
                error = "Could not read the backup file.";
                return false;
            }

            var json = File.ReadAllText(filePath);
            return TryParse(json, out snapshot, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Could not read the backup file.";
            return false;
        }
    }

    public static bool TryParse(string json, out BudgetSnapshot? snapshot, out string error)
    {
        snapshot = null;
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

        snapshot = BudgetStore.ApplyDocument(document);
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

    private static bool TryValidate(BudgetDocument document, out string error)
    {
        error = string.Empty;

        if (document.Version < 1 || document.Version > BudgetStore.CurrentDocumentVersion)
        {
            error = "This backup is missing required budget data.";
            return false;
        }

        if (document.Categories is null || document.Categories.Count == 0)
        {
            error = "This backup is missing required budget data.";
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < document.Categories.Count; i++)
        {
            var category = document.Categories[i];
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
