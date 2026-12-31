using Avalonia.Media;

namespace SLHomeBudgetManager.ViewModels;

public sealed class HeroSecondaryFigureViewModel
{
    public HeroSecondaryFigureViewModel(string label, string amountText, IBrush amountBrush)
    {
        Label = label;
        AmountText = amountText;
        AmountBrush = amountBrush;
    }

    public string Label { get; }

    public string AmountText { get; }

    public IBrush AmountBrush { get; }
}
