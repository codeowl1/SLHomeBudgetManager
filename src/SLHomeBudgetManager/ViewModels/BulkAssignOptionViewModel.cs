using System.Windows.Input;
using Avalonia.Media;

namespace SLHomeBudgetManager.ViewModels;

public sealed class BulkAssignOptionViewModel : ViewModelBase
{
    public BulkAssignOptionViewModel(string id, string name, string fillHex, ICommand assignCommand)
    {
        Id = id;
        Name = name;
        FillBrush = Brush.Parse(fillHex);
        AssignCommand = assignCommand;
    }

    public string Id { get; }

    public string Name { get; }

    public IBrush FillBrush { get; }

    public ICommand AssignCommand { get; }
}
