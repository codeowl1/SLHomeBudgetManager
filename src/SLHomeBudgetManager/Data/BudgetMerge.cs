using System.Globalization;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class BudgetMerge
{
    public static BudgetDocument Merge(BudgetDocument local, BudgetDocument remote)
    {
        var merged = new BudgetDocument
        {
            Version = BudgetStore.CurrentDocumentVersion,
            Years = new Dictionary<string, BudgetYearDocument>(StringComparer.Ordinal),
            Tombstones = MergeTombstones(local.Tombstones, remote.Tombstones)
        };

        var yearKeys = CollectYearKeys(local, remote);
        for (var i = 0; i < yearKeys.Count; i++)
        {
            var key = yearKeys[i];
            if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
                || !BudgetArchive.IsValidYear(year))
            {
                continue;
            }

            var localYear = FindYear(local, key);
            var remoteYear = FindYear(remote, key);
            var tombstone = FindTombstone(merged.Tombstones, BudgetTombstone.YearKind, key, year, categoryId: null);
            var localStamp = BudgetTimestamps.Parse(localYear?.UpdatedAt);
            var remoteStamp = BudgetTimestamps.Parse(remoteYear?.UpdatedAt);
            var newestYear = BudgetTimestamps.IsNewer(remoteStamp, localStamp) ? remoteYear : localYear ?? remoteYear;
            if (tombstone is not null
                && (newestYear is null || !BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(newestYear.UpdatedAt), BudgetTimestamps.Parse(tombstone.DeletedAt))))
            {
                continue;
            }

            if (localYear is null && remoteYear is null)
            {
                continue;
            }

            merged.Years[key] = MergeYear(year, localYear, remoteYear, merged.Tombstones);
        }

        if (merged.Years.Count == 0)
        {
            var fallback = local.Years is { Count: > 0 } ? local : remote;
            return StampOverwrite(CloneDocument(fallback), BudgetTimestamps.UtcNow);
        }

        var localActive = local.ActiveYear;
        var remoteActive = remote.ActiveYear;
        var localArchiveStamp = BudgetTimestamps.Parse(local.UpdatedAt);
        var remoteArchiveStamp = BudgetTimestamps.Parse(remote.UpdatedAt);
        var preferredActive = BudgetTimestamps.IsNewer(remoteArchiveStamp, localArchiveStamp) ? remoteActive : localActive;
        if (preferredActive is int active && merged.Years.ContainsKey(active.ToString(CultureInfo.InvariantCulture)))
        {
            merged.ActiveYear = active;
        }
        else
        {
            merged.ActiveYear = FirstYear(merged);
        }

        var activeYear = merged.Years[merged.ActiveYear.Value.ToString(CultureInfo.InvariantCulture)];
        merged.Title = activeYear.Title;
        MergeDocumentSampleState(merged, local, remote, activeYear);
        merged.UpdatedAt = BudgetTimestamps.Format(
            BudgetTimestamps.IsNewer(remoteArchiveStamp, localArchiveStamp) ? remoteArchiveStamp : localArchiveStamp);
        CopyCategories(merged.Categories, activeYear.Categories);
        return merged;
    }

    public static bool SameContent(BudgetDocument left, BudgetDocument right)
        => string.Equals(CanonicalSerialize(left), CanonicalSerialize(right), StringComparison.Ordinal);

    public static string CanonicalSerialize(BudgetDocument document)
        => Serialize(CanonicalClone(document));

    public static BudgetDocument StampOverwrite(BudgetDocument document, DateTimeOffset stamp)
    {
        var formatted = BudgetTimestamps.Format(stamp);
        document.Version = BudgetStore.CurrentDocumentVersion;
        document.UpdatedAt = formatted;
        document.SampleDataUpdatedAt = formatted;
        document.Tombstones = [];
        if (document.Years is not null)
        {
            foreach (var pair in document.Years)
            {
                if (pair.Value is null)
                {
                    continue;
                }

                pair.Value.Id = pair.Key;
                pair.Value.UpdatedAt = formatted;
                pair.Value.SampleDataUpdatedAt = formatted;
                StampCategories(pair.Value.Categories, formatted);
            }
        }

        StampCategories(document.Categories, formatted);
        return document;
    }

    public static string Serialize(BudgetDocument document)
        => System.Text.Json.JsonSerializer.Serialize(document, BudgetJsonContext.Default.BudgetDocument);

    public static BudgetDocument? Deserialize(string json)
        => System.Text.Json.JsonSerializer.Deserialize(json, BudgetJsonContext.Default.BudgetDocument);

    public static BudgetDocument CloneDocument(BudgetDocument document)
        => Deserialize(Serialize(document)) ?? new BudgetDocument();

    private static BudgetYearDocument MergeYear(
        int year,
        BudgetYearDocument? local,
        BudgetYearDocument? remote,
        List<BudgetTombstoneDocument>? tombstones)
    {
        var localStamp = BudgetTimestamps.Parse(local?.UpdatedAt);
        var remoteStamp = BudgetTimestamps.Parse(remote?.UpdatedAt);
        var winner = BudgetTimestamps.IsNewer(remoteStamp, localStamp) ? remote ?? local : local ?? remote;
        var localSampleStamp = SampleStateStamp(local);
        var remoteSampleStamp = SampleStateStamp(remote);
        var sampleWinner = BudgetTimestamps.IsNewer(remoteSampleStamp, localSampleStamp) ? remote ?? local : local ?? remote;
        var merged = new BudgetYearDocument
        {
            Id = year.ToString(CultureInfo.InvariantCulture),
            Title = winner?.Title ?? "Budget Summary",
            IsSampleData = sampleWinner?.IsSampleData ?? false,
            SampleDataUpdatedAt = BudgetTimestamps.Format(
                BudgetTimestamps.IsNewer(remoteSampleStamp, localSampleStamp) ? remoteSampleStamp : localSampleStamp),
            UpdatedAt = BudgetTimestamps.Format(BudgetTimestamps.IsNewer(remoteStamp, localStamp) ? remoteStamp : localStamp)
        };

        var categoryIds = CollectCategoryIds(local, remote);
        for (var i = 0; i < categoryIds.Count; i++)
        {
            var categoryId = categoryIds[i];
            merged.Categories.Add(MergeCategory(
                year,
                categoryId,
                FindCategory(local, categoryId),
                FindCategory(remote, categoryId),
                tombstones));
        }

        return merged;
    }

    private static BudgetCategoryDocument MergeCategory(
        int year,
        string categoryId,
        BudgetCategoryDocument? local,
        BudgetCategoryDocument? remote,
        List<BudgetTombstoneDocument>? tombstones)
    {
        var localStamp = BudgetTimestamps.Parse(local?.UpdatedAt);
        var remoteStamp = BudgetTimestamps.Parse(remote?.UpdatedAt);
        var winner = BudgetTimestamps.IsNewer(remoteStamp, localStamp) ? remote ?? local : local ?? remote;
        var merged = new BudgetCategoryDocument
        {
            Id = categoryId,
            SubcategoriesEnabled = winner?.SubcategoriesEnabled,
            UpdatedAt = BudgetTimestamps.Format(BudgetTimestamps.IsNewer(remoteStamp, localStamp) ? remoteStamp : localStamp)
        };

        var subcategoryIds = CollectSubcategoryIds(local, remote);
        for (var i = 0; i < subcategoryIds.Count; i++)
        {
            var subcategoryId = subcategoryIds[i];
            var tombstone = FindTombstone(tombstones, BudgetTombstone.SubcategoryKind, subcategoryId, year, categoryId);
            var localSub = FindSubcategory(local, subcategoryId);
            var remoteSub = FindSubcategory(remote, subcategoryId);
            var newest = NewerSubcategory(localSub, remoteSub);
            if (tombstone is not null
                && (newest is null || !BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(newest.UpdatedAt), BudgetTimestamps.Parse(tombstone.DeletedAt))))
            {
                continue;
            }

            if (newest is null)
            {
                continue;
            }

            merged.Subcategories.Add(MergeSubcategory(localSub, remoteSub));
        }

        MergeItems(
            year,
            categoryId,
            CollectItems(local),
            CollectItems(remote),
            tombstones,
            merged.Items,
            merged.Subcategories);
        return merged;
    }

    private static BudgetSubcategoryDocument MergeSubcategory(
        BudgetSubcategoryDocument? local,
        BudgetSubcategoryDocument? remote)
    {
        var winner = NewerSubcategory(local, remote) ?? local ?? remote ?? new BudgetSubcategoryDocument();
        return new BudgetSubcategoryDocument
        {
            Id = winner.Id,
            Name = winner.Name,
            FillHex = winner.FillHex,
            AccentHex = winner.AccentHex,
            UpdatedAt = winner.UpdatedAt
        };
    }

    private static void MergeItems(
        int year,
        string categoryId,
        List<BudgetItemDocument> localItems,
        List<BudgetItemDocument> remoteItems,
        List<BudgetTombstoneDocument>? tombstones,
        List<BudgetItemDocument> ungroupedTarget,
        List<BudgetSubcategoryDocument>? groupedTarget)
    {
        var ids = CollectItemIds(localItems, remoteItems);
        if (groupedTarget is not null)
        {
            for (var s = 0; s < groupedTarget.Count; s++)
            {
                ids.UnionWith(CollectItemIds(groupedTarget[s].Items, []));
            }
        }

        foreach (var itemId in ids)
        {
            var localItem = FindItem(localItems, itemId);
            var remoteItem = FindItem(remoteItems, itemId);
            var winner = NewerItem(localItem, remoteItem);
            var tombstone = FindTombstone(tombstones, BudgetTombstone.ItemKind, itemId, year, categoryId);
            if (tombstone is not null
                && (winner is null || !BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(winner.UpdatedAt), BudgetTimestamps.Parse(tombstone.DeletedAt))))
            {
                continue;
            }

            if (winner is null)
            {
                continue;
            }

            PlaceMergedItem(winner, ungroupedTarget, groupedTarget);
        }
    }

    private static void PlaceMergedItem(
        BudgetItemDocument item,
        List<BudgetItemDocument> ungroupedTarget,
        List<BudgetSubcategoryDocument>? groupedTarget)
    {
        if (groupedTarget is not null
            && !string.IsNullOrWhiteSpace(item.SubcategoryId)
            && !BudgetCategory.IsUncategorizedId(item.SubcategoryId))
        {
            for (var i = 0; i < groupedTarget.Count; i++)
            {
                if (string.Equals(groupedTarget[i].Id, item.SubcategoryId, StringComparison.Ordinal))
                {
                    groupedTarget[i].Items.Add(CloneItem(item));
                    return;
                }
            }
        }

        ungroupedTarget.Add(CloneItem(item));
    }

    private static BudgetItemDocument CloneItem(BudgetItemDocument item)
        => new()
        {
            Id = item.Id,
            Name = item.Name,
            Amount = item.Amount,
            Period = item.Period,
            SubcategoryId = item.SubcategoryId,
            SubcategoryName = item.SubcategoryName,
            UpdatedAt = item.UpdatedAt
        };

    private static List<BudgetTombstoneDocument> MergeTombstones(
        List<BudgetTombstoneDocument>? local,
        List<BudgetTombstoneDocument>? remote)
    {
        var merged = new List<BudgetTombstoneDocument>();
        AddTombstones(merged, local);
        AddTombstones(merged, remote);
        return merged;
    }

    private static void AddTombstones(List<BudgetTombstoneDocument> target, List<BudgetTombstoneDocument>? source)
    {
        if (source is null)
        {
            return;
        }

        for (var i = 0; i < source.Count; i++)
        {
            var candidate = source[i];
            if (candidate is null || string.IsNullOrWhiteSpace(candidate.Kind) || string.IsNullOrWhiteSpace(candidate.Id))
            {
                continue;
            }

            var existing = FindTombstone(target, candidate.Kind, candidate.Id, candidate.Year, candidate.CategoryId);
            if (existing is null)
            {
                target.Add(new BudgetTombstoneDocument
                {
                    Kind = candidate.Kind,
                    Id = candidate.Id,
                    DeletedAt = candidate.DeletedAt,
                    Year = candidate.Year,
                    CategoryId = candidate.CategoryId
                });
                continue;
            }

            if (BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(candidate.DeletedAt), BudgetTimestamps.Parse(existing.DeletedAt)))
            {
                existing.DeletedAt = candidate.DeletedAt;
            }
        }
    }

    private static BudgetTombstoneDocument? FindTombstone(
        List<BudgetTombstoneDocument>? tombstones,
        string kind,
        string id,
        int? year,
        string? categoryId)
    {
        if (tombstones is null)
        {
            return null;
        }

        for (var i = 0; i < tombstones.Count; i++)
        {
            var tombstone = tombstones[i];
            if (string.Equals(tombstone.Kind, kind, StringComparison.Ordinal)
                && string.Equals(tombstone.Id, id, StringComparison.Ordinal)
                && tombstone.Year == year
                && string.Equals(tombstone.CategoryId ?? string.Empty, categoryId ?? string.Empty, StringComparison.Ordinal))
            {
                return tombstone;
            }
        }

        return null;
    }

    private static List<string> CollectYearKeys(BudgetDocument local, BudgetDocument remote)
    {
        var keys = new List<string>();
        AddYearKeys(keys, local);
        AddYearKeys(keys, remote);
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    private static void AddYearKeys(List<string> keys, BudgetDocument document)
    {
        if (document.Years is null)
        {
            return;
        }

        foreach (var pair in document.Years)
        {
            if (!keys.Contains(pair.Key))
            {
                keys.Add(pair.Key);
            }
        }
    }

    private static BudgetYearDocument? FindYear(BudgetDocument document, string key)
    {
        if (document.Years is not null && document.Years.TryGetValue(key, out var year))
        {
            return year;
        }

        return null;
    }

    private static int FirstYear(BudgetDocument document)
    {
        var years = new List<int>();
        if (document.Years is not null)
        {
            foreach (var pair in document.Years)
            {
                if (int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
                {
                    years.Add(year);
                }
            }
        }

        years.Sort();
        return years.Count == 0 ? BudgetArchive.CurrentCalendarYear : years[0];
    }

    private static List<string> CollectCategoryIds(BudgetYearDocument? local, BudgetYearDocument? remote)
    {
        var ids = new List<string>();
        AddCategoryIds(ids, local);
        AddCategoryIds(ids, remote);
        return ids;
    }

    private static void AddCategoryIds(List<string> ids, BudgetYearDocument? year)
    {
        if (year is null)
        {
            return;
        }

        for (var i = 0; i < year.Categories.Count; i++)
        {
            var id = year.Categories[i].Id;
            if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }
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

    private static List<string> CollectSubcategoryIds(BudgetCategoryDocument? local, BudgetCategoryDocument? remote)
    {
        var ids = new List<string>();
        AddSubcategoryIds(ids, local);
        AddSubcategoryIds(ids, remote);
        return ids;
    }

    private static void AddSubcategoryIds(List<string> ids, BudgetCategoryDocument? category)
    {
        if (category is null)
        {
            return;
        }

        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            var id = category.Subcategories[i].Id;
            if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }
    }

    private static BudgetSubcategoryDocument? FindSubcategory(BudgetCategoryDocument? category, string subcategoryId)
    {
        if (category is null)
        {
            return null;
        }

        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            if (string.Equals(category.Subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                return category.Subcategories[i];
            }
        }

        return null;
    }

    private static BudgetSubcategoryDocument? NewerSubcategory(BudgetSubcategoryDocument? local, BudgetSubcategoryDocument? remote)
    {
        if (local is null)
        {
            return remote;
        }

        if (remote is null)
        {
            return local;
        }

        return BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(remote.UpdatedAt), BudgetTimestamps.Parse(local.UpdatedAt))
            ? remote
            : local;
    }

    private static HashSet<string> CollectItemIds(List<BudgetItemDocument> local, List<BudgetItemDocument> remote)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        AddItemIds(ids, local);
        AddItemIds(ids, remote);
        return ids;
    }

    private static void AddItemIds(HashSet<string> ids, List<BudgetItemDocument> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(items[i].Id))
            {
                ids.Add(items[i].Id);
            }
        }
    }

    private static List<BudgetItemDocument> CollectItems(BudgetCategoryDocument? category)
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

    private static BudgetItemDocument? FindItem(List<BudgetItemDocument> items, string itemId)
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

    private static BudgetItemDocument? NewerItem(BudgetItemDocument? local, BudgetItemDocument? remote)
    {
        if (local is null)
        {
            return remote;
        }

        if (remote is null)
        {
            return local;
        }

        return BudgetTimestamps.IsNewer(BudgetTimestamps.Parse(remote.UpdatedAt), BudgetTimestamps.Parse(local.UpdatedAt))
            ? remote
            : local;
    }

    private static void StampCategories(List<BudgetCategoryDocument> categories, string formatted)
    {
        for (var i = 0; i < categories.Count; i++)
        {
            var category = categories[i];
            category.UpdatedAt = formatted;
            for (var itemIndex = 0; itemIndex < category.Items.Count; itemIndex++)
            {
                category.Items[itemIndex].UpdatedAt = formatted;
            }

            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                subcategory.UpdatedAt = formatted;
                for (var itemIndex = 0; itemIndex < subcategory.Items.Count; itemIndex++)
                {
                    subcategory.Items[itemIndex].UpdatedAt = formatted;
                }
            }
        }
    }

    private static void CopyCategories(List<BudgetCategoryDocument> target, List<BudgetCategoryDocument> source)
    {
        target.Clear();
        for (var i = 0; i < source.Count; i++)
        {
            target.Add(source[i]);
        }
    }

    private static void MergeDocumentSampleState(
        BudgetDocument merged,
        BudgetDocument local,
        BudgetDocument remote,
        BudgetYearDocument activeYear)
    {
        var localStamp = DocumentSampleStateStamp(local);
        var remoteStamp = DocumentSampleStateStamp(remote);
        var remoteWins = BudgetTimestamps.IsNewer(remoteStamp, localStamp);
        var documentSample = remoteWins ? remote.IsSampleData : local.IsSampleData;
        var documentStamp = remoteWins ? remoteStamp : localStamp;
        var yearStamp = SampleStateStamp(activeYear);
        if (BudgetTimestamps.IsNewer(documentStamp, yearStamp))
        {
            activeYear.IsSampleData = documentSample;
            activeYear.SampleDataUpdatedAt = BudgetTimestamps.Format(documentStamp);
            merged.IsSampleData = documentSample;
            merged.SampleDataUpdatedAt = BudgetTimestamps.Format(documentStamp);
            return;
        }

        merged.IsSampleData = activeYear.IsSampleData;
        merged.SampleDataUpdatedAt = activeYear.SampleDataUpdatedAt ?? BudgetTimestamps.Format(yearStamp);
    }

    private static DateTimeOffset SampleStateStamp(BudgetYearDocument? year)
    {
        if (year is null)
        {
            return BudgetTimestamps.Migrated;
        }

        return string.IsNullOrWhiteSpace(year.SampleDataUpdatedAt)
            ? BudgetTimestamps.Parse(year.UpdatedAt)
            : BudgetTimestamps.Parse(year.SampleDataUpdatedAt);
    }

    private static DateTimeOffset DocumentSampleStateStamp(BudgetDocument document)
        => string.IsNullOrWhiteSpace(document.SampleDataUpdatedAt)
            ? BudgetTimestamps.Parse(document.UpdatedAt)
            : BudgetTimestamps.Parse(document.SampleDataUpdatedAt);

    private static BudgetDocument CanonicalClone(BudgetDocument document)
    {
        var clone = CloneDocument(document);
        clone.Version = BudgetStore.CurrentDocumentVersion;
        if (clone.Years is not null)
        {
            var ordered = new Dictionary<string, BudgetYearDocument>(StringComparer.Ordinal);
            var keys = new List<string>(clone.Years.Keys);
            keys.Sort(StringComparer.Ordinal);
            for (var i = 0; i < keys.Count; i++)
            {
                var year = clone.Years[keys[i]];
                if (year is null)
                {
                    continue;
                }

                year.Id = keys[i];
                SortYear(year);
                ordered[keys[i]] = year;
            }

            clone.Years = ordered;
        }

        SortCategories(clone.Categories);
        if (clone.Tombstones is not null)
        {
            clone.Tombstones.Sort(CompareTombstones);
        }

        return clone;
    }

    private static void SortYear(BudgetYearDocument year) => SortCategories(year.Categories);

    private static void SortCategories(List<BudgetCategoryDocument> categories)
    {
        categories.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
        for (var i = 0; i < categories.Count; i++)
        {
            var category = categories[i];
            category.Items.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
            category.Subcategories.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                category.Subcategories[s].Items.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
            }
        }
    }

    private static int CompareTombstones(BudgetTombstoneDocument left, BudgetTombstoneDocument right)
    {
        var kind = string.CompareOrdinal(left.Kind, right.Kind);
        if (kind != 0)
        {
            return kind;
        }

        var id = string.CompareOrdinal(left.Id, right.Id);
        if (id != 0)
        {
            return id;
        }

        var year = (left.Year ?? 0).CompareTo(right.Year ?? 0);
        return year != 0 ? year : string.CompareOrdinal(left.CategoryId, right.CategoryId);
    }
}
