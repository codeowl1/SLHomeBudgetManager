namespace SLHomeBudgetManager.Models;

public sealed class BudgetSnapshot
{
    public BudgetSnapshot(
        string title,
        BudgetCategory income,
        IReadOnlyList<BudgetCategory> outgoingCategories,
        bool isSampleData = false)
    {
        Title = title;
        Income = income;
        OutgoingCategories = outgoingCategories;
        IsSampleData = isSampleData;
        Recalculate();
    }

    public string Title { get; }

    public bool IsSampleData { get; set; }

    public BudgetCategory Income { get; }

    public IReadOnlyList<BudgetCategory> OutgoingCategories { get; }

    public decimal IncomeYearly => Income.YearlyAmount;

    public decimal OutgoingYearly { get; private set; }

    public decimal RemainingYearly { get; private set; }

    public BudgetCategory? FindCategory(string id)
    {
        if (string.Equals(Income.Id, id, StringComparison.Ordinal))
        {
            return Income;
        }

        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            if (string.Equals(OutgoingCategories[i].Id, id, StringComparison.Ordinal))
            {
                return OutgoingCategories[i];
            }
        }

        return null;
    }

    public void Recalculate()
    {
        Income.Recalculate();

        decimal outgoingYearly = 0m;
        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            OutgoingCategories[i].Recalculate();
            outgoingYearly += OutgoingCategories[i].YearlyAmount;
        }

        OutgoingYearly = outgoingYearly;
        RemainingYearly = Income.YearlyAmount - outgoingYearly;
    }

    public void ZeroAllAmounts()
    {
        ZeroCategory(Income);
        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            ZeroCategory(OutgoingCategories[i]);
        }

        IsSampleData = false;
        Recalculate();
    }

    public void ClearAllItems()
    {
        ClearCategory(Income);
        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            ClearCategory(OutgoingCategories[i]);
        }

        IsSampleData = false;
        Recalculate();
    }

    public void DismissSampleData()
    {
        IsSampleData = false;
    }

    public BudgetSnapshot Clone()
    {
        var outgoing = new List<BudgetCategory>(OutgoingCategories.Count);
        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            outgoing.Add(OutgoingCategories[i].Clone());
        }

        return new BudgetSnapshot(Title, Income.Clone(), outgoing, IsSampleData);
    }

    public BudgetSnapshot CloneBlank()
    {
        var clone = Clone();
        clone.ClearAllItems();
        return clone;
    }

    private static void ZeroCategory(BudgetCategory category)
    {
        for (var i = 0; i < category.Items.Count; i++)
        {
            category.Items[i].ZeroAmount();
        }

        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            var items = category.Subcategories[s].Items;
            for (var i = 0; i < items.Count; i++)
            {
                items[i].ZeroAmount();
            }
        }
    }

    private static void ClearCategory(BudgetCategory category)
    {
        category.ReplaceItems([]);
        for (var s = 0; s < category.Subcategories.Count; s++)
        {
            category.Subcategories[s].ReplaceItems([]);
        }
    }
}
