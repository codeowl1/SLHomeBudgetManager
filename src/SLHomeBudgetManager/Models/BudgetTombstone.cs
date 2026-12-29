namespace SLHomeBudgetManager.Models;

public sealed class BudgetTombstone
{
    public const string YearKind = "year";
    public const string CategoryKind = "category";
    public const string SubcategoryKind = "subcategory";
    public const string ItemKind = "item";

    public BudgetTombstone(string kind, string id, DateTimeOffset deletedAt, int? year = null, string? categoryId = null)
    {
        Kind = kind;
        Id = id;
        DeletedAt = BudgetTimestamps.Normalize(deletedAt);
        Year = year;
        CategoryId = categoryId;
    }

    public string Kind { get; }

    public string Id { get; }

    public DateTimeOffset DeletedAt { get; }

    public int? Year { get; }

    public string? CategoryId { get; }

    public static BudgetTombstone ForYear(int year, DateTimeOffset deletedAt)
        => new(YearKind, year.ToString(), deletedAt, year);

    public static BudgetTombstone ForSubcategory(int year, string categoryId, string subcategoryId, DateTimeOffset deletedAt)
        => new(SubcategoryKind, subcategoryId, deletedAt, year, categoryId);

    public static BudgetTombstone ForItem(int year, string categoryId, string itemId, DateTimeOffset deletedAt)
        => new(ItemKind, itemId, deletedAt, year, categoryId);
}
