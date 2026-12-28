using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

public sealed class TrendPoint
{
    public TrendPoint(int year, decimal amount)
    {
        Year = year;
        Amount = amount;
    }

    public int Year { get; }

    public decimal Amount { get; }
}

public sealed class TrendSeries
{
    public TrendSeries(string id, string name, string colorHex, IReadOnlyList<TrendPoint> points)
    {
        Id = id;
        Name = name;
        ColorHex = colorHex;
        Points = points;
    }

    public string Id { get; }

    public string Name { get; }

    public string ColorHex { get; }

    public IReadOnlyList<TrendPoint> Points { get; }

    public decimal AmountFor(int year)
    {
        for (var i = 0; i < Points.Count; i++)
        {
            if (Points[i].Year == year)
            {
                return Points[i].Amount;
            }
        }

        return 0m;
    }
}

public sealed class TrendYearChange
{
    public TrendYearChange(int fromYear, int toYear, decimal fromAmount, decimal toAmount)
    {
        FromYear = fromYear;
        ToYear = toYear;
        FromAmount = fromAmount;
        ToAmount = toAmount;
        DollarDelta = TrendMath.DollarDelta(fromAmount, toAmount);
        PercentDelta = TrendMath.PercentDelta(fromAmount, toAmount);
        DollarText = TrendMath.FormatDollarDelta(DollarDelta);
        PercentText = TrendMath.FormatPercentDelta(PercentDelta);
    }

    public int FromYear { get; }

    public int ToYear { get; }

    public decimal FromAmount { get; }

    public decimal ToAmount { get; }

    public decimal DollarDelta { get; }

    public decimal? PercentDelta { get; }

    public string DollarText { get; }

    public string PercentText { get; }
}

public static class BudgetHistoryAnalyzer
{
    public static IReadOnlyList<TrendSeries> BuildOverview(BudgetArchive archive)
    {
        var years = archive.GetYears();
        return
        [
            BuildSeries("income", "Total Income", "#1F8A4C", years, archive, snapshot => snapshot.IncomeYearly),
            BuildSeries("outgoing", "Total Outgoing", "#C23B3B", years, archive, snapshot => snapshot.OutgoingYearly),
            BuildSeries("remaining", "Total Remaining", "#D97706", years, archive, snapshot => snapshot.RemainingYearly)
        ];
    }

    public static IReadOnlyList<TrendSeries> BuildCategories(BudgetArchive archive)
    {
        var years = archive.GetYears();
        var series = new List<TrendSeries>(6)
        {
            BuildCategorySeries(archive, years, SampleBudget.IncomeId, "Income", "#1F8A4C"),
            BuildCategorySeries(archive, years, SampleBudget.LivingExpensesId, "Living Expenses", "#C45C3E"),
            BuildCategorySeries(archive, years, SampleBudget.DebtId, "Debt", "#C24B4B"),
            BuildCategorySeries(archive, years, SampleBudget.SavingsId, "Savings", "#5E9A4A"),
            BuildCategorySeries(archive, years, SampleBudget.CharityId, "Charity", "#7A68B0"),
            BuildCategorySeries(archive, years, SampleBudget.EntertainmentId, "Entertainment", "#4F8A96")
        };
        return series;
    }

    public static IReadOnlyList<TrendSeries> BuildSubcategories(BudgetArchive archive, string categoryId)
    {
        var years = archive.GetYears();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new List<string>();

        for (var y = 0; y < years.Count; y++)
        {
            var snapshot = archive.GetYear(years[y]);
            var category = snapshot?.FindCategory(categoryId);
            if (category is null)
            {
                continue;
            }

            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                if (!names.ContainsKey(subcategory.Id))
                {
                    names[subcategory.Id] = subcategory.Name;
                    colors[subcategory.Id] = subcategory.AccentHex;
                    order.Add(subcategory.Id);
                }
            }
        }

        var series = new List<TrendSeries>(order.Count);
        for (var i = 0; i < order.Count; i++)
        {
            var id = order[i];
            series.Add(BuildSeries(
                id,
                names[id],
                colors[id],
                years,
                archive,
                snapshot => SubcategoryAmount(snapshot, categoryId, id)));
        }

        return series;
    }

    public static IReadOnlyList<string> CollectItemNames(BudgetArchive archive, string categoryId)
    {
        var years = archive.GetYears();
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var y = 0; y < years.Count; y++)
        {
            var category = archive.GetYear(years[y])?.FindCategory(categoryId);
            if (category is null)
            {
                continue;
            }

            var items = category.CollectItems();
            for (var i = 0; i < items.Count; i++)
            {
                if (seen.Add(items[i].Name))
                {
                    names.Add(items[i].Name);
                }
            }
        }

        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public static TrendSeries BuildItem(BudgetArchive archive, string categoryId, string itemName)
    {
        var years = archive.GetYears();
        return BuildSeries(
            "item:" + itemName,
            itemName,
            "#3D5A80",
            years,
            archive,
            snapshot => ItemAmount(snapshot, categoryId, itemName));
    }

    public static IReadOnlyList<TrendYearChange> YearOverYear(TrendSeries series)
    {
        var changes = new List<TrendYearChange>();
        for (var i = 1; i < series.Points.Count; i++)
        {
            var previous = series.Points[i - 1];
            var current = series.Points[i];
            changes.Add(new TrendYearChange(previous.Year, current.Year, previous.Amount, current.Amount));
        }

        return changes;
    }

    public static TrendYearChange? FullSpan(TrendSeries series)
    {
        if (series.Points.Count < 2)
        {
            return null;
        }

        var first = series.Points[0];
        var last = series.Points[series.Points.Count - 1];
        return new TrendYearChange(first.Year, last.Year, first.Amount, last.Amount);
    }

    private static TrendSeries BuildCategorySeries(
        BudgetArchive archive,
        IReadOnlyList<int> years,
        string categoryId,
        string name,
        string colorHex)
        => BuildSeries(
            categoryId,
            name,
            colorHex,
            years,
            archive,
            snapshot => snapshot.FindCategory(categoryId)?.YearlyAmount ?? 0m);

    private static TrendSeries BuildSeries(
        string id,
        string name,
        string colorHex,
        IReadOnlyList<int> years,
        BudgetArchive archive,
        Func<BudgetSnapshot, decimal> selector)
    {
        var points = new List<TrendPoint>(years.Count);
        for (var i = 0; i < years.Count; i++)
        {
            var snapshot = archive.GetYear(years[i]);
            points.Add(new TrendPoint(years[i], snapshot is null ? 0m : selector(snapshot)));
        }

        return new TrendSeries(id, name, colorHex, points);
    }

    private static decimal SubcategoryAmount(BudgetSnapshot snapshot, string categoryId, string subcategoryId)
    {
        var category = snapshot.FindCategory(categoryId);
        return category?.FindSubcategory(subcategoryId)?.YearlyAmount ?? 0m;
    }

    private static decimal ItemAmount(BudgetSnapshot snapshot, string categoryId, string itemName)
    {
        var category = snapshot.FindCategory(categoryId);
        if (category is null)
        {
            return 0m;
        }

        var items = category.CollectItems();
        decimal total = 0m;
        var matched = false;
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Name, itemName, StringComparison.OrdinalIgnoreCase))
            {
                total += items[i].YearlyAmount;
                matched = true;
            }
        }

        return matched ? total : 0m;
    }
}
