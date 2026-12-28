namespace SLHomeBudgetManager.Models;

public sealed class BudgetCategory
{
    private readonly List<BudgetItem> _items;
    private readonly List<BudgetSubcategory> _subcategories;

    public BudgetCategory(
        string id,
        string name,
        string titleBarHex,
        string accentHex,
        string softFillHex,
        bool isIncome,
        IReadOnlyList<BudgetItem> items,
        IReadOnlyList<BudgetSubcategory> subcategories)
    {
        Id = id;
        Name = name;
        TitleBarHex = titleBarHex;
        AccentHex = accentHex;
        SoftFillHex = softFillHex;
        IsIncome = isIncome;
        _items = [.. items];
        _subcategories = [.. subcategories];
        YearlyAmount = ComputeYearly();
    }

    public string Id { get; }

    public string Name { get; }

    public string TitleBarHex { get; }

    public string AccentHex { get; }

    public string SoftFillHex { get; }

    public bool IsIncome { get; }

    public bool HasSubcategories => _subcategories.Count > 0;

    public IReadOnlyList<BudgetItem> Items => _items;

    public IReadOnlyList<BudgetSubcategory> Subcategories => _subcategories;

    public decimal YearlyAmount { get; private set; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public BudgetPeriod DefaultInputPeriod
        => string.Equals(Id, "living-expenses", StringComparison.Ordinal)
            ? BudgetPeriod.Yearly
            : BudgetPeriod.Weekly;

    public int ItemCount
    {
        get
        {
            if (_subcategories.Count == 0)
            {
                return _items.Count;
            }

            var count = 0;
            for (var i = 0; i < _subcategories.Count; i++)
            {
                count += _subcategories[i].ItemCount;
            }

            return count;
        }
    }

    public BudgetSubcategory? FindSubcategory(string subcategoryId)
    {
        for (var i = 0; i < _subcategories.Count; i++)
        {
            if (string.Equals(_subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                return _subcategories[i];
            }
        }

        return null;
    }

    public BudgetItem? FindItem(string itemId, out BudgetSubcategory? subcategory)
    {
        subcategory = null;
        if (_subcategories.Count == 0)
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

        for (var i = 0; i < _subcategories.Count; i++)
        {
            var found = _subcategories[i].FindItem(itemId);
            if (found is not null)
            {
                subcategory = _subcategories[i];
                return found;
            }
        }

        return null;
    }

    public void AddItem(BudgetItem item, string? subcategoryId)
    {
        if (_subcategories.Count == 0)
        {
            _items.Add(item);
            Recalculate();
            return;
        }

        var subcategory = subcategoryId is null ? null : FindSubcategory(subcategoryId);
        if (subcategory is null)
        {
            throw new InvalidOperationException("Living Expenses items require a subcategory.");
        }

        subcategory.AddItem(item);
        Recalculate();
    }

    public bool RemoveItem(string itemId)
    {
        if (_subcategories.Count == 0)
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

        for (var i = 0; i < _subcategories.Count; i++)
        {
            if (_subcategories[i].RemoveItem(itemId))
            {
                Recalculate();
                return true;
            }
        }

        return false;
    }

    public bool UpdateItem(string itemId, string name, decimal inputAmount, BudgetPeriod inputPeriod, string? subcategoryId)
    {
        var item = FindItem(itemId, out var currentSubcategory);
        if (item is null)
        {
            return false;
        }

        item.Update(name, inputAmount, inputPeriod);

        if (_subcategories.Count > 0
            && subcategoryId is not null
            && currentSubcategory is not null
            && !string.Equals(currentSubcategory.Id, subcategoryId, StringComparison.Ordinal))
        {
            var target = FindSubcategory(subcategoryId);
            if (target is null)
            {
                return false;
            }

            currentSubcategory.RemoveItem(itemId);
            target.AddItem(item);
        }

        Recalculate();
        return true;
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

    public void Recalculate() => YearlyAmount = ComputeYearly();

    private decimal ComputeYearly()
    {
        if (_subcategories.Count > 0)
        {
            decimal total = 0m;
            for (var i = 0; i < _subcategories.Count; i++)
            {
                _subcategories[i].Recalculate();
                total += _subcategories[i].YearlyAmount;
            }

            return total;
        }

        decimal itemsTotal = 0m;
        for (var i = 0; i < _items.Count; i++)
        {
            itemsTotal += _items[i].YearlyAmount;
        }

        return itemsTotal;
    }
}
