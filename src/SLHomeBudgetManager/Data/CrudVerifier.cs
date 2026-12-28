using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;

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

            var archive = store.LoadOrSeed();
            var snapshot = archive.ActiveSnapshot;
            failures += Expect(File.Exists(path), "first launch seeds budget.json");
            failures += Expect(snapshot.IncomeYearly == 119_600.00m, "seed income yearly");
            failures += Expect(snapshot.OutgoingYearly == 118_943.05m, "seed outgoing yearly");
            failures += Expect(snapshot.RemainingYearly == 656.95m, "seed remaining yearly");

            var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
                ?? throw new InvalidOperationException("Living Expenses missing.");
            failures += Expect(living.DefaultInputPeriod == BudgetPeriod.Yearly, "living expenses default period is yearly");
            failures += Expect(living.SubcategoriesEnabled, "seed living expenses has subcategories enabled");
            failures += Expect(living.Subcategories.Count == 8, "seed has 8 living expenses subcategories");
            failures += Expect(living.FindSubcategory("house-utilities")?.Name == "House & Utilities", "seed house subcategory name");
            failures += Expect(living.FindSubcategory("vehicles")?.Name == "Vehicles", "seed vehicles subcategory name");
            failures += Expect(living.FindSubcategory("supplements")?.FillHex == "#C9DAF8", "seed supplements pastel fill");
            failures += FileContains(path, "House", "seed budget.json stores subcategory names");
            failures += FileContains(path, "Utilities", "seed budget.json stores subcategory name text");
            failures += Expect(snapshot.IsSampleData, "first launch marks sample data");
            failures += FileContains(path, "\"isSampleData\": true", "seed budget.json stores isSampleData true");
            failures += FileContains(path, "\"fillHex\": \"#D9EAD3\"", "seed budget.json stores subcategory colours");
            failures += FileContains(path, "\"subcategoriesEnabled\": true", "seed budget.json stores living subcategories enabled");
            failures += FileContains(path, "\"subcategoryId\": \"house-utilities\"", "seed budget.json stores item subcategory ids");

            var income = snapshot.FindCategory(SampleBudget.IncomeId)
                ?? throw new InvalidOperationException("Income missing.");
            failures += Expect(income.DefaultInputPeriod == BudgetPeriod.Weekly, "income default period is weekly");
            failures += Expect(!income.SubcategoriesEnabled, "seed income has subcategories disabled");
            failures += Expect(income.Subcategories.Count == 0, "seed income has no subcategories");
            failures += Expect(!snapshot.FindCategory(SampleBudget.DebtId)!.SubcategoriesEnabled, "seed debt has subcategories disabled");
            failures += Expect(!snapshot.FindCategory(SampleBudget.SavingsId)!.SubcategoriesEnabled, "seed savings has subcategories disabled");
            failures += Expect(!snapshot.FindCategory(SampleBudget.CharityId)!.SubcategoriesEnabled, "seed charity has subcategories disabled");
            failures += Expect(!snapshot.FindCategory(SampleBudget.EntertainmentId)!.SubcategoriesEnabled, "seed entertainment has subcategories disabled");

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
            store.Save(archive);

            var reloaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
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
            failures += VerifyIncomeSubcategories(tempDir);
            failures += VerifySubcategoryTogglePreservesAssignments(tempDir);
            failures += VerifyLegacySubcategoriesEnabledUpgrade(tempDir);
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

        var loaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        var living = loaded.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(living is not null, "legacy load finds living expenses");
        if (living is null)
        {
            return failures;
        }

        failures += Expect(living.SubcategoriesEnabled, "legacy load defaults living expenses subcategories on");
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
        var archive = store.LoadOrSeed();
        var snapshot = archive.ActiveSnapshot;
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

        store.Save(archive);
        var reloaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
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
        store.Save(archive);

        var afterDelete = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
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

        var loaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        failures += Expect(!loaded.IsSampleData, "older budget.json without isSampleData defaults to false");
        return failures;
    }

    private static int VerifyStartFresh(string tempDir)
    {
        var failures = 0;

        var zeroPath = Path.Combine(tempDir, "zero-budget.json");
        var zeroStore = new BudgetStore(zeroPath);
        var zeroArchive = zeroStore.LoadOrSeed();
        var zeroSnapshot = zeroArchive.ActiveSnapshot;
        var zeroLiving = zeroSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var zeroHouse = zeroLiving.FindSubcategory("house-utilities")
            ?? throw new InvalidOperationException("House subcategory missing.");
        var zeroItemCount = CountItems(zeroSnapshot);
        var zeroHouseItems = zeroHouse.ItemCount;
        var zeroSubcategoryCount = zeroLiving.Subcategories.Count;
        zeroSnapshot.ZeroAllAmounts();
        zeroStore.Save(zeroArchive);
        failures += Expect(!zeroSnapshot.IsSampleData, "zero all amounts clears sample flag");
        failures += Expect(zeroSnapshot.IncomeYearly == 0m, "zero all amounts clears income");
        failures += Expect(zeroSnapshot.OutgoingYearly == 0m, "zero all amounts clears outgoing");
        failures += Expect(zeroSnapshot.RemainingYearly == 0m, "zero all amounts clears remaining");
        failures += Expect(CountItems(zeroSnapshot) == zeroItemCount, "zero all amounts keeps item names as a checklist");
        failures += Expect(zeroLiving.Subcategories.Count == zeroSubcategoryCount, "zero all amounts keeps subcategories");
        failures += Expect(zeroHouse.ItemCount == zeroHouseItems, "zero all amounts keeps house items");
        failures += Expect(AllAmountsAreZero(zeroSnapshot), "zero all amounts sets every amount to 0");
        var zeroReloaded = new BudgetStore(zeroPath).LoadOrSeed().ActiveSnapshot;
        failures += Expect(!zeroReloaded.IsSampleData, "reload keeps sample flag cleared after zero");
        failures += Expect(zeroReloaded.IncomeYearly == 0m && zeroReloaded.OutgoingYearly == 0m, "reload keeps zeroed totals");
        failures += Expect(CountItems(zeroReloaded) == zeroItemCount, "reload keeps checklist items after zero");

        var clearPath = Path.Combine(tempDir, "clear-budget.json");
        var clearStore = new BudgetStore(clearPath);
        var clearArchive = clearStore.LoadOrSeed();
        var clearSnapshot = clearArchive.ActiveSnapshot;
        var clearLiving = clearSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var clearSubcategoryCount = clearLiving.Subcategories.Count;
        var outgoingCount = clearSnapshot.OutgoingCategories.Count;
        clearSnapshot.ClearAllItems();
        clearStore.Save(clearArchive);
        failures += Expect(!clearSnapshot.IsSampleData, "clear all items clears sample flag");
        failures += Expect(CountItems(clearSnapshot) == 0, "clear all items removes every item");
        failures += Expect(clearSnapshot.Income.Items.Count == 0, "clear all items empties income");
        failures += Expect(clearLiving.Subcategories.Count == clearSubcategoryCount, "clear all items keeps subcategories");
        failures += Expect(clearSnapshot.OutgoingCategories.Count == outgoingCount, "clear all items keeps categories");
        failures += Expect(clearSnapshot.IncomeYearly == 0m && clearSnapshot.OutgoingYearly == 0m, "clear all items zeros totals");
        var clearReloaded = new BudgetStore(clearPath).LoadOrSeed().ActiveSnapshot;
        var reloadedLiving = clearReloaded.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(!clearReloaded.IsSampleData, "reload keeps sample flag cleared after clear");
        failures += Expect(CountItems(clearReloaded) == 0, "reload keeps items cleared");
        failures += Expect(reloadedLiving is not null && reloadedLiving.Subcategories.Count == clearSubcategoryCount, "reload keeps subcategories after clear");
        return failures;
    }

    private static int VerifyIncomeSubcategories(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "income-subcategories.json");
        var store = new BudgetStore(path);
        var archive = store.LoadOrSeed();
        var snapshot = archive.ActiveSnapshot;
        var income = snapshot.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Income missing.");

        income.SetSubcategoriesEnabled(true);
        var wages = income.AddSubcategory("Wages", "#D9EAD3", "#5B8A4A");
        var investments = income.AddSubcategory("Investments", "#CFE2F3", "#4F7FA8");
        snapshot.Recalculate();
        failures += Expect(income.SubcategoriesEnabled, "enable income subcategories");
        failures += Expect(income.FindSubcategory(wages.Id)?.Name == "Wages", "add wages subcategory");
        failures += Expect(income.FindSubcategory(investments.Id)?.Name == "Investments", "add investments subcategory");

        var john = FindItemByName(income, "John Doe Wage");
        var jane = FindItemByName(income, "Jane Doe Wage");
        failures += Expect(john is not null && jane is not null, "seed income items remain after enabling subcategories");
        if (john is not null)
        {
            failures += Expect(
                income.UpdateItem(john.Id, john.Name, john.InputAmount, john.InputPeriod, wages.Id),
                "assign john wage to wages");
        }

        if (jane is not null)
        {
            failures += Expect(
                income.UpdateItem(jane.Id, jane.Name, jane.InputAmount, jane.InputPeriod, wages.Id),
                "assign jane wage to wages");
        }

        income.AddItem(BudgetItem.FromInput("Index Fund", 2_400m, BudgetPeriod.Yearly), investments.Id);
        snapshot.Recalculate();
        store.Save(archive);

        var json = File.ReadAllText(path);
        failures += Expect(json.Contains("\"subcategoriesEnabled\": true", StringComparison.Ordinal), "income enable persists");
        failures += Expect(json.Contains("\"name\": \"Wages\"", StringComparison.Ordinal), "budget.json stores wages subcategory");
        failures += Expect(json.Contains("\"name\": \"Investments\"", StringComparison.Ordinal), "budget.json stores investments subcategory");
        failures += Expect(json.Contains("\"subcategoryId\": \"" + wages.Id + "\"", StringComparison.Ordinal), "budget.json stores wages item subcategory id");
        failures += Expect(json.Contains("\"subcategoryName\": \"Investments\"", StringComparison.Ordinal), "budget.json stores investments item subcategory name");

        var reloaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        var reloadedIncome = reloaded.FindCategory(SampleBudget.IncomeId);
        failures += Expect(reloadedIncome is not null && reloadedIncome.SubcategoriesEnabled, "reload keeps income subcategories enabled");
        failures += Expect(reloadedIncome is not null && reloadedIncome.FindSubcategory(wages.Id)?.ItemCount == 2, "reload keeps wages assignments");
        failures += Expect(reloadedIncome is not null && reloadedIncome.FindSubcategory(investments.Id)?.ItemCount == 1, "reload keeps investments assignments");
        var reloadedJohn = reloadedIncome is null ? null : FindItemByName(reloadedIncome, "John Doe Wage");
        failures += Expect(reloadedJohn is not null && reloadedJohn.SubcategoryId == wages.Id, "reload keeps john wage subcategory id");
        failures += Expect(reloadedJohn is not null && reloadedJohn.SubcategoryName == "Wages", "reload keeps john wage subcategory name");
        return failures;
    }

    private static int VerifySubcategoryTogglePreservesAssignments(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "toggle-subcategories.json");
        var store = new BudgetStore(path);
        var archive = store.LoadOrSeed();
        var snapshot = archive.ActiveSnapshot;
        var income = snapshot.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Income missing.");
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");

        income.SetSubcategoriesEnabled(true);
        var wages = income.AddSubcategory("Wages", "#D9EAD3", "#5B8A4A");
        var investments = income.AddSubcategory("Investments", "#CFE2F3", "#4F7FA8");
        var john = FindItemByName(income, "John Doe Wage")
            ?? throw new InvalidOperationException("John Doe Wage missing.");
        var jane = FindItemByName(income, "Jane Doe Wage")
            ?? throw new InvalidOperationException("Jane Doe Wage missing.");
        income.UpdateItem(john.Id, john.Name, john.InputAmount, john.InputPeriod, wages.Id);
        income.UpdateItem(jane.Id, jane.Name, jane.InputAmount, jane.InputPeriod, investments.Id);
        snapshot.Recalculate();

        var incomePage = new CategoryDetailViewModel(income, () => { }, () => { });
        failures += Expect(!incomePage.IsFlatList && incomePage.VisibleSections.Count == 2, "income grouped list shows wages and investments");

        income.SetSubcategoriesEnabled(false);
        incomePage.Refresh();
        failures += Expect(incomePage.IsFlatList, "turning income subcategories off flattens the displayed list");
        failures += Expect(incomePage.VisibleLines.Count == 2, "flattened income list still shows both items");
        failures += Expect(incomePage.VisibleSections.Count == 0, "flattened income list hides subcategory headers");
        failures += Expect(!incomePage.CanManageSubcategories, "flattened income hides manage subcategories");
        income.FindItem(john.Id, out var johnSub);
        failures += Expect(john.SubcategoryId == wages.Id, "turning income subcategories off keeps john subcategory id");
        failures += Expect(johnSub is not null && johnSub.Id == wages.Id, "turning income subcategories off keeps john in wages");
        store.Save(archive);

        var disabledJson = File.ReadAllText(path);
        failures += Expect(disabledJson.Contains("\"id\": \"income\"", StringComparison.Ordinal), "disabled income category is persisted");
        failures += Expect(disabledJson.Contains("\"subcategoryId\": \"" + wages.Id + "\"", StringComparison.Ordinal), "disabled income keeps wages subcategory id in budget.json");
        failures += Expect(disabledJson.Contains("\"subcategoryId\": \"" + investments.Id + "\"", StringComparison.Ordinal), "disabled income keeps investments subcategory id in budget.json");
        failures += Expect(disabledJson.Contains("\"name\": \"Wages\"", StringComparison.Ordinal), "disabled income keeps wages subcategory in budget.json");

        var reloadedDisabled = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        var reloadedIncome = reloadedDisabled.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Reloaded income missing.");
        failures += Expect(!reloadedIncome.SubcategoriesEnabled, "reload keeps income subcategories off");
        var reloadedJohn = FindItemByName(reloadedIncome, "John Doe Wage");
        failures += Expect(reloadedJohn is not null && reloadedJohn.SubcategoryId == wages.Id, "reload keeps john wages assignment while subcategories are off");
        failures += Expect(reloadedIncome.FindSubcategory(wages.Id)?.ItemCount == 1, "reload keeps wages group while subcategories are off");

        reloadedIncome.SetSubcategoriesEnabled(true);
        var restoredPage = new CategoryDetailViewModel(reloadedIncome, () => { }, () => { });
        failures += Expect(!restoredPage.IsFlatList, "turning income subcategories back on restores grouped list");
        failures += Expect(restoredPage.VisibleSections.Count == 2, "turning income subcategories back on restores wages and investments");
        failures += Expect(FindSectionItemCount(restoredPage, wages.Id) == 1, "restored wages group keeps john");
        failures += Expect(FindSectionItemCount(restoredPage, investments.Id) == 1, "restored investments group keeps jane");

        var livingPage = new CategoryDetailViewModel(living, () => { }, () => { });
        failures += Expect(!livingPage.IsFlatList && livingPage.VisibleSections.Count == 8, "living expenses starts grouped");
        var rates = living.FindItem("rates", out var ratesSub);
        if (rates is null)
        {
            rates = FindItemByName(living, "Rates");
            living.FindItem(rates!.Id, out ratesSub);
        }

        failures += Expect(rates is not null && ratesSub is not null && ratesSub.Id == "house-utilities", "rates starts in house utilities");
        living.SetSubcategoriesEnabled(false);
        livingPage.Refresh();
        failures += Expect(livingPage.IsFlatList, "turning living expenses subcategories off flattens the displayed list");
        failures += Expect(livingPage.VisibleLines.Count == living.ItemCount, "flattened living expenses list shows every item");
        failures += Expect(livingPage.VisibleSections.Count == 0, "flattened living expenses hides subcategory headers");
        failures += Expect(rates is not null && rates.SubcategoryId == "house-utilities", "turning living expenses off keeps rates subcategory id");
        store.Save(archive);
        var livingDisabledJson = File.ReadAllText(path);
        failures += Expect(livingDisabledJson.Contains("\"subcategoryId\": \"house-utilities\"", StringComparison.Ordinal), "disabled living expenses keeps house utilities ids in budget.json");
        failures += Expect(livingDisabledJson.Contains("\"id\": \"house-utilities\"", StringComparison.Ordinal), "disabled living expenses keeps subcategory list in budget.json");

        var reloadedLivingOff = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        var livingOff = reloadedLivingOff.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Reloaded living expenses missing.");
        failures += Expect(!livingOff.SubcategoriesEnabled, "reload keeps living expenses subcategories off");
        failures += Expect(livingOff.FindSubcategory("house-utilities") is not null, "reload keeps living expenses subcategory list while off");
        var reloadedRates = FindItemByName(livingOff, "Rates");
        failures += Expect(reloadedRates is not null && reloadedRates.SubcategoryId == "house-utilities", "reload keeps rates assignment while living subcategories are off");

        livingOff.SetSubcategoriesEnabled(true);
        var livingRestored = new CategoryDetailViewModel(livingOff, () => { }, () => { });
        failures += Expect(!livingRestored.IsFlatList && livingRestored.VisibleSections.Count == 8, "turning living expenses subcategories back on restores grouping");
        failures += Expect(FindSectionItemCount(livingRestored, "house-utilities") > 0, "restored living expenses keeps house utilities items");
        return failures;
    }

    private static int VerifyLegacySubcategoriesEnabledUpgrade(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-subcategories-enabled.json");
        File.WriteAllText(path, """
            {
              "version": 2,
              "title": "Budget Summary",
              "isSampleData": false,
              "categories": [
                {
                  "id": "income",
                  "items": [
                    { "id": "john", "name": "John Doe Wage", "amount": 88400.00, "period": "Yearly" }
                  ],
                  "subcategories": []
                },
                {
                  "id": "living-expenses",
                  "items": [],
                  "subcategories": [
                    {
                      "id": "house-utilities",
                      "name": "House & Utilities",
                      "fillHex": "#D9EAD3",
                      "accentHex": "#5B8A4A",
                      "items": [ { "id": "rates", "name": "Rates", "amount": 2632.00, "period": "Yearly" } ]
                    },
                    { "id": "insurance", "name": "Insurance", "fillHex": "#CFE2F3", "accentHex": "#4F7FA8", "items": [] },
                    { "id": "vehicles", "name": "Vehicles", "fillHex": "#D0E0E3", "accentHex": "#4F7C84", "items": [] },
                    { "id": "internet", "name": "Internet", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [] },
                    { "id": "food", "name": "Food", "fillHex": "#FCE5CD", "accentHex": "#C4843A", "items": [] },
                    { "id": "dogs", "name": "Dogs", "fillHex": "#E6B8AF", "accentHex": "#B56A5C", "items": [] },
                    { "id": "dental-medical", "name": "Dental / Medical", "fillHex": "#D9D2E9", "accentHex": "#7A6BA8", "items": [] },
                    { "id": "supplements", "name": "Supplements", "fillHex": "#C9DAF8", "accentHex": "#4F73B5", "items": [] }
                  ]
                },
                { "id": "debt", "items": [ { "id": "mortgage", "name": "Mortgage", "amount": 52000.00, "period": "Yearly" } ], "subcategories": [] },
                { "id": "savings", "items": [], "subcategories": [] },
                { "id": "charity", "items": [], "subcategories": [] },
                { "id": "entertainment", "items": [], "subcategories": [] }
              ]
            }
            """);

        var loaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot;
        var living = loaded.FindCategory(SampleBudget.LivingExpensesId);
        var income = loaded.FindCategory(SampleBudget.IncomeId);
        failures += Expect(living is not null && living.SubcategoriesEnabled, "legacy file without subcategoriesEnabled defaults living expenses on");
        failures += Expect(living is not null && living.Subcategories.Count == 8, "legacy file without subcategoriesEnabled keeps 8 living subcategories");
        failures += Expect(income is not null && !income.SubcategoriesEnabled, "legacy file without subcategoriesEnabled defaults income off");
        failures += Expect(income is not null && income.Subcategories.Count == 0, "legacy file without subcategoriesEnabled does not invent income subcategories");
        failures += Expect(loaded.FindCategory(SampleBudget.DebtId) is { SubcategoriesEnabled: false }, "legacy file defaults debt subcategories off");
        failures += Expect(loaded.FindCategory(SampleBudget.SavingsId) is { SubcategoriesEnabled: false }, "legacy file defaults savings subcategories off");
        failures += Expect(loaded.FindCategory(SampleBudget.CharityId) is { SubcategoriesEnabled: false }, "legacy file defaults charity subcategories off");
        failures += Expect(loaded.FindCategory(SampleBudget.EntertainmentId) is { SubcategoriesEnabled: false }, "legacy file defaults entertainment subcategories off");
        var rates = living is null ? null : FindItemByName(living, "Rates");
        failures += Expect(rates is not null && rates.SubcategoryId == "house-utilities", "legacy upgrade stamps living item subcategory ids");

        var missingLivingSubsPath = Path.Combine(tempDir, "legacy-missing-living-subs.json");
        File.WriteAllText(missingLivingSubsPath, """
            {
              "version": 1,
              "title": "Budget Summary",
              "categories": [
                { "id": "living-expenses", "items": [], "subcategories": [] },
                { "id": "income", "items": [], "subcategories": [] }
              ]
            }
            """);
        var missing = new BudgetStore(missingLivingSubsPath).LoadOrSeed().ActiveSnapshot;
        var missingLiving = missing.FindCategory(SampleBudget.LivingExpensesId);
        failures += Expect(missingLiving is not null && missingLiving.SubcategoriesEnabled, "legacy living expenses without the flag defaults on");
        failures += Expect(missingLiving is not null && missingLiving.Subcategories.Count == 8, "legacy living expenses without subcategories seeds the 8 defaults");
        failures += Expect(missing.FindCategory(SampleBudget.IncomeId) is { SubcategoriesEnabled: false }, "legacy income without the flag defaults off");
        return failures;
    }

    private static int FindSectionItemCount(CategoryDetailViewModel page, string subcategoryId)
    {
        var section = page.FindVisibleSection(subcategoryId);
        return section?.Lines.Count ?? 0;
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
        var items = category.CollectItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].YearlyAmount != 0m || items[i].InputAmount != 0m)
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
