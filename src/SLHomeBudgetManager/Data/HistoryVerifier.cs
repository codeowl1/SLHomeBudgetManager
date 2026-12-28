using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class HistoryVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifyLegacySingleYearLoad(tempDir);
            failures += VerifyCloneAndTrendMath(tempDir);
            failures += VerifyRoundTrip(tempDir);
            failures += VerifyCannotDeleteLastYear();
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        if (failures == 0)
        {
            Console.WriteLine("History verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " history verification check(s) failed.");
        return 1;
    }

    private static int VerifyLegacySingleYearLoad(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-single-year.json");
        File.WriteAllText(path, """
            {
              "version": 3,
              "title": "Budget Summary",
              "isSampleData": false,
              "categories": [
                {
                  "id": "income",
                  "subcategoriesEnabled": false,
                  "items": [
                    { "id": "john", "name": "John Doe Wage", "amount": 88400.00, "period": "Yearly" },
                    { "id": "jane", "name": "Jane Doe Wage", "amount": 31200.00, "period": "Yearly" }
                  ],
                  "subcategories": []
                },
                {
                  "id": "living-expenses",
                  "subcategoriesEnabled": true,
                  "items": [],
                  "subcategories": [
                    {
                      "id": "house-utilities",
                      "name": "House & Utilities",
                      "fillHex": "#D9EAD3",
                      "accentHex": "#5B8A4A",
                      "items": [
                        { "id": "rates", "name": "Rates", "amount": 2632.00, "period": "Yearly" },
                        { "id": "electricity", "name": "Electricity", "amount": 4800.00, "period": "Yearly" }
                      ]
                    },
                    {
                      "id": "insurance",
                      "name": "Insurance",
                      "fillHex": "#CFE2F3",
                      "accentHex": "#4F7FA8",
                      "items": [
                        { "id": "house-ins", "name": "House Insurance", "amount": 1335.44, "period": "Yearly" }
                      ]
                    },
                    { "id": "vehicles", "name": "Vehicles", "fillHex": "#D0E0E3", "accentHex": "#4F7C84", "items": [] },
                    { "id": "internet", "name": "Internet", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [] },
                    { "id": "food", "name": "Food", "fillHex": "#FCE5CD", "accentHex": "#C4843A", "items": [ { "id": "shop", "name": "Shopping (Jane Doe)", "amount": 5200.00, "period": "Yearly" } ] },
                    { "id": "dogs", "name": "Dogs", "fillHex": "#E6B8AF", "accentHex": "#B56A5C", "items": [] },
                    { "id": "dental-medical", "name": "Dental / Medical", "fillHex": "#D9D2E9", "accentHex": "#7A6BA8", "items": [] },
                    { "id": "supplements", "name": "Supplements", "fillHex": "#C9DAF8", "accentHex": "#4F73B5", "items": [] }
                  ]
                },
                { "id": "debt", "subcategoriesEnabled": false, "items": [ { "id": "mortgage", "name": "Mortgage", "amount": 52000.00, "period": "Yearly" } ], "subcategories": [] },
                { "id": "savings", "subcategoriesEnabled": true, "items": [], "subcategories": [ { "id": "goals", "name": "Goals", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [ { "id": "xmas", "name": "Christmas", "amount": 2080.00, "period": "Yearly", "subcategoryId": "goals" } ] } ] },
                { "id": "charity", "subcategoriesEnabled": false, "items": [ { "id": "tithe", "name": "Tithe", "amount": 2600.00, "period": "Yearly" } ], "subcategories": [] },
                { "id": "entertainment", "subcategoriesEnabled": false, "items": [], "subcategories": [] }
              ]
            }
            """);

        var archive = new BudgetStore(path).LoadOrSeed();
        var currentYear = BudgetArchive.CurrentCalendarYear;
        failures += Expect(archive.YearCount == 1, "legacy single-year file migrates to one yearly snapshot");
        failures += Expect(archive.ActiveYear == currentYear, "legacy single-year file migrates into the current year");
        failures += Expect(archive.ContainsYear(currentYear), "migrated archive contains the current year");

        var snapshot = archive.ActiveSnapshot;
        failures += Expect(snapshot.IncomeYearly == 119_600.00m, "legacy migration keeps income yearly");
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(living is not null && living.SubcategoriesEnabled, "legacy migration keeps living subcategories enabled");
        failures += Expect(living is not null && living.FindSubcategory("house-utilities")?.ItemCount == 2, "legacy migration keeps house utilities items");
        failures += Expect(living is not null && FindItemByName(living, "House Insurance")?.YearlyAmount == 1335.44m, "legacy migration keeps house insurance");
        failures += Expect(living is not null && living.FindSubcategory("food")?.YearlyAmount == 5200.00m, "legacy migration keeps food subcategory");
        var savings = snapshot.FindCategory(SampleBudget.SavingsId);
        failures += Expect(savings is not null && savings.SubcategoriesEnabled, "legacy migration keeps savings subcategory toggle");
        failures += Expect(savings is not null && savings.FindSubcategory("goals")?.Name == "Goals", "legacy migration keeps custom subcategory");
        failures += Expect(savings is not null && FindItemByName(savings, "Christmas")?.SubcategoryId == "goals", "legacy migration keeps subcategory assignment");
        failures += Expect(snapshot.FindCategory(SampleBudget.IncomeId) is { SubcategoriesEnabled: false }, "legacy migration keeps income subcategories off");

        var rewritten = File.ReadAllText(path);
        failures += Expect(rewritten.Contains("\"activeYear\": " + currentYear, StringComparison.Ordinal), "migrated budget.json stores activeYear");
        failures += Expect(rewritten.Contains("\"" + currentYear + "\":", StringComparison.Ordinal), "migrated budget.json stores the year key");
        failures += Expect(rewritten.Contains("\"name\": \"House Insurance\"", StringComparison.Ordinal), "migrated budget.json keeps item names");
        return failures;
    }

    private static int VerifyCloneAndTrendMath(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "clone-years.json");
        var store = new BudgetStore(path);
        File.WriteAllText(path, """
            {
              "version": 3,
              "title": "Budget Summary",
              "isSampleData": false,
              "categories": [
                { "id": "income", "subcategoriesEnabled": false, "items": [ { "id": "john", "name": "John Doe Wage", "amount": 100000.00, "period": "Yearly" } ], "subcategories": [] },
                {
                  "id": "living-expenses",
                  "subcategoriesEnabled": true,
                  "items": [],
                  "subcategories": [
                    { "id": "house-utilities", "name": "House & Utilities", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [ { "id": "electricity", "name": "Electricity", "amount": 4000.00, "period": "Yearly" }, { "id": "rates", "name": "Rates", "amount": 2000.00, "period": "Yearly" } ] },
                    { "id": "insurance", "name": "Insurance", "fillHex": "#CFE2F3", "accentHex": "#4F7FA8", "items": [ { "id": "house-ins", "name": "House Insurance", "amount": 1000.00, "period": "Yearly" } ] },
                    { "id": "vehicles", "name": "Vehicles", "fillHex": "#D0E0E3", "accentHex": "#4F7C84", "items": [ { "id": "petrol", "name": "Petrol (John Doe)", "amount": 5000.00, "period": "Yearly" } ] },
                    { "id": "internet", "name": "Internet", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [] },
                    { "id": "food", "name": "Food", "fillHex": "#FCE5CD", "accentHex": "#C4843A", "items": [ { "id": "shop", "name": "Shopping (John Doe)", "amount": 8000.00, "period": "Yearly" } ] },
                    { "id": "dogs", "name": "Dogs", "fillHex": "#E6B8AF", "accentHex": "#B56A5C", "items": [] },
                    { "id": "dental-medical", "name": "Dental / Medical", "fillHex": "#D9D2E9", "accentHex": "#7A6BA8", "items": [] },
                    { "id": "supplements", "name": "Supplements", "fillHex": "#C9DAF8", "accentHex": "#4F73B5", "items": [] }
                  ]
                },
                { "id": "debt", "subcategoriesEnabled": false, "items": [ { "id": "mortgage", "name": "Mortgage", "amount": 50000.00, "period": "Yearly" } ], "subcategories": [] },
                { "id": "savings", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                { "id": "charity", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                { "id": "entertainment", "subcategoriesEnabled": false, "items": [], "subcategories": [] }
              ]
            }
            """);

        var archive = store.LoadOrSeed();
        failures += Expect(archive.ActiveYear == BudgetArchive.CurrentCalendarYear, "clone fixture starts in the current year");

        // Force a known 2026 base regardless of calendar year so trend math stays deterministic.
        var baseline = archive.ActiveSnapshot.Clone();
        archive = new BudgetArchive(2026, new Dictionary<int, BudgetSnapshot> { [2026] = baseline });
        store.Save(archive);

        archive = store.LoadOrSeed();
        failures += Expect(archive.TryCreateYear(2027, cloneFromActive: true), "clone 2026 into 2027");
        failures += Expect(archive.ActiveYear == 2027, "creating 2027 switches the active year");
        ApplyYearAdjustments(archive.ActiveSnapshot, income: 110_000m, electricity: 4400m, rates: 2100m, houseInsurance: 1200m, food: 8800m, petrol: 5500m, mortgage: 50_000m);
        store.Save(archive);

        archive = store.LoadOrSeed();
        failures += Expect(archive.TrySetActiveYear(2027), "reload keeps 2027");
        failures += Expect(archive.TryCreateYear(2028, cloneFromActive: true), "clone 2027 into 2028");
        ApplyYearAdjustments(archive.ActiveSnapshot, income: 120_000m, electricity: 4800m, rates: 2200m, houseInsurance: 1500m, food: 9600m, petrol: 5000m, mortgage: 48_000m);
        store.Save(archive);

        archive = new BudgetStore(path).LoadOrSeed();
        failures += Expect(archive.YearCount == 3, "archive stores 2026, 2027, and 2028");
        failures += Expect(archive.ContainsYear(2026) && archive.ContainsYear(2027) && archive.ContainsYear(2028), "all three cloned years persist");

        var year2026 = archive.GetYear(2026)!;
        var year2027 = archive.GetYear(2027)!;
        var year2028 = archive.GetYear(2028)!;
        failures += Expect(year2026.IncomeYearly == 100_000m, "2026 income stays at the cloned baseline");
        failures += Expect(year2027.IncomeYearly == 110_000m, "2027 income uses the modified amount");
        failures += Expect(year2028.IncomeYearly == 120_000m, "2028 income uses the modified amount");
        failures += Expect(FindItemByName(year2026.FindCategory(SampleBudget.LivingExpensesId)!, "House Insurance")?.YearlyAmount == 1000m, "2026 keeps original house insurance");
        failures += Expect(FindItemByName(year2028.FindCategory(SampleBudget.LivingExpensesId)!, "House Insurance")?.YearlyAmount == 1500m, "2028 stores modified house insurance");

        var overview = BudgetHistoryAnalyzer.BuildOverview(archive);
        failures += Expect(overview.Count == 3, "overview builds income, outgoing, and remaining series");
        var income = FindSeries(overview, "income")!;
        var outgoing = FindSeries(overview, "outgoing")!;
        var remaining = FindSeries(overview, "remaining")!;
        failures += Expect(income.AmountFor(2026) == 100_000m && income.AmountFor(2027) == 110_000m && income.AmountFor(2028) == 120_000m, "overview income amounts");
        failures += Expect(outgoing.AmountFor(2026) == year2026.OutgoingYearly, "overview outgoing matches 2026 snapshot");
        failures += Expect(remaining.AmountFor(2028) == year2028.RemainingYearly, "overview remaining matches 2028 snapshot");

        var incomeYoy = BudgetHistoryAnalyzer.YearOverYear(income);
        failures += Expect(incomeYoy.Count == 2, "overview income has two year-over-year steps");
        failures += Expect(incomeYoy[0].DollarDelta == 10_000m, "2026 to 2027 income dollar delta");
        failures += Expect(incomeYoy[0].PercentDelta == 10.0m, "2026 to 2027 income percent delta");
        failures += Expect(incomeYoy[0].DollarText == "+$10,000.00", "2026 to 2027 income dollar text");
        failures += Expect(incomeYoy[0].PercentText == "+10.0%", "2026 to 2027 income percent text");
        failures += Expect(incomeYoy[1].DollarDelta == 10_000m && incomeYoy[1].PercentText == "+9.1%", "2027 to 2028 income percent rounds to one decimal");

        var incomeSpan = BudgetHistoryAnalyzer.FullSpan(income)!;
        failures += Expect(incomeSpan.DollarDelta == 20_000m, "income full-span dollar delta");
        failures += Expect(incomeSpan.PercentDelta == 20.0m, "income full-span percent delta");
        failures += Expect(incomeSpan.DollarText == "+$20,000.00" && incomeSpan.PercentText == "+20.0%", "income full-span formatted change");

        var categories = BudgetHistoryAnalyzer.BuildCategories(archive);
        failures += Expect(categories.Count == 6, "category scope builds all six categories");
        var livingSeries = FindSeries(categories, SampleBudget.LivingExpensesId)!;
        failures += Expect(livingSeries.AmountFor(2026) == 20_000m, "2026 living expenses total");
        failures += Expect(livingSeries.AmountFor(2027) == 22_000m, "2027 living expenses total");
        failures += Expect(livingSeries.AmountFor(2028) == 23_100m, "2028 living expenses total");
        var livingYoy = BudgetHistoryAnalyzer.YearOverYear(livingSeries);
        failures += Expect(livingYoy[0].DollarDelta == 2_000m && livingYoy[0].PercentDelta == 10.0m, "living expenses 2026-2027 deltas");
        failures += Expect(livingYoy[1].DollarText == "+$1,100.00", "living expenses 2027-2028 dollar text");

        var subcategories = BudgetHistoryAnalyzer.BuildSubcategories(archive, SampleBudget.LivingExpensesId);
        var insurance = FindSeries(subcategories, "insurance")!;
        var food = FindSeries(subcategories, "food")!;
        var vehicles = FindSeries(subcategories, "vehicles")!;
        failures += Expect(insurance.AmountFor(2026) == 1000m && insurance.AmountFor(2027) == 1200m && insurance.AmountFor(2028) == 1500m, "insurance subcategory amounts");
        failures += Expect(food.AmountFor(2028) == 9600m, "food subcategory 2028 amount");
        failures += Expect(vehicles.AmountFor(2027) == 5500m && vehicles.AmountFor(2028) == 5000m, "vehicles subcategory amounts");
        var vehiclesYoy = BudgetHistoryAnalyzer.YearOverYear(vehicles);
        failures += Expect(vehiclesYoy[1].DollarDelta == -500m, "vehicles 2027-2028 dollar decrease");
        failures += Expect(vehiclesYoy[1].PercentText == "-9.1%", "vehicles 2027-2028 percent decrease");
        failures += Expect(vehiclesYoy[1].DollarText == "-$500.00", "vehicles 2027-2028 dollar text");

        var houseInsurance = BudgetHistoryAnalyzer.BuildItem(archive, SampleBudget.LivingExpensesId, "House Insurance");
        failures += Expect(houseInsurance.AmountFor(2026) == 1000m && houseInsurance.AmountFor(2027) == 1200m && houseInsurance.AmountFor(2028) == 1500m, "house insurance item amounts");
        var itemYoy = BudgetHistoryAnalyzer.YearOverYear(houseInsurance);
        failures += Expect(itemYoy[0].DollarDelta == 200m && itemYoy[0].PercentDelta == 20.0m, "house insurance 2026-2027 deltas");
        failures += Expect(itemYoy[1].DollarText == "+$300.00" && itemYoy[1].PercentText == "+25.0%", "house insurance 2027-2028 formatted change");
        var itemSpan = BudgetHistoryAnalyzer.FullSpan(houseInsurance)!;
        failures += Expect(itemSpan.DollarDelta == 500m && itemSpan.PercentDelta == 50.0m, "house insurance full-span deltas");

        var electricity = BudgetHistoryAnalyzer.BuildItem(archive, SampleBudget.LivingExpensesId, "Electricity");
        failures += Expect(electricity.AmountFor(2027) == 4400m, "electricity item 2027 amount");
        var rates = BudgetHistoryAnalyzer.BuildItem(archive, SampleBudget.LivingExpensesId, "Rates");
        failures += Expect(rates.AmountFor(2028) == 2200m, "rates item 2028 amount");
        return failures;
    }

    private static int VerifyRoundTrip(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "round-trip.json");
        var archive = SampleBudget.CreateHistoryPreview();
        var store = new BudgetStore(path);
        store.Save(archive);

        var json = File.ReadAllText(path);
        failures += Expect(json.Contains("\"activeYear\": 2028", StringComparison.Ordinal), "round-trip stores activeYear 2028");
        failures += Expect(json.Contains("\"2026\":", StringComparison.Ordinal), "round-trip stores 2026 key");
        failures += Expect(json.Contains("\"2027\":", StringComparison.Ordinal), "round-trip stores 2027 key");
        failures += Expect(json.Contains("\"2028\":", StringComparison.Ordinal), "round-trip stores 2028 key");

        var reloaded = new BudgetStore(path).LoadOrSeed();
        failures += Expect(reloaded.YearCount == 3, "round-trip reloads three years");
        failures += Expect(reloaded.ActiveYear == 2028, "round-trip keeps active year");
        failures += Expect(reloaded.GetYear(2026)!.IncomeYearly == SampleBudget.Create().IncomeYearly, "round-trip keeps 2026 income");
        failures += Expect(reloaded.GetYear(2028)!.IncomeYearly != reloaded.GetYear(2026)!.IncomeYearly, "round-trip keeps modified 2028 income");
        failures += Expect(
            FindItemByName(reloaded.GetYear(2026)!.FindCategory(SampleBudget.LivingExpensesId)!, "House Insurance")?.YearlyAmount
            == FindItemByName(SampleBudget.Create().FindCategory(SampleBudget.LivingExpensesId)!, "House Insurance")?.YearlyAmount,
            "round-trip keeps 2026 house insurance");
        failures += Expect(reloaded.GetYear(2027)!.FindCategory(SampleBudget.LivingExpensesId)!.SubcategoriesEnabled, "round-trip keeps living subcategory toggle");
        return failures;
    }

    private static int VerifyCannotDeleteLastYear()
    {
        var archive = SampleBudget.CreateArchive();
        var failures = Expect(!archive.TryDeleteYear(archive.ActiveYear), "cannot delete the last remaining year");
        failures += Expect(archive.YearCount == 1, "last remaining year stays in the archive");
        failures += Expect(archive.TryCreateYear(archive.HighestYear + 1, cloneFromActive: true), "can create a second year");
        failures += Expect(archive.TryDeleteYear(archive.ActiveYear), "can delete an extra year");
        failures += Expect(archive.YearCount == 1, "deleting the extra year leaves one snapshot");
        return failures;
    }

    private static void ApplyYearAdjustments(
        BudgetSnapshot snapshot,
        decimal income,
        decimal electricity,
        decimal rates,
        decimal houseInsurance,
        decimal food,
        decimal petrol,
        decimal mortgage)
    {
        SetNamedAmount(snapshot.Income, "John Doe Wage", income);
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        SetNamedAmount(living, "Electricity", electricity);
        SetNamedAmount(living, "Rates", rates);
        SetNamedAmount(living, "House Insurance", houseInsurance);
        SetNamedAmount(living, "Shopping (John Doe)", food);
        SetNamedAmount(living, "Petrol (John Doe)", petrol);
        var debt = snapshot.FindCategory(SampleBudget.DebtId)
            ?? throw new InvalidOperationException("Debt missing.");
        SetNamedAmount(debt, "Mortgage", mortgage);
        snapshot.Recalculate();
    }

    private static void SetNamedAmount(BudgetCategory category, string name, decimal yearlyAmount)
    {
        var item = FindItemByName(category, name)
            ?? throw new InvalidOperationException(name + " missing.");
        category.UpdateItem(item.Id, item.Name, yearlyAmount, BudgetPeriod.Yearly, item.SubcategoryId);
    }

    private static TrendSeries? FindSeries(IReadOnlyList<TrendSeries> series, string id)
    {
        for (var i = 0; i < series.Count; i++)
        {
            if (string.Equals(series[i].Id, id, StringComparison.Ordinal))
            {
                return series[i];
            }
        }

        return null;
    }

    private static BudgetItem? FindItemByName(BudgetCategory category, string name)
    {
        var items = category.CollectItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Name, name, StringComparison.Ordinal))
            {
                return items[i];
            }
        }

        return null;
    }

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }
}
