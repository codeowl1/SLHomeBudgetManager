using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class ColourSwatchViewModel : ViewModelBase
{
    private bool _isSelected;

    public ColourSwatchViewModel(SubcategorySwatch swatch, ICommand selectCommand)
    {
        Id = swatch.Id;
        Name = swatch.Name;
        FillHex = swatch.FillHex;
        AccentHex = swatch.AccentHex;
        FillBrush = Brush.Parse(swatch.FillHex);
        SelectCommand = selectCommand;
    }

    public string Id { get; }

    public string Name { get; }

    public string FillHex { get; }

    public string AccentHex { get; }

    public IBrush FillBrush { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
