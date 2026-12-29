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
        UpdatedAt = BudgetTimestamps.Migrated;
    }

    public string Id { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string Name { get; private set; }

    public decimal YearlyAmount { get; private set; }

    public decimal InputAmount { get; private set; }

    public BudgetPeriod InputPeriod { get; private set; }

    public string? SubcategoryId { get; private set; }

    public string? SubcategoryName { get; private set; }

    public decimal WeeklyAmount => MoneyMath.WeeklyFromYearly(YearlyAmount);

    public decimal FortnightlyAmount => MoneyMath.FortnightlyFromYearly(YearlyAmount);

    public decimal MonthlyAmount => MoneyMath.MonthlyFromYearly(YearlyAmount);

    public void SetUpdatedAt(DateTimeOffset updatedAt) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt);

    public void Touch(DateTimeOffset? updatedAt = null) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt ?? BudgetTimestamps.UtcNow);

    public void Update(string name, decimal inputAmount, BudgetPeriod inputPeriod)
    {
        Name = name;
        InputAmount = inputAmount;
        InputPeriod = inputPeriod;
        YearlyAmount = MoneyMath.YearlyFromPeriod(inputAmount, inputPeriod);
        Touch();
    }

    public void AssignSubcategory(string? subcategoryId, string? subcategoryName)
    {
        var nextId = string.IsNullOrWhiteSpace(subcategoryId) ? null : subcategoryId;
        var nextName = string.IsNullOrWhiteSpace(subcategoryName) ? null : subcategoryName;
        if (string.Equals(SubcategoryId, nextId, StringComparison.Ordinal)
            && string.Equals(SubcategoryName, nextName, StringComparison.Ordinal))
        {
            return;
        }

        SubcategoryId = nextId;
        SubcategoryName = nextName;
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
        Touch();
    }

    public BudgetItem Clone()
    {
        var clone = new BudgetItem(Id, Name, YearlyAmount, InputAmount, InputPeriod, SubcategoryId, SubcategoryName);
        clone.SetUpdatedAt(UpdatedAt);
        return clone;
    }

    public static BudgetItem FromInput(string name, decimal inputAmount, BudgetPeriod inputPeriod)
        => new(
            Guid.NewGuid().ToString("N"),
            name,
            MoneyMath.YearlyFromPeriod(inputAmount, inputPeriod),
            inputAmount,
            inputPeriod);
}
