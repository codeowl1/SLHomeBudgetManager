using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class CrudVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-verify-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(tempDir, "budget.json");

        try
        {
            var store = new BudgetStore(path);
            failures += Expect(!File.Exists(path), "first launch has no budget.json yet");

            var snapshot = store.LoadOrSeed();
            failures += Expect(File.Exists(path), "first launch seeds budget.json");
            failures += Expect(snapshot.IncomeYearly == 119_600.00m, "seed income yearly");
            failures += Expect(snapshot.OutgoingYearly == 118_943.05m, "seed outgoing yearly");
            failures += Expect(snapshot.RemainingYearly == 656.95m, "seed remaining yearly");

            var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
                ?? throw new InvalidOperationException("Living Expenses missing.");
            failures += Expect(living.DefaultInputPeriod == BudgetPeriod.Yearly, "living expenses default period is yearly");

            var income = snapshot.FindCategory(SampleBudget.IncomeId)
                ?? throw new InvalidOperationException("Income missing.");
            failures += Expect(income.DefaultInputPeriod == BudgetPeriod.Weekly, "income default period is weekly");

            var beforeLiving = living.YearlyAmount;
            var beforeOutgoing = snapshot.OutgoingYearly;
            living.AddItem(BudgetItem.FromInput("Verifier Filter", 120m, BudgetPeriod.Yearly), "house-utilities");
            snapshot.Recalculate();
            failures += Expect(living.YearlyAmount == beforeLiving + 120m, "add item updates living yearly");
            failures += Expect(snapshot.OutgoingYearly == beforeOutgoing + 120m, "add item updates outgoing yearly");
            failures += Expect(snapshot.RemainingYearly == snapshot.IncomeYearly - snapshot.OutgoingYearly, "add item updates remaining");

            var added = FindItemByName(living, "Verifier Filter");
            failures += Expect(added is not null, "added item is present");
            if (added is not null)
            {
                failures += Expect(living.UpdateItem(added.Id, "Verifier Filter XL", 10m, BudgetPeriod.Monthly, "food"), "edit item succeeds");
                snapshot.Recalculate();
                var edited = living.FindItem(added.Id, out var editedSub);
                failures += Expect(edited is not null && edited.Name == "Verifier Filter XL", "edit updates name");
                failures += Expect(edited is not null && edited.YearlyAmount == 120m, "monthly 10 converts to yearly 120");
                failures += Expect(editedSub is not null && editedSub.Id == "food", "edit can move subcategory");
                failures += Expect(living.YearlyAmount == beforeLiving + 120m, "edit keeps living yearly when yearly total is unchanged");

                failures += Expect(living.RemoveItem(added.Id), "delete item succeeds");
                snapshot.Recalculate();
                failures += Expect(living.FindItem(added.Id, out _) is null, "deleted item is gone");
                failures += Expect(living.YearlyAmount == beforeLiving, "delete restores living yearly");
                failures += Expect(snapshot.OutgoingYearly == beforeOutgoing, "delete restores outgoing yearly");
            }

            income.AddItem(BudgetItem.FromInput("Verifier Bonus", 100m, BudgetPeriod.Weekly), subcategoryId: null);
            snapshot.Recalculate();
            failures += Expect(snapshot.IncomeYearly == 119_600.00m + 5_200.00m, "weekly income converts with * 52");
            store.Save(snapshot);

            var reloaded = new BudgetStore(path).LoadOrSeed();
            failures += Expect(reloaded.IncomeYearly == snapshot.IncomeYearly, "reload keeps income yearly");
            failures += Expect(reloaded.OutgoingYearly == snapshot.OutgoingYearly, "reload keeps outgoing yearly");
            failures += Expect(reloaded.RemainingYearly == snapshot.RemainingYearly, "reload keeps remaining yearly");
            var reloadedIncome = reloaded.FindCategory(SampleBudget.IncomeId);
            var bonus = reloadedIncome is null ? null : FindItemByName(reloadedIncome, "Verifier Bonus");
            failures += Expect(bonus is not null, "reload keeps added income item");
            failures += Expect(bonus is not null && bonus.InputPeriod == BudgetPeriod.Weekly && bonus.InputAmount == 100m, "reload keeps input amount and period");

            failures += Expect(!MoneyMath.TryParseAmount("", out _), "reject empty amount");
            failures += Expect(!MoneyMath.TryParseAmount("-1", out _), "reject negative amount");
            failures += Expect(MoneyMath.TryParseAmount("12.50", out var parsed) && parsed == 12.50m, "parse valid amount");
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
            Console.WriteLine("CRUD verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " CRUD verification check(s) failed.");
        return 1;
    }

    private static BudgetItem? FindItemByName(BudgetCategory category, string name)
    {
        if (category.HasSubcategories)
        {
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var items = category.Subcategories[s].Items;
                for (var i = 0; i < items.Count; i++)
                {
                    if (string.Equals(items[i].Name, name, StringComparison.Ordinal))
                    {
                        return items[i];
                    }
                }
            }

            return null;
        }

        for (var i = 0; i < category.Items.Count; i++)
        {
            if (string.Equals(category.Items[i].Name, name, StringComparison.Ordinal))
            {
                return category.Items[i];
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
