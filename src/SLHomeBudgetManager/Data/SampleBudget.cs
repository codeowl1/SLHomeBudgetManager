using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

/// <summary>
/// Sample figures transcribed from Scotty's "Budget Template 1.1" workbook.
/// Living Expenses yearly amounts are the typed inputs; weekly and monthly values are derived.
/// </summary>
public static class SampleBudget
{
    public const string IncomeId = "income";
    public const string LivingExpensesId = "living-expenses";
    public const string DebtId = "debt";
    public const string SavingsId = "savings";
    public const string CharityId = "charity";
    public const string EntertainmentId = "entertainment";

    public static BudgetSnapshot Create()
    {
        var income = new BudgetCategory(
            IncomeId,
            "Income",
            titleBarHex: "#1F8A4C",
            accentHex: "#1F8A4C",
            softFillHex: "#E5F6EB",
            isIncome: true,
            items:
            [
                new BudgetItem("John Doe Wage", 88_400.00m),
                new BudgetItem("Jane Doe Wage", 31_200.00m)
            ],
            subcategories: [],
            subcategoriesEnabled: false);

        var living = new BudgetCategory(
            LivingExpensesId,
            "Living Expenses",
            titleBarHex: "#C24B4B",
            accentHex: "#C45C3E",
            softFillHex: "#F8EBE6",
            isIncome: false,
            items: [],
            subcategories:
            [
                Sub("house-utilities", "House & Utilities", "#D9EAD3", "#5B8A4A",
                [
                    new BudgetItem("Rates", 2_632.00m),
                    new BudgetItem("Electricity", 4_800.00m),
                    new BudgetItem("Phone - Land Line/Mobiles", 840.00m),
                    new BudgetItem("Water", 350.00m),
                    new BudgetItem("Gas", 500.00m),
                    new BudgetItem("General House Expenses", 2_000.00m)
                ]),
                Sub("insurance", "Insurance", "#CFE2F3", "#4F7FA8",
                [
                    new BudgetItem("Car Insurance (Jane Doe)", 700.00m),
                    new BudgetItem("Car Insurance (John Doe)", 750.00m),
                    new BudgetItem("Road Side Assist (Jane Doe)", 100.30m),
                    new BudgetItem("Road Side Assist (John Doe)", 100.30m),
                    new BudgetItem("House Insurance", 1_335.44m),
                    new BudgetItem("Contents Insurance", 528.70m),
                    new BudgetItem("Health Care", 1_648.20m)
                ]),
                Sub("vehicles", "Vehicles", "#D0E0E3", "#4F7C84",
                [
                    new BudgetItem("Car Registration (Jane Doe)", 694.00m),
                    new BudgetItem("Car Registration (John Doe)", 726.00m),
                    new BudgetItem("Trailor Rego", 65.00m),
                    new BudgetItem("Petrol (Jane Doe)", 2_900.00m),
                    new BudgetItem("Petrol (John Doe)", 5_200.00m),
                    new BudgetItem("Car Service (Jane Doe)", 2_000.00m),
                    new BudgetItem("Car Service (John Doe)", 2_600.00m)
                ]),
                Sub("internet", "Internet", "#D9EAD3", "#5B8A4A",
                [
                    new BudgetItem("Internet", 948.00m),
                    new BudgetItem("Astraweb", 100.11m)
                ]),
                Sub("food", "Food", "#FCE5CD", "#C4843A",
                [
                    new BudgetItem("Shopping (Jane Doe)", 5_200.00m),
                    new BudgetItem("Shopping (John Doe)", 7_800.00m)
                ]),
                Sub("dogs", "Dogs", "#E6B8AF", "#B56A5C",
                [
                    new BudgetItem("Nood Dry Food", 2_080.00m),
                    new BudgetItem("Chicken Necks", 480.00m),
                    new BudgetItem("Denta Stix", 341.00m),
                    new BudgetItem("Vet", 0.00m)
                ]),
                Sub("dental-medical", "Dental / Medical", "#D9D2E9", "#7A6BA8",
                [
                    new BudgetItem("Dental - Jane Doe", 2_600.00m),
                    new BudgetItem("Dental - John Doe", 600.00m),
                    new BudgetItem("Medical", 0.00m)
                ]),
                Sub("supplements", "Supplements", "#C9DAF8", "#4F73B5",
                [
                    new BudgetItem("BrocElite", 2_166.00m),
                    new BudgetItem("Kion Aminos Essential Amino Acids Powder Supplement", 2_208.00m),
                    new BudgetItem("CBD", 3_180.00m),
                    new BudgetItem("Magnesium Glycinate 500mg Capsules", 400.00m),
                    new BudgetItem("Ubiquinol 100mg 90 Softgels", 960.00m),
                    new BudgetItem("BioCeuticals D3 + K2 Spray", 150.00m),
                    new BudgetItem("Probiotics", 1_900.00m),
                    new BudgetItem("Best of Bone Broth", 680.00m)
                ])
            ],
            subcategoriesEnabled: true);

        var debt = Flat(DebtId, "Debt", "#C24B4B", "#C24B4B", "#F8E8E8",
        [
            new BudgetItem("Mortgage", 52_000.00m)
        ]);

        var savings = Flat(SavingsId, "Savings", "#5E9A4A", "#5E9A4A", "#E8F3E4",
        [
            new BudgetItem("Christmas", 2_080.00m),
            new BudgetItem("Emergency", 0.00m)
        ]);

        var charity = Flat(CharityId, "Charity", "#7A68B0", "#7A68B0", "#EEEAF6",
        [
            new BudgetItem("Tithe", 2_600.00m)
        ]);

        var entertainment = Flat(EntertainmentId, "Entertainment", "#4F8A96", "#4F8A96", "#E6F1F3",
        [
            new BudgetItem("Jane Doe", 0.00m),
            new BudgetItem("John Doe", 0.00m)
        ]);

        return new BudgetSnapshot(
            "Budget Summary",
            income,
            [living, debt, savings, charity, entertainment],
            isSampleData: true);
    }

