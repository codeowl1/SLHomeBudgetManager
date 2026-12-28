namespace SLHomeBudgetManager.Models;

public sealed class BudgetSnapshot
{
    public BudgetSnapshot(string title, BudgetCategory income, IReadOnlyList<BudgetCategory> outgoingCategories)
    {
        Title = title;
        Income = income;
        OutgoingCategories = outgoingCategories;

        decimal outgoingYearly = 0m;
        for (var i = 0; i < outgoingCategories.Count; i++)
        {
            outgoingYearly += outgoingCategories[i].YearlyAmount;
        }

        OutgoingYearly = outgoingYearly;
        RemainingYearly = income.YearlyAmount - outgoingYearly;
    }

    public string Title { get; }

    public BudgetCategory Income { get; }

    public IReadOnlyList<BudgetCategory> OutgoingCategories { get; }

    public decimal IncomeYearly => Income.YearlyAmount;

    public decimal OutgoingYearly { get; }

    public decimal RemainingYearly { get; }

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
}
