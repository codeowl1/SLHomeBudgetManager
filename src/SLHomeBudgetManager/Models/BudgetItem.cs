namespace SLHomeBudgetManager.Models;

public sealed class BudgetItem
{
    public BudgetItem(string name, decimal yearlyAmount)
    {
        Name = name;
        YearlyAmount = yearlyAmount;
    }

    public string Name { get; }

    public decimal YearlyAmount { get; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);
}
