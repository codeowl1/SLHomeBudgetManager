namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategoryOptionViewModel : ViewModelBase
{
    public SubcategoryOptionViewModel(string id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Id { get; }

    public string Name { get; }
}
