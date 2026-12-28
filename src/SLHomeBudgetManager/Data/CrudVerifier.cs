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
            failures += Expect(living.Subcategories.Count == 8, "seed has 8 living expenses subcategories");
            failures += Expect(living.FindSubcategory("house-utilities")?.Name == "House & Utilities", "seed house subcategory name");
            failures += Expect(living.FindSubcategory("vehicles")?.Name == "Vehicles", "seed vehicles subcategory name");
            failures += Expect(living.FindSubcategory("supplements")?.FillHex == "#C9DAF8", "seed supplements pastel fill");
            failures += FileContains(path, "House", "seed budget.json stores subcategory names");
            failures += FileContains(path, "Utilities", "seed budget.json stores subcategory name text");
            failures += Expect(snapshot.IsSampleData, "first launch marks sample data");
            failures += FileContains(path, "\"isSampleData\": true", "seed budget.json stores isSampleData true");
            failures += FileContains(path, "\"fillHex\": \"#D9EAD3\"", "seed budget.json stores subcategory colours");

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

            failures += VerifyLegacySubcategoryUpgrade(tempDir);
            failures += VerifySubcategoryCrud(tempDir);
            failures += VerifyLegacySampleDataFlag(tempDir);
            failures += VerifyStartFresh(tempDir);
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

    private static int VerifyLegacySubcategoryUpgrade(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-budget.json");
        File.WriteAllText(path, """
            {
              "version": 1,
              "title": "2022 Budget Summary",
              "categories": [
                {
                  "id": "living-expenses",
                  "items": [],
                  "subcategories": [
                    { "id": "house-utilities", "items": [ { "id": "rates", "name": "Rates", "amount": 2632.00, "period": "Yearly" } ] },
                    { "id": "insurance", "items": [] },
                    { "id": "vehicles", "items": [] },
                    { "id": "internet", "items": [] },
                    { "id": "food", "items": [] },
                    { "id": "dogs", "items": [] },
                    { "id": "dental-medical", "items": [] },
                    { "id": "supplements", "items": [] }
                  ]
                }
              ]
            }
            """);

        var loaded = new BudgetStore(path).LoadOrSeed();
        var living = loaded.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(living is not null, "legacy load finds living expenses");
        if (living is null)
        {
            return failures;
        }

        failures += Expect(living.Subcategories.Count == 8, "legacy load seeds 8 default subcategories");
        failures += Expect(living.FindSubcategory("house-utilities")?.Name == "House & Utilities", "legacy load restores house name");
        failures += Expect(living.FindSubcategory("vehicles")?.FillHex == "#D0E0E3", "legacy load restores vehicles colour");
        failures += Expect(living.FindSubcategory("dental-medical")?.Name == "Dental / Medical", "legacy load restores dental name");
        var rates = living.FindItem("rates", out var ratesSub);
        failures += Expect(rates is not null && rates.Name == "Rates", "legacy load keeps existing items");
        failures += Expect(ratesSub is not null && ratesSub.Id == "house-utilities", "legacy load keeps item subcategory");
        return failures;
    }

    private static int VerifySubcategoryCrud(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "subcategory-budget.json");
        var store = new BudgetStore(path);
        var snapshot = store.LoadOrSeed();
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");

        var added = living.AddSubcategory("Pets", "#D4EFE4", "#3D8A6E");
        snapshot.Recalculate();
        failures += Expect(living.FindSubcategory(added.Id) is not null, "add subcategory succeeds");
        failures += Expect(added.Name == "Pets" && added.FillHex == "#D4EFE4", "add subcategory stores name and colour");
        failures += Expect(living.Subcategories.Count == 9, "add subcategory increases count");

        failures += Expect(living.UpdateSubcategory(added.Id, "Pets & Vet", "#F8EFC4", "#B59A3A"), "rename and recolour subcategory");
        var updated = living.FindSubcategory(added.Id);
        failures += Expect(updated is not null && updated.Name == "Pets & Vet", "rename updates subcategory name");
        failures += Expect(updated is not null && updated.FillHex == "#F8EFC4", "recolour updates subcategory fill");
        failures += Expect(updated is not null && updated.AccentHex == "#B59A3A", "recolour updates subcategory accent");

        store.Save(snapshot);
        var reloaded = new BudgetStore(path).LoadOrSeed();
        var reloadedLiving = reloaded.FindCategory(SampleBudget.LivingExpensesId);
        var persisted = reloadedLiving?.FindSubcategory(added.Id);
        failures += Expect(persisted is not null && persisted.Name == "Pets & Vet", "reload keeps renamed subcategory");
        failures += Expect(persisted is not null && persisted.FillHex == "#F8EFC4", "reload keeps recoloured subcategory");
        failures += Expect(reloadedLiving is not null && reloadedLiving.Subcategories.Count == 9, "reload keeps added subcategory");

        var house = living.FindSubcategory("house-utilities");
        failures += Expect(house is not null && house.ItemCount > 0, "house subcategory still has items");
        failures += Expect(!living.RemoveSubcategory("house-utilities"), "cannot delete subcategory that still has items");
        failures += Expect(living.FindSubcategory("house-utilities") is not null, "occupied subcategory remains after blocked delete");

        failures += Expect(living.RemoveSubcategory(added.Id), "delete empty subcategory succeeds");
        snapshot.Recalculate();
        failures += Expect(living.FindSubcategory(added.Id) is null, "deleted subcategory is gone");
        store.Save(snapshot);

        var afterDelete = new BudgetStore(path).LoadOrSeed();
        var afterLiving = afterDelete.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(afterLiving is not null && afterLiving.FindSubcategory(added.Id) is null, "reload keeps deleted subcategory removed");
        failures += Expect(afterLiving is not null && afterLiving.Subcategories.Count == 8, "reload restores original subcategory count");
        return failures;
    }

    private static int VerifyLegacySampleDataFlag(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-sample-flag.json");
        File.WriteAllText(path, """
            {
              "version": 1,
              "title": "Budget Summary",
              "categories": [
                { "id": "income", "items": [ { "id": "wage", "name": "Wage", "amount": 100, "period": "Weekly" } ], "subcategories": [] }
              ]
            }
            """);

        var loaded = new BudgetStore(path).LoadOrSeed();
        failures += Expect(!loaded.IsSampleData, "older budget.json without isSampleData defaults to false");
        return failures;
    }

    private static int VerifyStartFresh(string tempDir)
    {
        var failures = 0;

        var zeroPath = Path.Combine(tempDir, "zero-budget.json");
        var zeroStore = new BudgetStore(zeroPath);
        var zeroSnapshot = zeroStore.LoadOrSeed();
        var zeroLiving = zeroSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var zeroHouse = zeroLiving.FindSubcategory("house-utilities")
            ?? throw new InvalidOperationException("House subcategory missing.");
        var zeroItemCount = CountItems(zeroSnapshot);
        var zeroHouseItems = zeroHouse.ItemCount;
        var zeroSubcategoryCount = zeroLiving.Subcategories.Count;
        zeroSnapshot.ZeroAllAmounts();
        zeroStore.Save(zeroSnapshot);
        failures += Expect(!zeroSnapshot.IsSampleData, "zero all amounts clears sample flag");
        failures += Expect(zeroSnapshot.IncomeYearly == 0m, "zero all amounts clears income");
        failures += Expect(zeroSnapshot.OutgoingYearly == 0m, "zero all amounts clears outgoing");
        failures += Expect(zeroSnapshot.RemainingYearly == 0m, "zero all amounts clears remaining");
        failures += Expect(CountItems(zeroSnapshot) == zeroItemCount, "zero all amounts keeps item names as a checklist");
        failures += Expect(zeroLiving.Subcategories.Count == zeroSubcategoryCount, "zero all amounts keeps subcategories");
        failures += Expect(zeroHouse.ItemCount == zeroHouseItems, "zero all amounts keeps house items");
        failures += Expect(AllAmountsAreZero(zeroSnapshot), "zero all amounts sets every amount to 0");
        var zeroReloaded = new BudgetStore(zeroPath).LoadOrSeed();
        failures += Expect(!zeroReloaded.IsSampleData, "reload keeps sample flag cleared after zero");
        failures += Expect(zeroReloaded.IncomeYearly == 0m && zeroReloaded.OutgoingYearly == 0m, "reload keeps zeroed totals");
        failures += Expect(CountItems(zeroReloaded) == zeroItemCount, "reload keeps checklist items after zero");

        var clearPath = Path.Combine(tempDir, "clear-budget.json");
        var clearStore = new BudgetStore(clearPath);
        var clearSnapshot = clearStore.LoadOrSeed();
        var clearLiving = clearSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var clearSubcategoryCount = clearLiving.Subcategories.Count;
        var outgoingCount = clearSnapshot.OutgoingCategories.Count;
        clearSnapshot.ClearAllItems();
        clearStore.Save(clearSnapshot);
        failures += Expect(!clearSnapshot.IsSampleData, "clear all items clears sample flag");
        failures += Expect(CountItems(clearSnapshot) == 0, "clear all items removes every item");
        failures += Expect(clearSnapshot.Income.Items.Count == 0, "clear all items empties income");
        failures += Expect(clearLiving.Subcategories.Count == clearSubcategoryCount, "clear all items keeps subcategories");
        failures += Expect(clearSnapshot.OutgoingCategories.Count == outgoingCount, "clear all items keeps categories");
        failures += Expect(clearSnapshot.IncomeYearly == 0m && clearSnapshot.OutgoingYearly == 0m, "clear all items zeros totals");
        var clearReloaded = new BudgetStore(clearPath).LoadOrSeed();
        var reloadedLiving = clearReloaded.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(!clearReloaded.IsSampleData, "reload keeps sample flag cleared after clear");
        failures += Expect(CountItems(clearReloaded) == 0, "reload keeps items cleared");
        failures += Expect(reloadedLiving is not null && reloadedLiving.Subcategories.Count == clearSubcategoryCount, "reload keeps subcategories after clear");
        return failures;
    }

    private static int CountItems(BudgetSnapshot snapshot)
    {
        var count = snapshot.Income.ItemCount;
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            count += snapshot.OutgoingCategories[i].ItemCount;
        }

        return count;
    }

    private static bool AllAmountsAreZero(BudgetSnapshot snapshot)
    {
        if (!CategoryAmountsAreZero(snapshot.Income))
        {
            return false;
        }

        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            if (!CategoryAmountsAreZero(snapshot.OutgoingCategories[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool CategoryAmountsAreZero(BudgetCategory category)
    {
        if (category.HasSubcategories)
        {
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var items = category.Subcategories[s].Items;
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i].YearlyAmount != 0m || items[i].InputAmount != 0m)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        for (var i = 0; i < category.Items.Count; i++)
        {
            if (category.Items[i].YearlyAmount != 0m || category.Items[i].InputAmount != 0m)
            {
                return false;
            }
        }

        return true;
    }

    private static int FileContains(string path, string fragment, string name)
        => Expect(File.ReadAllText(path).Contains(fragment, StringComparison.Ordinal), name);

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
