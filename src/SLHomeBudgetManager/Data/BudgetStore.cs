using System.Globalization;
using System.Text.Json;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

public sealed class BudgetStore
{
    public const int CurrentDocumentVersion = 6;
    private const int SubcategoryMetadataVersion = 3;
    private readonly object _saveGate = new();
    private BudgetDocument? _lastDocument;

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
            _lastDocument = document;
            if (NeedsRewrite(document) || NeedsIdentityRewrite(archive, document))
            {
                Save(archive, stampLocalEdits: false);
            }
            else
            {
                _lastDocument = ToDocument(archive);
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

    public void Save(BudgetArchive archive) => Save(archive, stampLocalEdits: true);

    internal void Save(BudgetArchive archive, bool stampLocalEdits)
    {
        lock (_saveGate)
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (stampLocalEdits)
            {
                StampLocalEdits(archive, _lastDocument);
            }

            var document = ToDocument(archive);
            var json = JsonSerializer.Serialize(document, BudgetJsonContext.Default.BudgetDocument);
            WriteAtomically(json);
            _lastDocument = document;
        }
    }

    internal string ReadJson()
        => File.Exists(FilePath) ? File.ReadAllText(FilePath) : string.Empty;

    internal void WriteJson(string json)
    {
        lock (_saveGate)
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            WriteAtomically(json);
            try
            {
                _lastDocument = JsonSerializer.Deserialize(json, BudgetJsonContext.Default.BudgetDocument);
            }
            catch (JsonException)
            {
                _lastDocument = null;
            }
        }
    }

    private void WriteAtomically(string json)
    {
        var tempPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Copy(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (IOException)
            {
            }
        }
    }

    internal static BudgetDocument ToDocument(BudgetArchive archive)
    {
        var active = archive.ActiveSnapshot;
        var document = new BudgetDocument
        {
            Version = CurrentDocumentVersion,
            Title = active.Title,
            IsSampleData = active.IsSampleData,
            SampleDataUpdatedAt = BudgetTimestamps.Format(active.SampleDataUpdatedAt),
            ActiveYear = archive.ActiveYear,
            UpdatedAt = BudgetTimestamps.Format(archive.UpdatedAt),
            Years = new Dictionary<string, BudgetYearDocument>(StringComparer.Ordinal),
            Tombstones = ToTombstoneDocuments(archive.Tombstones)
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

            var yearDocument = ToYearDocument(snapshot);
            yearDocument.Id = year.ToString(CultureInfo.InvariantCulture);
            document.Years[yearDocument.Id] = yearDocument;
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
                var archive = new BudgetArchive(activeYear, years);
                ApplyArchiveMetadata(archive, document);
                return archive;
            }
        }

        var migratedYear = BudgetArchive.CurrentCalendarYear;
        var snapshot = ApplyLegacyDocument(document);
        var legacy = BudgetArchive.FromSingleYear(snapshot, migratedYear);
        ApplyArchiveMetadata(legacy, document);
        return legacy;
    }

    internal static BudgetSnapshot ApplyLegacyDocument(BudgetDocument document)
        => ApplyYearDocument(
            new BudgetYearDocument
            {
                Title = document.Title,
                IsSampleData = document.IsSampleData,
                SampleDataUpdatedAt = document.SampleDataUpdatedAt,
                Categories = document.Categories
            },
            document.Version);

    private static bool NeedsRewrite(BudgetDocument document)
        => document.Version < CurrentDocumentVersion
            || document.Years is null
            || document.Years.Count == 0
            || document.ActiveYear is null
            || string.IsNullOrWhiteSpace(document.UpdatedAt);

    private static bool NeedsIdentityRewrite(BudgetArchive archive, BudgetDocument document)
    {
        if (document.Years is null)
        {
            return true;
        }

        foreach (var pair in document.Years)
        {
            if (pair.Value is null || string.IsNullOrWhiteSpace(pair.Value.UpdatedAt) || string.IsNullOrWhiteSpace(pair.Value.Id))
            {
                return true;
            }

            if (HasMissingIdentity(pair.Value.Categories))
            {
                return true;
            }
        }

        return HasMissingIdentity(document.Categories) || archive.YearCount == 0;
    }

    private static bool HasMissingIdentity(List<BudgetCategoryDocument>? categories)
    {
        if (categories is null)
        {
            return false;
        }

        for (var i = 0; i < categories.Count; i++)
        {
            var category = categories[i];
            if (category is null || string.IsNullOrWhiteSpace(category.Id) || string.IsNullOrWhiteSpace(category.UpdatedAt))
            {
                return true;
            }

            if (HasMissingItemIdentity(category.Items))
            {
                return true;
            }

            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                if (subcategory is null
                    || string.IsNullOrWhiteSpace(subcategory.Id)
                    || string.IsNullOrWhiteSpace(subcategory.UpdatedAt)
                    || HasMissingItemIdentity(subcategory.Items))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasMissingItemIdentity(List<BudgetItemDocument>? items)
    {
        if (items is null)
        {
            return false;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.UpdatedAt))
            {
                return true;
            }
        }

        return false;
    }

    private static BudgetYearDocument ToYearDocument(BudgetSnapshot snapshot)
    {
        var document = new BudgetYearDocument
        {
            Title = snapshot.Title,
            IsSampleData = snapshot.IsSampleData,
            SampleDataUpdatedAt = BudgetTimestamps.Format(snapshot.SampleDataUpdatedAt),
            UpdatedAt = BudgetTimestamps.Format(snapshot.UpdatedAt)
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
        snapshot.SetUpdatedAt(BudgetTimestamps.Parse(document.UpdatedAt));
        snapshot.SetSampleDataUpdatedAt(
            string.IsNullOrWhiteSpace(document.SampleDataUpdatedAt)
                ? BudgetTimestamps.Parse(document.UpdatedAt)
                : BudgetTimestamps.Parse(document.SampleDataUpdatedAt));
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
        category.SetUpdatedAt(BudgetTimestamps.Parse(categoryDocument.UpdatedAt));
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
                subcategory.SetUpdatedAt(BudgetTimestamps.Parse(subcategoryDocument?.UpdatedAt));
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

            var subcategory = new BudgetSubcategory(
                subcategoryDocument.Id,
                name,
                fillHex,
                accentHex,
                ToItems(subcategoryDocument.Items, subcategoryDocument.Id, name));
            subcategory.SetUpdatedAt(BudgetTimestamps.Parse(subcategoryDocument.UpdatedAt));
            rebuilt.Add(subcategory);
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
            SubcategoriesEnabled = category.SubcategoriesEnabled,
            UpdatedAt = BudgetTimestamps.Format(category.UpdatedAt)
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
                AccentHex = subcategory.AccentHex,
                UpdatedAt = BudgetTimestamps.Format(subcategory.UpdatedAt)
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
                SubcategoryName = subcategoryName ?? item.SubcategoryName,
                UpdatedAt = BudgetTimestamps.Format(item.UpdatedAt)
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

        var item = new BudgetItem(
            document.Id,
            document.Name.Trim(),
            MoneyMath.YearlyFromPeriod(document.Amount, period),
            document.Amount,
            period,
            document.SubcategoryId,
            document.SubcategoryName);
        item.SetUpdatedAt(BudgetTimestamps.Parse(document.UpdatedAt));
        return item;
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

    private static void ApplyArchiveMetadata(BudgetArchive archive, BudgetDocument document)
    {
        archive.SetUpdatedAt(BudgetTimestamps.Parse(document.UpdatedAt));
        ApplyDocumentSampleState(archive, document);
        if (document.Tombstones is null)
        {
            return;
        }

        var tombstones = new List<BudgetTombstone>(document.Tombstones.Count);
        for (var i = 0; i < document.Tombstones.Count; i++)
        {
            var tombstone = document.Tombstones[i];
            if (tombstone is null || string.IsNullOrWhiteSpace(tombstone.Kind) || string.IsNullOrWhiteSpace(tombstone.Id))
            {
                continue;
            }

            tombstones.Add(new BudgetTombstone(
                tombstone.Kind,
                tombstone.Id,
                BudgetTimestamps.Parse(tombstone.DeletedAt),
                tombstone.Year,
                tombstone.CategoryId));
        }

        archive.ReplaceTombstones(tombstones);
    }

    private static void ApplyDocumentSampleState(BudgetArchive archive, BudgetDocument document)
    {
        var active = archive.ActiveSnapshot;
        var documentStamp = string.IsNullOrWhiteSpace(document.SampleDataUpdatedAt)
            ? BudgetTimestamps.Parse(document.UpdatedAt)
            : BudgetTimestamps.Parse(document.SampleDataUpdatedAt);
        if (BudgetTimestamps.IsNewer(documentStamp, active.SampleDataUpdatedAt))
        {
            active.IsSampleData = document.IsSampleData;
            active.SetSampleDataUpdatedAt(documentStamp);
        }
    }

    private static List<BudgetTombstoneDocument>? ToTombstoneDocuments(List<BudgetTombstone> tombstones)
    {
        if (tombstones.Count == 0)
        {
            return null;
        }

        var documents = new List<BudgetTombstoneDocument>(tombstones.Count);
        for (var i = 0; i < tombstones.Count; i++)
        {
            var tombstone = tombstones[i];
            documents.Add(new BudgetTombstoneDocument
            {
                Kind = tombstone.Kind,
                Id = tombstone.Id,
                DeletedAt = BudgetTimestamps.Format(tombstone.DeletedAt),
                Year = tombstone.Year,
                CategoryId = tombstone.CategoryId
            });
        }

        return documents;
    }

    private static void StampLocalEdits(BudgetArchive archive, BudgetDocument? previous)
    {
        var now = BudgetTimestamps.UtcNow;
        if (previous is null)
        {
            archive.Touch(now);
            StampArchiveNow(archive, now);
            return;
        }

        var years = archive.GetYears();
        var previousYears = previous.Years ?? new Dictionary<string, BudgetYearDocument>(StringComparer.Ordinal);
        for (var i = 0; i < years.Count; i++)
        {
            var year = years[i];
            var snapshot = archive.GetYear(year);
            if (snapshot is null)
            {
                continue;
            }

            previousYears.TryGetValue(year.ToString(CultureInfo.InvariantCulture), out var previousYear);
            StampYearEdits(archive, year, snapshot, previousYear, now);
        }

        foreach (var pair in previousYears)
        {
            if (!int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
                || archive.ContainsYear(year))
            {
                continue;
            }

            archive.AddTombstone(BudgetTombstone.ForYear(year, now));
        }

        if (previous.ActiveYear != archive.ActiveYear)
        {
            archive.Touch(now);
        }
    }

    private static void StampArchiveNow(BudgetArchive archive, DateTimeOffset now)
    {
        var years = archive.GetYears();
        for (var i = 0; i < years.Count; i++)
        {
            var snapshot = archive.GetYear(years[i]);
            if (snapshot is null)
            {
                continue;
            }

            snapshot.Touch(now);
            snapshot.TouchSampleData(now);
            StampCategoryNow(snapshot.Income, now);
            for (var c = 0; c < snapshot.OutgoingCategories.Count; c++)
            {
                StampCategoryNow(snapshot.OutgoingCategories[c], now);
            }
        }
    }

    private static void StampCategoryNow(BudgetCategory category, DateTimeOffset now)
    {
        category.Touch(now);
        StampItemsNow(category.Items, now);
        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            category.Subcategories[s].Touch(now);
            StampItemsNow(category.Subcategories[s].Items, now);
        }
    }

    private static void StampItemsNow(IReadOnlyList<BudgetItem> items, DateTimeOffset now)
    {
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Touch(now);
        }
    }

    private static void StampYearEdits(
        BudgetArchive archive,
        int year,
        BudgetSnapshot snapshot,
        BudgetYearDocument? previousYear,
        DateTimeOffset now)
    {
        if (previousYear is null
            || previousYear.IsSampleData != snapshot.IsSampleData
            || !string.Equals(previousYear.Title, snapshot.Title, StringComparison.Ordinal))
        {
            snapshot.Touch(now);
        }

        if (previousYear is null || previousYear.IsSampleData != snapshot.IsSampleData)
        {
            snapshot.TouchSampleData(now);
        }

        StampCategoryEdits(archive, year, snapshot.Income, FindCategory(previousYear, snapshot.Income.Id), now);
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            var category = snapshot.OutgoingCategories[i];
            StampCategoryEdits(archive, year, category, FindCategory(previousYear, category.Id), now);
        }
    }

    private static void StampCategoryEdits(
        BudgetArchive archive,
        int year,
        BudgetCategory category,
        BudgetCategoryDocument? previous,
        DateTimeOffset now)
    {
        var enabled = previous?.SubcategoriesEnabled ?? BudgetCategory.DefaultSubcategoriesEnabled(category.Id);
        if (previous is null || enabled != category.SubcategoriesEnabled)
        {
            category.Touch(now);
        }

        var currentItems = category.CollectItems();
        var previousItems = CollectItemDocuments(previous);
        for (var i = 0; i < currentItems.Count; i++)
        {
            var item = currentItems[i];
            var previousItem = FindItemDocument(previousItems, item.Id);
            if (previousItem is null || ItemChanged(item, previousItem))
            {
                item.Touch(now);
            }
        }

        for (var i = 0; i < previousItems.Count; i++)
        {
            var previousItem = previousItems[i];
            if (string.IsNullOrWhiteSpace(previousItem.Id) || FindItem(currentItems, previousItem.Id) is not null)
            {
                continue;
            }

            archive.AddTombstone(BudgetTombstone.ForItem(year, category.Id, previousItem.Id, now));
        }

        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            var subcategory = category.Subcategories[s];
            var previousSubcategory = previous is null ? null : FindSubcategory(previous, subcategory.Id);
            if (previousSubcategory is null
                || !string.Equals(previousSubcategory.Name, subcategory.Name, StringComparison.Ordinal)
                || !string.Equals(previousSubcategory.FillHex, subcategory.FillHex, StringComparison.Ordinal)
                || !string.Equals(previousSubcategory.AccentHex, subcategory.AccentHex, StringComparison.Ordinal))
            {
                subcategory.Touch(now);
            }
        }

        if (previous is null)
        {
            return;
        }

        for (var s = 0; s < previous.Subcategories.Count; s++)
        {
            var previousSubcategory = previous.Subcategories[s];
            if (string.IsNullOrWhiteSpace(previousSubcategory.Id)
                || category.FindSubcategory(previousSubcategory.Id) is not null)
            {
                continue;
            }

            archive.AddTombstone(BudgetTombstone.ForSubcategory(year, category.Id, previousSubcategory.Id, now));
        }
    }

    private static bool ItemChanged(BudgetItem item, BudgetItemDocument previous)
    {
        if (!string.Equals(item.Name, previous.Name, StringComparison.Ordinal)
            || item.InputAmount != previous.Amount
            || !string.Equals(MoneyMath.FormatPeriod(item.InputPeriod), previous.Period, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var currentSubcategory = item.SubcategoryId ?? string.Empty;
        var previousSubcategory = previous.SubcategoryId ?? string.Empty;
        return !string.Equals(currentSubcategory, previousSubcategory, StringComparison.Ordinal);
    }

    private static BudgetCategoryDocument? FindCategory(BudgetYearDocument? year, string categoryId)
    {
        if (year is null)
        {
            return null;
        }

        for (var i = 0; i < year.Categories.Count; i++)
        {
            if (string.Equals(year.Categories[i].Id, categoryId, StringComparison.Ordinal))
            {
                return year.Categories[i];
            }
        }

        return null;
    }

    private static List<BudgetItemDocument> CollectItemDocuments(BudgetCategoryDocument? category)
    {
        var items = new List<BudgetItemDocument>();
        if (category is null)
        {
            return items;
        }

        for (var i = 0; i < category.Items.Count; i++)
        {
            items.Add(category.Items[i]);
        }

        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            var subcategoryItems = category.Subcategories[s].Items;
            for (var i = 0; i < subcategoryItems.Count; i++)
            {
                items.Add(subcategoryItems[i]);
            }
        }

        return items;
    }

    private static BudgetItemDocument? FindItemDocument(List<BudgetItemDocument> items, string itemId)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Id, itemId, StringComparison.Ordinal))
            {
                return items[i];
            }
        }

        return null;
    }

    private static BudgetItem? FindItem(List<BudgetItem> items, string itemId)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Id, itemId, StringComparison.Ordinal))
            {
                return items[i];
            }
        }

        return null;
    }
}
