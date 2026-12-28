using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class ManagedSubcategoryViewModel : ViewModelBase
{
    private readonly Action<ManagedSubcategoryViewModel, string> _rename;
    private readonly Action<ManagedSubcategoryViewModel, ColourSwatchViewModel> _recolour;
    private string _name;
    private string _fillHex;
    private IBrush _fillBrush;
    private string _itemCountText;
    private bool _canDelete;
    private string _deleteHint;

    public ManagedSubcategoryViewModel(
        BudgetSubcategory subcategory,
        Action<ManagedSubcategoryViewModel, string> rename,
        Action<ManagedSubcategoryViewModel, ColourSwatchViewModel> recolour,
        ICommand deleteCommand)
    {
        Id = subcategory.Id;
        _name = subcategory.Name;
        _fillHex = subcategory.FillHex;
        _fillBrush = Brush.Parse(subcategory.FillHex);
        _itemCountText = FormatItemCount(subcategory.ItemCount);
        _canDelete = subcategory.ItemCount == 0;
        _deleteHint = BuildDeleteHint(subcategory.ItemCount);
        _rename = rename;
        _recolour = recolour;
        DeleteCommand = deleteCommand;
        SelectColourCommand = new RelayCommand(SelectColour);
        Swatches = [];
        RebuildSwatches();
    }

    public string Id { get; }

    public ObservableCollection<ColourSwatchViewModel> Swatches { get; }

    public ICommand SelectColourCommand { get; }

    public ICommand DeleteCommand { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                _rename(this, value);
            }
        }
    }

    public string FillHex
    {
        get => _fillHex;
        private set => SetProperty(ref _fillHex, value);
    }

    public IBrush FillBrush
    {
        get => _fillBrush;
        private set => SetProperty(ref _fillBrush, value);
    }

    public string ItemCountText
    {
        get => _itemCountText;
        private set => SetProperty(ref _itemCountText, value);
    }

    public bool CanDelete
    {
        get => _canDelete;
        private set => SetProperty(ref _canDelete, value);
    }

    public string DeleteHint
    {
        get => _deleteHint;
        private set => SetProperty(ref _deleteHint, value);
    }

    public void Refresh(BudgetSubcategory subcategory)
    {
        if (!string.Equals(_name, subcategory.Name, StringComparison.Ordinal))
        {
            _name = subcategory.Name;
            OnPropertyChanged(nameof(Name));
        }

        ApplyFill(subcategory.FillHex);
        ItemCountText = FormatItemCount(subcategory.ItemCount);
        CanDelete = subcategory.ItemCount == 0;
        DeleteHint = BuildDeleteHint(subcategory.ItemCount);
    }

    public void ApplyFill(string fillHex)
    {
        FillHex = fillHex;
        FillBrush = Brush.Parse(fillHex);
        for (var i = 0; i < Swatches.Count; i++)
        {
            Swatches[i].IsSelected = string.Equals(Swatches[i].FillHex, fillHex, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void RebuildSwatches()
    {
        Swatches.Clear();
        for (var i = 0; i < SubcategoryPalette.Swatches.Count; i++)
        {
            var swatch = new ColourSwatchViewModel(SubcategoryPalette.Swatches[i], SelectColourCommand);
            swatch.IsSelected = string.Equals(swatch.FillHex, FillHex, StringComparison.OrdinalIgnoreCase);
            Swatches.Add(swatch);
        }
    }

    private void SelectColour(object? parameter)
    {
        if (parameter is ColourSwatchViewModel swatch)
        {
            _recolour(this, swatch);
        }
        else if (parameter is string fillHex)
        {
            for (var i = 0; i < Swatches.Count; i++)
            {
                if (string.Equals(Swatches[i].FillHex, fillHex, StringComparison.OrdinalIgnoreCase))
                {
                    _recolour(this, Swatches[i]);
                    return;
                }
            }
        }
    }

    private static string FormatItemCount(int count)
        => count == 1 ? "1 item" : count + " items";

    private static string BuildDeleteHint(int count)
        => count == 0
            ? "Delete subcategory"
            : "This subcategory still has " + FormatItemCount(count) + ". Move or delete them first.";
}
