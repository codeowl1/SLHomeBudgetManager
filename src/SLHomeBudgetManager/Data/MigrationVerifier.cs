using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class MigrationVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-migration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifyVersion1SingleYear(tempDir);
            failures += VerifyVersion5MissingSampleStamp(tempDir);
            failures += VerifyCorruptFileReseeds(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL migration verifier crashed: " + ex.Message);
            failures++;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
        }

        if (failures == 0)
        {
            Console.WriteLine("Migration verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " migration verification check(s) failed.");
        return 1;
    }

    private static int VerifyVersion1SingleYear(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "v1.json");
        File.WriteAllText(path, """
            {
              "version": 1,
              "title": "Budget Summary",
              "categories": [
                {
                  "id": "income",
                  "items": [
                    { "name": "Legacy Wage", "amount": 1200.00, "period": "Monthly" }
                  ],
                  "subcategories": []
                },
                {
                  "id": "living-expenses",
                  "items": [],
                  "subcategories": [
                    {
                      "id": "house-utilities",
                      "items": [
                        { "name": "Legacy Rates", "amount": 50.00, "period": "Weekly" }
                      ]
                    }
                  ]
                },
                { "id": "debt", "items": [], "subcategories": [] },
                { "id": "savings", "items": [], "subcategories": [] },
                { "id": "charity", "items": [], "subcategories": [] },
                { "id": "entertainment", "items": [], "subcategories": [] }
              ]
            }
            """);

        var archive = new BudgetStore(path).LoadOrSeed();
        var snapshot = archive.ActiveSnapshot;
        var income = snapshot.FindCategory(SampleBudget.IncomeId);
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId);
        var wage = income?.Items.Count > 0 ? income.Items[0] : null;
        var rates = living is null ? null : FindItem(living, "Legacy Rates");

        failures += Expect(archive.YearCount == 1, "version 1 file migrates to a single-year archive");
        failures += Expect(wage is not null && wage.Name == "Legacy Wage", "version 1 keeps the income item name");
        failures += Expect(wage is not null && wage.YearlyAmount == 14400m, "version 1 monthly 1200 converts to yearly 14400");
        failures += Expect(rates is not null && rates.YearlyAmount == 2600m, "version 1 weekly 50 converts to yearly 2600");
        failures += Expect(snapshot.IncomeYearly == 14400m, "version 1 income total uses converted yearly amounts");
        failures += Expect(snapshot.OutgoingYearly == 2600m, "version 1 outgoing total uses converted yearly amounts");
        failures += Expect(snapshot.RemainingYearly == 11800m, "version 1 remaining is income minus outgoing");
        failures += Expect(living is not null && living.Subcategories.Count == 8, "version 1 living expenses seeds the 8 default subcategories");

        var rewritten = File.ReadAllText(path);
        failures += Expect(rewritten.Contains("\"version\": 6", StringComparison.Ordinal), "version 1 rewrite stores document version 6");
        failures += Expect(rewritten.Contains("\"activeYear\":", StringComparison.Ordinal), "version 1 rewrite stores activeYear");
        failures += Expect(rewritten.Contains("\"years\":", StringComparison.Ordinal), "version 1 rewrite stores a years map");
        return failures;
    }

    private static int VerifyVersion5MissingSampleStamp(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "v5.json");
        File.WriteAllText(path, """
            {
              "version": 5,
              "title": "Budget Summary",
              "isSampleData": false,
              "activeYear": 2026,
              "updatedAt": "2026-01-02T00:00:00.0000000+00:00",
              "years": {
                "2026": {
                  "id": "2026",
                  "title": "Budget Summary",
                  "isSampleData": false,
                  "updatedAt": "2026-01-02T00:00:00.0000000+00:00",
                  "categories": [
                    { "id": "income", "subcategoriesEnabled": false, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [ { "id": "wage", "name": "Wage", "amount": 1000, "period": "Yearly", "updatedAt": "2026-01-02T00:00:00.0000000+00:00" } ], "subcategories": [] },
                    { "id": "living-expenses", "subcategoriesEnabled": true, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [], "subcategories": [ { "id": "house-utilities", "name": "House & Utilities", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [] } ] },
                    { "id": "debt", "subcategoriesEnabled": false, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [], "subcategories": [] },
                    { "id": "savings", "subcategoriesEnabled": false, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [], "subcategories": [] },
                    { "id": "charity", "subcategoriesEnabled": false, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [], "subcategories": [] },
                    { "id": "entertainment", "subcategoriesEnabled": false, "updatedAt": "2026-01-02T00:00:00.0000000+00:00", "items": [], "subcategories": [] }
                  ]
                }
              },
              "categories": []
            }
            """);

        var archive = new BudgetStore(path).LoadOrSeed();
        failures += Expect(archive.ActiveYear == 2026, "version 5 keeps the active year");
        failures += Expect(archive.ActiveSnapshot.IncomeYearly == 1000m, "version 5 keeps the income amount");
        failures += Expect(!archive.ActiveSnapshot.IsSampleData, "version 5 keeps the sample-data flag");
        var rewritten = File.ReadAllText(path);
        failures += Expect(rewritten.Contains("\"version\": 6", StringComparison.Ordinal), "version 5 rewrite stores document version 6");
        failures += Expect(rewritten.Contains("\"sampleDataUpdatedAt\":", StringComparison.Ordinal), "version 5 rewrite adds sampleDataUpdatedAt");
        return failures;
    }

    private static int VerifyCorruptFileReseeds(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "corrupt.json");
        File.WriteAllText(path, "{ this is not budget json");
        var archive = new BudgetStore(path).LoadOrSeed();
        failures += Expect(archive.ActiveSnapshot.IncomeYearly == 119_600.00m, "corrupt budget.json reseeds sample income");
        failures += Expect(File.ReadAllText(path).Contains("\"version\": 6", StringComparison.Ordinal), "corrupt budget.json is rewritten as version 6");
        return failures;
    }

    private static BudgetItem? FindItem(BudgetCategory category, string name)
    {
        var items = category.CollectItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Name == name)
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
