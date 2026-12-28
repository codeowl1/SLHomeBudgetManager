namespace SLHomeBudgetManager.Models;

public sealed class BudgetSnapshot
{
    public BudgetSnapshot(string title, BudgetCategory income, IReadOnlyList<BudgetCategory> outgoingCategories)
    {
        Title = title;
        Income = income;
        OutgoingCategories = outgoingCategories;
        Recalculate();
    }

    public string Title { get; }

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
}
