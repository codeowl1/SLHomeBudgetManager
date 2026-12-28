namespace SLHomeBudgetManager.Models;

public sealed class BudgetItem
{
    public BudgetItem(string name, decimal yearlyAmount)
        : this(Guid.NewGuid().ToString("N"), name, yearlyAmount, yearlyAmount, BudgetPeriod.Yearly)
    {
    }

    public BudgetItem(string id, string name, decimal yearlyAmount, decimal inputAmount, BudgetPeriod inputPeriod)
        : this(id, name, yearlyAmount, inputAmount, inputPeriod, subcategoryId: null, subcategoryName: null)
    {
    }

    public BudgetItem(
        string id,
        string name,
        decimal yearlyAmount,
        decimal inputAmount,
        BudgetPeriod inputPeriod,
        string? subcategoryId,
        string? subcategoryName)
    {
        Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id;
        Name = name;
        YearlyAmount = yearlyAmount;
        InputAmount = inputAmount;
        InputPeriod = inputPeriod;
        SubcategoryId = string.IsNullOrWhiteSpace(subcategoryId) ? null : subcategoryId;
        SubcategoryName = string.IsNullOrWhiteSpace(subcategoryName) ? null : subcategoryName;
    }

    public string Id { get; }

    public string Name { get; private set; }

    public decimal YearlyAmount { get; private set; }

    public decimal InputAmount { get; private set; }

    public BudgetPeriod InputPeriod { get; private set; }

    public string? SubcategoryId { get; private set; }

    public string? SubcategoryName { get; private set; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public void Update(string name, decimal inputAmount, BudgetPeriod inputPeriod)
    {
        Name = name;
        InputAmount = inputAmount;
        InputPeriod = inputPeriod;
        YearlyAmount = MoneyMath.YearlyFromPeriod(inputAmount, inputPeriod);
    }

    public void AssignSubcategory(string? subcategoryId, string? subcategoryName)
    {
        SubcategoryId = string.IsNullOrWhiteSpace(subcategoryId) ? null : subcategoryId;
        SubcategoryName = string.IsNullOrWhiteSpace(subcategoryName) ? null : subcategoryName;
    }

    public void ClearSubcategory()
    {
        SubcategoryId = null;
        SubcategoryName = null;
    }

    public void ZeroAmount()
    {
        InputAmount = 0m;
        YearlyAmount = 0m;
    }

    public BudgetItem Clone()
        => new(Id, Name, YearlyAmount, InputAmount, InputPeriod, SubcategoryId, SubcategoryName);

    public static BudgetItem FromInput(string name, decimal inputAmount, BudgetPeriod inputPeriod)
        => new(
            Guid.NewGuid().ToString("N"),
            name,
            MoneyMath.YearlyFromPeriod(inputAmount, inputPeriod),
            inputAmount,
            inputPeriod);
}
