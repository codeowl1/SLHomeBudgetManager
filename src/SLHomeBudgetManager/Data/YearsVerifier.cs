using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class YearsVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-years-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifyCreateCopyBlankAndDelete(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL years verifier crashed: " + ex.Message);
            failures++;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
        }

        if (failures == 0)
        {
            Console.WriteLine("Years verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " years verification check(s) failed.");
        return 1;
    }

    private static int VerifyCreateCopyBlankAndDelete(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "years.json");
        var store = new BudgetStore(path);
        var archive = new BudgetArchive(2026, new Dictionary<int, BudgetSnapshot> { [2026] = SampleBudget.Create() });
        store.Save(archive);

        archive = store.LoadOrSeed();
        failures += Expect(archive.YearCount == 1 && archive.ActiveYear == 2026, "years fixture starts with 2026");
        failures += Expect(!archive.TryDeleteYear(2026), "cannot delete the last remaining year");
        failures += Expect(!archive.TryCreateYear(2026, cloneFromActive: true), "cannot create a year that already exists");
        failures += Expect(!archive.TryCreateYear(1899, cloneFromActive: true), "cannot create a year below the valid range");
        failures += Expect(!archive.TryCreateYear(2201, cloneFromActive: false), "cannot create a year above the valid range");

        var sourceIncome = archive.ActiveSnapshot.IncomeYearly;
        var sourceItems = CountItems(archive.ActiveSnapshot);
        failures += Expect(archive.TryCreateYear(2027, cloneFromActive: true), "copy 2026 into 2027");
        failures += Expect(archive.ActiveYear == 2027, "copying a year switches the active year");
        failures += Expect(archive.GetYear(2027)!.IncomeYearly == sourceIncome, "copied year keeps income");
        failures += Expect(CountItems(archive.GetYear(2027)!) == sourceItems, "copied year keeps items");
        failures += Expect(archive.GetYear(2026)!.IncomeYearly == sourceIncome, "source year is unchanged after copy");

        archive.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)!.Items[0].Update("Copied wage", 10m, BudgetPeriod.Yearly);
        archive.ActiveSnapshot.Recalculate();
        failures += Expect(archive.GetYear(2026)!.Income.Items[0].Name != "Copied wage", "editing the copied year does not change the source year");

        failures += Expect(archive.TryCreateYear(2028, cloneFromActive: false), "create a blank 2028");
        failures += Expect(archive.ActiveYear == 2028, "creating a blank year switches the active year");
        failures += Expect(CountItems(archive.ActiveSnapshot) == 0, "blank year starts with no items");
        failures += Expect(archive.ActiveSnapshot.IncomeYearly == 0m, "blank year zeros income");
        failures += Expect(archive.ActiveSnapshot.OutgoingYearly == 0m, "blank year zeros outgoing");
        failures += Expect(archive.ActiveSnapshot.RemainingYearly == 0m, "blank year zeros remaining");
        failures += Expect(archive.GetYear(2027)!.IncomeYearly != 0m, "blank year does not clear the copied year");

        store.Save(archive);
        var reloaded = new BudgetStore(path).LoadOrSeed();
        failures += Expect(reloaded.YearCount == 3, "reload keeps 2026, 2027, and 2028");
        failures += Expect(reloaded.ActiveYear == 2028, "reload keeps the blank year active");
        failures += Expect(reloaded.GetYear(2028)!.IncomeYearly == 0m, "reload keeps blank-year totals at zero");
        failures += Expect(reloaded.GetYear(2027)!.Income.Items[0].Name == "Copied wage", "reload keeps the copied-year edit");

        failures += Expect(reloaded.TryDeleteYear(2028), "can delete the blank year");
        failures += Expect(!reloaded.ContainsYear(2028), "deleted year is gone");
        failures += Expect(reloaded.ActiveYear == 2027, "deleting the active year switches to the nearest remaining year");
        failures += Expect(reloaded.TryDeleteYear(2026), "can delete a non-active extra year");
        failures += Expect(reloaded.YearCount == 1 && reloaded.ContainsYear(2027), "one year remains after deletes");
        failures += Expect(!reloaded.TryDeleteYear(2027), "cannot delete the last remaining year after cleanup");

        store.Save(reloaded);
        var afterDelete = new BudgetStore(path).LoadOrSeed();
        failures += Expect(afterDelete.YearCount == 1 && afterDelete.ActiveYear == 2027, "reload keeps the remaining year");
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
