namespace SLHomeBudgetManager.Models;

public sealed class BudgetCategory
{
    public const string UncategorizedId = "uncategorized";
    public const string UncategorizedName = "Uncategorized";
    public const string UncategorizedFillHex = "#EFEAE0";
    public const string UncategorizedAccentHex = "#5C6B73";

    private readonly List<BudgetItem> _items;
    private readonly List<BudgetSubcategory> _subcategories;
    private bool _subcategoriesEnabled;

    public BudgetCategory(
        string id,
        string name,
        string titleBarHex,
        string accentHex,
        string softFillHex,
        bool isIncome,
        IReadOnlyList<BudgetItem> items,
        IReadOnlyList<BudgetSubcategory> subcategories,
        bool? subcategoriesEnabled = null)
    {
        Id = id;
        Name = name;
        TitleBarHex = titleBarHex;
        AccentHex = accentHex;
        SoftFillHex = softFillHex;
        IsIncome = isIncome;
        _items = [.. items];
        _subcategories = [.. subcategories];
        _subcategoriesEnabled = subcategoriesEnabled ?? DefaultSubcategoriesEnabled(id);
        StampSubcategoryAssignments();
        YearlyAmount = ComputeYearly();
        UpdatedAt = BudgetTimestamps.Migrated;
    }

