using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal enum BudgetResetKind
{
    Sample,
    ClearItems,
    ClearItemsAndUserSubcategories
}

internal static class BudgetReset
{
    public static BudgetArchive Create(BudgetArchive previous, BudgetResetKind kind)
    {
        var next = kind switch
        {
            BudgetResetKind.Sample => SampleBudget.CreateArchive(),
            BudgetResetKind.ClearItems => ClearItems(previous),
            _ => ClearItemsAndUserSubcategories(previous)
        };
        ApplyDeletionTombstones(previous, next);
        StampNow(next);
        return next;
    }

    public static void ApplyDeletionTombstones(BudgetArchive previous, BudgetArchive next)
    {
        var now = BudgetTimestamps.UtcNow;
        for (var i = 0; i < previous.Tombstones.Count; i++)
        {
            next.AddTombstone(previous.Tombstones[i]);
        }

        var previousYears = previous.GetYears();
        for (var y = 0; y < previousYears.Count; y++)
        {
            var year = previousYears[y];
            var previousSnapshot = previous.GetYear(year);
            if (previousSnapshot is null)
            {
                continue;
            }

            if (!next.ContainsYear(year))
            {
                next.AddTombstone(BudgetTombstone.ForYear(year, now));
            }

            TombstoneMissingCategory(next, year, previousSnapshot.Income, next.GetYear(year)?.Income, now);
            var nextSnapshot = next.GetYear(year);
            for (var c = 0; c < previousSnapshot.OutgoingCategories.Count; c++)
            {
                var previousCategory = previousSnapshot.OutgoingCategories[c];
                var nextCategory = nextSnapshot?.FindCategory(previousCategory.Id);
                TombstoneMissingCategory(next, year, previousCategory, nextCategory, now);
            }
        }
    }

    private static BudgetArchive ClearItems(BudgetArchive previous)
    {
        var next = CloneArchive(previous);
        var years = next.GetYears();
        for (var i = 0; i < years.Count; i++)
        {
            next.GetYear(years[i])?.ClearAllItems();
        }

        return next;
    }

    private static BudgetArchive ClearItemsAndUserSubcategories(BudgetArchive previous)
    {
        var years = new Dictionary<int, BudgetSnapshot>();
        var previousYears = previous.GetYears();
        for (var i = 0; i < previousYears.Count; i++)
        {
            var year = previousYears[i];
            var current = previous.GetYear(year);
            years[year] = RestoreFactoryCategories(current?.Title ?? "Budget Summary");
        }

        var next = new BudgetArchive(previous.ActiveYear, years);
        next.ReplaceTombstones(previous.Tombstones);
        return next;
    }

    private static BudgetSnapshot RestoreFactoryCategories(string title)
    {
        var factory = SampleBudget.CreateEmpty();
        var outgoing = new List<BudgetCategory>(factory.OutgoingCategories.Count);
        for (var i = 0; i < factory.OutgoingCategories.Count; i++)
        {
            outgoing.Add(factory.OutgoingCategories[i]);
        }

        var snapshot = new BudgetSnapshot(title, factory.Income, outgoing, isSampleData: false);
        snapshot.Recalculate();
        return snapshot;
    }

    private static BudgetArchive CloneArchive(BudgetArchive previous)
    {
        var years = new Dictionary<int, BudgetSnapshot>();
        var previousYears = previous.GetYears();
        for (var i = 0; i < previousYears.Count; i++)
        {
            var year = previousYears[i];
            var snapshot = previous.GetYear(year);
            if (snapshot is not null)
            {
                years[year] = snapshot.Clone();
            }
        }

        var next = new BudgetArchive(previous.ActiveYear, years);
        next.ReplaceTombstones(previous.Tombstones);
        return next;
    }

    private static void TombstoneMissingCategory(
        BudgetArchive next,
        int year,
        BudgetCategory previous,
        BudgetCategory? current,
        DateTimeOffset now)
    {
        var previousItems = previous.CollectItems();
        for (var i = 0; i < previousItems.Count; i++)
        {
            var item = previousItems[i];
            if (current?.FindItem(item.Id, out _) is null)
            {
                next.AddTombstone(BudgetTombstone.ForItem(year, previous.Id, item.Id, now));
            }
        }

        for (var s = 0; s < previous.Subcategories.Count; s++)
        {
            var subcategory = previous.Subcategories[s];
            if (current?.FindSubcategory(subcategory.Id) is null)
            {
                next.AddTombstone(BudgetTombstone.ForSubcategory(year, previous.Id, subcategory.Id, now));
            }
        }
    }

    private static void StampNow(BudgetArchive archive)
    {
        var now = BudgetTimestamps.UtcNow;
        archive.Touch(now);
        var years = archive.GetYears();
        for (var y = 0; y < years.Count; y++)
        {
            var snapshot = archive.GetYear(years[y]);
            if (snapshot is null)
            {
                continue;
            }

            snapshot.Touch(now);
            snapshot.TouchSampleData(now);
            StampCategory(snapshot.Income, now);
            for (var c = 0; c < snapshot.OutgoingCategories.Count; c++)
            {
                StampCategory(snapshot.OutgoingCategories[c], now);
            }
        }
    }

    private static void StampCategory(BudgetCategory category, DateTimeOffset now)
    {
        category.Touch(now);
        StampItems(category.Items, now);
        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            var subcategory = category.Subcategories[s];
            subcategory.Touch(now);
            StampItems(subcategory.Items, now);
        }
    }

    private static void StampItems(IReadOnlyList<BudgetItem> items, DateTimeOffset now)
    {
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Touch(now);
        }
    }
}
