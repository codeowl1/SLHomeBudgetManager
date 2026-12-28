namespace SLHomeBudgetManager.Models;

public sealed class BudgetCategory
{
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
        Items = items;
        Subcategories = subcategories;
        YearlyAmount = ComputeYearly(items, subcategories);
    }

    public string Id { get; }

    public string Name { get; }

    public string TitleBarHex { get; }

    public string AccentHex { get; }

    public string SoftFillHex { get; }

    public bool IsIncome { get; }

    public bool HasSubcategories => Subcategories.Count > 0;

    public IReadOnlyList<BudgetItem> Items { get; }

    public IReadOnlyList<BudgetSubcategory> Subcategories { get; }

    public decimal YearlyAmount { get; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public int ItemCount
    {
        get
        {
            if (Subcategories.Count == 0)
            {
                return Items.Count;
            }

            var count = 0;
            for (var i = 0; i < Subcategories.Count; i++)
            {
                count += Subcategories[i].ItemCount;
            }

            return count;
        }
    }

    private static decimal ComputeYearly(IReadOnlyList<BudgetItem> items, IReadOnlyList<BudgetSubcategory> subcategories)
    {
        decimal total = 0m;
        if (subcategories.Count > 0)
        {
            for (var i = 0; i < subcategories.Count; i++)
            {
                total += subcategories[i].YearlyAmount;
            }

            return total;
        }

        for (var i = 0; i < items.Count; i++)
        {
            total += items[i].YearlyAmount;
        }

        return total;
    }
}