    public static BudgetArchive CreateArchive()
        => BudgetArchive.FromSingleYear(Create(), BudgetArchive.CurrentCalendarYear);

    public static BudgetSnapshot CreateEmpty()
    {
        var factory = Create();
        var outgoing = new BudgetCategory[factory.OutgoingCategories.Count];
        for (var i = 0; i < outgoing.Length; i++)
        {
            outgoing[i] = WithoutItems(factory.OutgoingCategories[i]);
        }

        var empty = new BudgetSnapshot(factory.Title, WithoutItems(factory.Income), outgoing, isSampleData: false);
        empty.Recalculate();
        return empty;
    }

    /// <summary>
    /// Living Expenses preview with a large Uncategorized group, used by the bulk-assign screenshots.
    /// Default sample data stays unchanged so seed totals and verifiers keep matching the workbook.
    /// </summary>
    public static BudgetSnapshot CreateBulkAssignPreview()
    {
        var snapshot = Create();
        var living = snapshot.FindCategory(LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");

        foreach (var item in BulkAssignUncategorizedItems)
        {
            living.AddItem(item, BudgetCategory.UncategorizedId);
        }

        snapshot.Recalculate();
        return snapshot;
    }

    private static readonly BudgetItem[] BulkAssignUncategorizedItems =
    [
        new("Amazon Marketplace", 186.40m),
        new("Chemist Warehouse", 94.20m),
        new("Haircut", 280.00m),
        new("Netflix", 275.88m),
        new("Spotify", 155.88m),
        new("Audible", 179.40m),
        new("News subscription", 120.00m),
        new("Dry cleaning", 96.00m),
        new("Postage", 42.50m),
        new("Hardware store", 164.00m),
        new("Garden centre", 210.00m),
        new("Officeworks", 78.30m),
        new("Kmart household", 132.00m),
        new("Birthday gifts", 240.00m),
        new("School photos", 65.00m),
        new("Parking", 88.00m),
        new("Tolls", 146.70m),
        new("Coffee pods", 112.00m),
        new("Batteries", 28.40m),
        new("Light globes", 36.00m),
        new("Cleaning products", 74.50m),
        new("Takeaway", 320.00m),
        new("Uber", 98.60m),
        new("Stationery", 41.20m),
        new("Phone case", 39.00m),
        new("Streaming rental", 24.99m),
        new("Miscellaneous cash", 150.00m)
    ];

    /// <summary>
    /// Optional three-year preview used for History screenshots. Default sample data stays a single year.
    /// </summary>
    public static BudgetArchive CreateHistoryPreview()
    {
        var year2026 = Create();
        year2026.IsSampleData = false;

        var year2027 = year2026.Clone();
        ApplyPreviewAdjustments(year2027, incomeFactor: 1.03m, livingFactor: 1.06m, insuranceFactor: 1.12m, foodFactor: 1.08m, vehiclesFactor: 1.05m, mortgageDelta: 0m);

        var year2028 = year2026.Clone();
        ApplyPreviewAdjustments(year2028, incomeFactor: 1.06m, livingFactor: 1.11m, insuranceFactor: 1.22m, foodFactor: 1.15m, vehiclesFactor: 1.09m, mortgageDelta: -1_200m);

        return new BudgetArchive(
            2028,
            new Dictionary<int, BudgetSnapshot>
            {
                [2026] = year2026,
                [2027] = year2027,
                [2028] = year2028
            });
    }

    private static void ApplyPreviewAdjustments(
        BudgetSnapshot snapshot,
        decimal incomeFactor,
        decimal livingFactor,
        decimal insuranceFactor,
        decimal foodFactor,
        decimal vehiclesFactor,
        decimal mortgageDelta)
    {
        ScaleCategoryItems(snapshot.Income, incomeFactor);

        var living = snapshot.FindCategory(LivingExpensesId);
        if (living is not null)
        {
            ScaleSubcategory(living, "house-utilities", livingFactor);
            ScaleSubcategory(living, "insurance", insuranceFactor);
            ScaleSubcategory(living, "vehicles", vehiclesFactor);
            ScaleSubcategory(living, "food", foodFactor);
            ScaleNamedItem(living, "Electricity", livingFactor + 0.04m);
            ScaleNamedItem(living, "Rates", 1.03m);
            ScaleNamedItem(living, "House Insurance", insuranceFactor + 0.03m);
        }

        var debt = snapshot.FindCategory(DebtId);
        if (debt is not null && mortgageDelta != 0m)
        {
            AdjustNamedItem(debt, "Mortgage", mortgageDelta);
        }

        snapshot.IsSampleData = false;
        snapshot.Recalculate();
    }

    private static void ScaleCategoryItems(BudgetCategory category, decimal factor)
    {
        var items = category.CollectItems();
        for (var i = 0; i < items.Count; i++)
        {
            ScaleItem(category, items[i], factor);
        }
    }

    private static void ScaleSubcategory(BudgetCategory category, string subcategoryId, decimal factor)
    {
        var subcategory = category.FindSubcategory(subcategoryId);
        if (subcategory is null)
        {
            return;
        }

        var items = subcategory.Items;
        for (var i = 0; i < items.Count; i++)
        {
            ScaleItem(category, items[i], factor);
        }
    }

    private static void ScaleNamedItem(BudgetCategory category, string name, decimal factor)
    {
        var item = FindItemByName(category, name);
        if (item is not null)
        {
            ScaleItem(category, item, factor);
        }
    }

    private static void AdjustNamedItem(BudgetCategory category, string name, decimal yearlyDelta)
    {
        var item = FindItemByName(category, name);
        if (item is null)
        {
            return;
        }

        var next = item.YearlyAmount + yearlyDelta;
        if (next < 0m)
        {
            next = 0m;
        }

        category.UpdateItem(item.Id, item.Name, next, BudgetPeriod.Yearly, item.SubcategoryId);
    }

    private static void ScaleItem(BudgetCategory category, BudgetItem item, decimal factor)
    {
        var yearly = decimal.Round(item.YearlyAmount * factor, 2, MidpointRounding.AwayFromZero);
        category.UpdateItem(item.Id, item.Name, yearly, BudgetPeriod.Yearly, item.SubcategoryId);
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

    private static BudgetCategory WithoutItems(BudgetCategory source)
    {
        var subcategories = new List<BudgetSubcategory>(source.Subcategories.Count);
        for (var i = 0; i < source.Subcategories.Count; i++)
        {
            var subcategory = source.Subcategories[i];
            subcategories.Add(new BudgetSubcategory(
                subcategory.Id,
                subcategory.Name,
                subcategory.FillHex,
                subcategory.AccentHex,
                items: []));
        }

        return new BudgetCategory(
            source.Id,
            source.Name,
            source.TitleBarHex,
            source.AccentHex,
            source.SoftFillHex,
            source.IsIncome,
            items: [],
            subcategories,
            BudgetCategory.DefaultSubcategoriesEnabled(source.Id));
    }

    private static BudgetCategory Flat(
        string id,
        string name,
        string titleBarHex,
        string accentHex,
        string softFillHex,
        IReadOnlyList<BudgetItem> items)
        => new(id, name, titleBarHex, accentHex, softFillHex, isIncome: false, items, subcategories: [], subcategoriesEnabled: false);

    private static BudgetSubcategory Sub(
        string id,
        string name,
        string fillHex,
        string accentHex,
        IReadOnlyList<BudgetItem> items)
        => new(id, name, fillHex, accentHex, items);
}
