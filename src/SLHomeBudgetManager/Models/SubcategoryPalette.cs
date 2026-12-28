namespace SLHomeBudgetManager.Models;

public sealed class SubcategorySwatch
{
    public SubcategorySwatch(string id, string name, string fillHex, string accentHex)
    {
        Id = id;
        Name = name;
        FillHex = fillHex;
        AccentHex = accentHex;
    }

    public string Id { get; }

    public string Name { get; }

    public string FillHex { get; }

    public string AccentHex { get; }
}

public static class SubcategoryPalette
{
    public static IReadOnlyList<SubcategorySwatch> Swatches { get; } =
    [
        new("sage", "Sage", "#D9EAD3", "#5B8A4A"),
        new("sky", "Sky", "#CFE2F3", "#4F7FA8"),
        new("mist", "Mist", "#D0E0E3", "#4F7C84"),
        new("peach", "Peach", "#FCE5CD", "#C4843A"),
        new("clay", "Clay", "#E6B8AF", "#B56A5C"),
        new("lilac", "Lilac", "#D9D2E9", "#7A6BA8"),
        new("periwinkle", "Periwinkle", "#C9DAF8", "#4F73B5"),
        new("mint", "Mint", "#D4EFE4", "#3D8A6E"),
        new("butter", "Butter", "#F8EFC4", "#B59A3A"),
        new("blush", "Blush", "#F6D6DC", "#B56A78"),
        new("orchid", "Orchid", "#E4D8F0", "#7A68B0")
    ];

    public static SubcategorySwatch Default => Swatches[0];

    public static SubcategorySwatch? FindByFill(string? fillHex)
    {
        if (string.IsNullOrWhiteSpace(fillHex))
        {
            return null;
        }

        for (var i = 0; i < Swatches.Count; i++)
        {
            if (string.Equals(Swatches[i].FillHex, fillHex, StringComparison.OrdinalIgnoreCase))
            {
                return Swatches[i];
            }
        }

        return null;
    }

    public static string AccentForFill(string fillHex)
    {
        var match = FindByFill(fillHex);
        return match?.AccentHex ?? Default.AccentHex;
    }

    public static bool IsKnownFill(string? fillHex) => FindByFill(fillHex) is not null;
}
