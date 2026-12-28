namespace SLHomeBudgetManager.Models;

public sealed class BudgetSubcategory
{
    public BudgetSubcategory(string id, string name, string fillHex, string accentHex, IReadOnlyList<BudgetItem> items)
    {
        Id = id;
        Name = name;
        FillHex = fillHex;
        AccentHex = accentHex;
        Items = items;
        YearlyAmount = SumYearly(items);
    }

    public string Id { get; }

    public string Name { get; }

    public string FillHex { get; }

    public string AccentHex { get; }

    public IReadOnlyList<BudgetItem> Items { get; }

    public decimal YearlyAmount { get; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public int ItemCount => Items.Count;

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
