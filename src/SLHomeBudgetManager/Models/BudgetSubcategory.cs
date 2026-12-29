namespace SLHomeBudgetManager.Models;

public sealed class BudgetSubcategory
{
    private readonly List<BudgetItem> _items;

    public BudgetSubcategory(string id, string name, string fillHex, string accentHex, IReadOnlyList<BudgetItem> items)
    {
        Id = id;
        Name = name;
        FillHex = fillHex;
        AccentHex = accentHex;
        _items = [.. items];
        YearlyAmount = SumYearly(_items);
        UpdatedAt = BudgetTimestamps.Migrated;
    }

    public string Id { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string Name { get; private set; }

    public string FillHex { get; private set; }

    public string AccentHex { get; private set; }

    public IReadOnlyList<BudgetItem> Items => _items;

    public decimal YearlyAmount { get; private set; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public int ItemCount => _items.Count;

    public void SetUpdatedAt(DateTimeOffset updatedAt) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt);

    public void Touch(DateTimeOffset? updatedAt = null) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt ?? BudgetTimestamps.UtcNow);

    public void Update(string name, string fillHex, string accentHex)
    {
        Name = name;
        FillHex = fillHex;
        AccentHex = accentHex;
        Touch();
    }

    public BudgetItem? FindItem(string itemId)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, itemId, StringComparison.Ordinal))
            {
                return _items[i];
            }
        }

        return null;
    }

    public void AddItem(BudgetItem item)
    {
        _items.Add(item);
        Recalculate();
    }

    public bool RemoveItem(string itemId)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, itemId, StringComparison.Ordinal))
            {
                _items.RemoveAt(i);
                Recalculate();
                return true;
            }
        }

        return false;
    }

    public void ReplaceItems(IReadOnlyList<BudgetItem> items)
    {
        _items.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            _items.Add(items[i]);
        }

        Recalculate();
    }

    public BudgetSubcategory Clone()
    {
        var items = new List<BudgetItem>(_items.Count);
        for (var i = 0; i < _items.Count; i++)
        {
            items.Add(_items[i].Clone());
        }

        var clone = new BudgetSubcategory(Id, Name, FillHex, AccentHex, items);
        clone.SetUpdatedAt(UpdatedAt);
        return clone;
    }

    public void Recalculate() => YearlyAmount = SumYearly(_items);

    private static decimal SumYearly(IReadOnlyList<BudgetItem> items)
    {
        decimal total = 0m;
        for (var i = 0; i < items.Count; i++)
        {
            total += items[i].YearlyAmount;
        }

        return total;
    }
}