    public string Id { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string Name { get; }

    public string TitleBarHex { get; }

    public string AccentHex { get; }

    public string SoftFillHex { get; }

    public bool IsIncome { get; }

    public bool SubcategoriesEnabled => _subcategoriesEnabled;

    public bool HasSubcategories => _subcategoriesEnabled;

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
            var count = _items.Count;
            for (var i = 0; i < _subcategories.Count; i++)
            {
                count += _subcategories[i].ItemCount;
            }

            return count;
        }
    }

    public static bool DefaultSubcategoriesEnabled(string categoryId)
        => string.Equals(categoryId, "living-expenses", StringComparison.Ordinal);

    public static bool IsUncategorizedId(string? subcategoryId)
        => string.IsNullOrWhiteSpace(subcategoryId)
            || string.Equals(subcategoryId, UncategorizedId, StringComparison.Ordinal);

    public void SetUpdatedAt(DateTimeOffset updatedAt) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt);

    public void Touch(DateTimeOffset? updatedAt = null) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt ?? BudgetTimestamps.UtcNow);

    public void SetSubcategoriesEnabled(bool enabled)
    {
        if (_subcategoriesEnabled == enabled)
        {
            return;
        }

        _subcategoriesEnabled = enabled;
        Touch();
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
        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, itemId, StringComparison.Ordinal))
            {
                return _items[i];
            }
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

    public List<BudgetItem> CollectItems()
    {
        var items = new List<BudgetItem>(ItemCount);
        for (var i = 0; i < _items.Count; i++)
        {
            items.Add(_items[i]);
        }

        for (var s = 0; s < _subcategories.Count; s++)
        {
            var subcategoryItems = _subcategories[s].Items;
            for (var i = 0; i < subcategoryItems.Count; i++)
            {
                items.Add(subcategoryItems[i]);
            }
        }

        return items;
    }

    public void AddItem(BudgetItem item, string? subcategoryId)
    {
        if (_subcategoriesEnabled && !IsUncategorizedId(subcategoryId))
        {
            var subcategory = FindSubcategory(subcategoryId!);
            if (subcategory is null)
            {
                throw new InvalidOperationException("Choose a subcategory for this item.");
            }

            PlaceInSubcategory(item, subcategory);
            Recalculate();
            return;
        }

        PlaceUngrouped(item);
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

        if (_subcategoriesEnabled && subcategoryId is not null)
        {
            if (!TryMoveItem(item, currentSubcategory, subcategoryId))
            {
                return false;
            }
        }

        Recalculate();
        return true;
    }

    public void ReplaceItems(IReadOnlyList<BudgetItem> items)
    {
        _items.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            items[i].ClearSubcategory();
            _items.Add(items[i]);
        }

        Recalculate();
    }

    public void ReplaceSubcategories(IReadOnlyList<BudgetSubcategory> subcategories)
    {
        _subcategories.Clear();
        for (var i = 0; i < subcategories.Count; i++)
        {
            _subcategories.Add(subcategories[i]);
        }

        StampSubcategoryAssignments();
        Recalculate();
    }

    public BudgetSubcategory AddSubcategory(string name, string fillHex, string accentHex)
    {
        var subcategory = new BudgetSubcategory(CreateSubcategoryId(name), name, fillHex, accentHex, []);
        _subcategories.Add(subcategory);
        Recalculate();
        return subcategory;
    }

    public bool UpdateSubcategory(string subcategoryId, string name, string fillHex, string accentHex)
    {
        var subcategory = FindSubcategory(subcategoryId);
        if (subcategory is null)
        {
            return false;
        }

        subcategory.Update(name, fillHex, accentHex);
        StampSubcategoryAssignments();
        return true;
    }

    public bool RemoveSubcategory(string subcategoryId)
    {
        for (var i = 0; i < _subcategories.Count; i++)
        {
            if (!string.Equals(_subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                continue;
            }

            if (_subcategories[i].ItemCount > 0)
            {
                return false;
            }

            _subcategories.RemoveAt(i);
            Recalculate();
            return true;
        }

        return false;
    }

    public bool HasSubcategoryName(string name, string? exceptId = null)
    {
        for (var i = 0; i < _subcategories.Count; i++)
        {
            if (exceptId is not null && string.Equals(_subcategories[i].Id, exceptId, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(_subcategories[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public BudgetCategory Clone()
    {
        var items = new List<BudgetItem>(_items.Count);
        for (var i = 0; i < _items.Count; i++)
        {
            items.Add(_items[i].Clone());
        }

        var subcategories = new List<BudgetSubcategory>(_subcategories.Count);
        for (var i = 0; i < _subcategories.Count; i++)
        {
            subcategories.Add(_subcategories[i].Clone());
        }

        var clone = new BudgetCategory(
            Id,
            Name,
            TitleBarHex,
            AccentHex,
            SoftFillHex,
            IsIncome,
            items,
            subcategories,
            _subcategoriesEnabled);
        clone.SetUpdatedAt(UpdatedAt);
        return clone;
    }

    public void Recalculate() => YearlyAmount = ComputeYearly();

    public void StampSubcategoryAssignments()
    {
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].ClearSubcategory();
        }

        for (var s = 0; s < _subcategories.Count; s++)
        {
            var subcategory = _subcategories[s];
            var items = subcategory.Items;
            for (var i = 0; i < items.Count; i++)
            {
                items[i].AssignSubcategory(subcategory.Id, subcategory.Name);
            }
        }
    }

    private bool TryMoveItem(BudgetItem item, BudgetSubcategory? currentSubcategory, string subcategoryId)
    {
        if (IsUncategorizedId(subcategoryId))
        {
            if (currentSubcategory is null)
            {
                item.ClearSubcategory();
                return true;
            }

            currentSubcategory.RemoveItem(item.Id);
            PlaceUngrouped(item);
            return true;
        }

        var target = FindSubcategory(subcategoryId);
        if (target is null)
        {
            return false;
        }

        if (currentSubcategory is not null
            && string.Equals(currentSubcategory.Id, target.Id, StringComparison.Ordinal))
        {
            item.AssignSubcategory(target.Id, target.Name);
            return true;
        }

        if (currentSubcategory is not null)
        {
            currentSubcategory.RemoveItem(item.Id);
        }
        else
        {
            RemoveUngrouped(item.Id);
        }

        PlaceInSubcategory(item, target);
        return true;
    }

    private void PlaceInSubcategory(BudgetItem item, BudgetSubcategory subcategory)
    {
        item.AssignSubcategory(subcategory.Id, subcategory.Name);
        subcategory.AddItem(item);
    }

    private void PlaceUngrouped(BudgetItem item)
    {
        item.ClearSubcategory();
        _items.Add(item);
    }

    private void RemoveUngrouped(string itemId)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, itemId, StringComparison.Ordinal))
            {
                _items.RemoveAt(i);
                return;
            }
        }
    }

    private decimal ComputeYearly()
    {
        decimal total = 0m;
        for (var i = 0; i < _items.Count; i++)
        {
            total += _items[i].YearlyAmount;
        }

        for (var i = 0; i < _subcategories.Count; i++)
        {
            _subcategories[i].Recalculate();
            total += _subcategories[i].YearlyAmount;
        }

        return total;
    }

    private string CreateSubcategoryId(string name)
    {
        var slug = Slugify(name);
        if (string.IsNullOrWhiteSpace(slug) || IsUncategorizedId(slug))
        {
            slug = "subcategory";
        }

        if (FindSubcategory(slug) is null)
        {
            return slug;
        }

        var suffix = 2;
        while (FindSubcategory(slug + "-" + suffix) is not null)
        {
            suffix++;
        }

        return slug + "-" + suffix;
    }

    private static string Slugify(string name)
    {
        var buffer = new char[name.Length];
        var length = 0;
        var pendingDash = false;
        for (var i = 0; i < name.Length; i++)
        {
            var c = char.ToLowerInvariant(name[i]);
            if (char.IsAsciiLetterOrDigit(c))
            {
                if (pendingDash && length > 0)
                {
                    buffer[length++] = '-';
                }

                buffer[length++] = c;
                pendingDash = false;
            }
            else
            {
                pendingDash = true;
            }
        }

        return length == 0 ? string.Empty : new string(buffer, 0, length);
    }
}
