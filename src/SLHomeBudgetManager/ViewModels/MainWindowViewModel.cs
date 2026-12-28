using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Updates;

namespace SLHomeBudgetManager.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    public const string DashboardPageId = "dashboard";
    private static readonly IBrush IdleUpdatePanelBorder = Brush.Parse("#24343D");
    private static readonly IBrush AvailableUpdatePanelBorder = Brush.Parse("#3DDC84");

    private readonly BudgetSnapshot _snapshot;
    private readonly BudgetStore? _store;
    private ViewModelBase _currentPage = null!;
    private string _currentPageId = DashboardPageId;
    private BudgetPeriod _selectedPeriod = BudgetPeriod.Weekly;
    private string _selectedPeriodLabel = "Weekly";
    private string _headerSubtitle = "Weekly view";
    private string _headlineIncome = string.Empty;
    private string _headlineOutgoing = string.Empty;
    private string _headlineRemaining = string.Empty;
    private bool _isDashboardVisible;
    private bool _isCategoryVisible;
    private CategoryDetailViewModel? _categoryPage;
    private bool _isUpdateAvailable;
    private string _availableUpdateLabel = string.Empty;
    private IBrush _updatePanelBorderBrush = IdleUpdatePanelBorder;
    private string? _updateReleaseUrl;
    private GitHubRelease? _availableRelease;
    private string _updateStatusText = string.Empty;
    private bool _isCheckingForUpdates;
    private bool _isInstallingUpdate;
    private bool _isReleaseNotesVisible;
    private bool _isStartFreshVisible;
    private bool _isSampleDataVisible;
    private string _releaseNotesTitle = string.Empty;
    private string _releaseNotesMeta = string.Empty;
    private string _releaseNotesBody = ReleaseNotesFormatter.EmptyFallback;

    public MainWindowViewModel()
        : this(LoadDefaultSnapshot(out var store), store, checkForUpdatesOnStartup: true)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot)
        : this(snapshot, store: null, checkForUpdatesOnStartup: true)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot, bool checkForUpdatesOnStartup)
        : this(snapshot, store: null, checkForUpdatesOnStartup)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot, BudgetStore? store, bool checkForUpdatesOnStartup)
    {
        _snapshot = snapshot;
        _store = store;
        NavigateCommand = new RelayCommand(Navigate);
        OpenCategoryCommand = new RelayCommand(OpenCategory);
        OpenSubcategoryCommand = new RelayCommand(OpenSubcategory);
        SelectPeriodCommand = new RelayCommand(SelectPeriod);
        CheckForUpdatesCommand = new RelayCommand(_ => _ = CheckForUpdatesAsync(manual: true), _ => !_isCheckingForUpdates && !_isInstallingUpdate);
        OpenReleaseCommand = new RelayCommand(OpenRelease, _ => !string.IsNullOrWhiteSpace(_updateReleaseUrl) && !_isInstallingUpdate);
        DownloadAndInstallCommand = new RelayCommand(_ => _ = DownloadAndInstallAsync(), _ => _isUpdateAvailable && !_isInstallingUpdate);
        OpenReleaseNotesCommand = new RelayCommand(OpenReleaseNotes, _ => _isUpdateAvailable && !_isInstallingUpdate);
        CloseReleaseNotesCommand = new RelayCommand(CloseReleaseNotes);
        DismissUpdateCommand = new RelayCommand(DismissUpdate, _ => !_isInstallingUpdate);
        OpenStartFreshCommand = new RelayCommand(OpenStartFresh, _ => _snapshot.IsSampleData);
        CloseStartFreshCommand = new RelayCommand(CloseStartFresh);
        DismissSampleDataCommand = new RelayCommand(DismissSampleData, _ => _snapshot.IsSampleData);
        ZeroAllAmountsCommand = new RelayCommand(ZeroAllAmounts);
        ClearAllItemsCommand = new RelayCommand(ClearAllItems);

        NavItems =
        [
            new NavItemViewModel(DashboardPageId, "Dashboard", "#E8EEF2", NavigateCommand),
            new NavItemViewModel(SampleBudget.IncomeId, "Income", "#3DDC84", NavigateCommand),
            new NavItemViewModel(SampleBudget.LivingExpensesId, "Living Expenses", "#E07A5F", NavigateCommand),
            new NavItemViewModel(SampleBudget.DebtId, "Debt", "#E06A6A", NavigateCommand),
            new NavItemViewModel(SampleBudget.SavingsId, "Savings", "#8FCB74", NavigateCommand),
            new NavItemViewModel(SampleBudget.CharityId, "Charity", "#B3A4DC", NavigateCommand),
            new NavItemViewModel(SampleBudget.EntertainmentId, "Entertainment", "#7FB8C2", NavigateCommand)
        ];

        PeriodOptions =
        [
            new PeriodOptionViewModel(BudgetPeriod.Weekly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Fortnightly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Monthly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Yearly, SelectPeriodCommand)
        ];

        Dashboard = new DashboardViewModel(snapshot, OpenCategoryCommand, OpenSubcategoryCommand);
        _isSampleDataVisible = snapshot.IsSampleData;
        ApplyPeriodSelection();
        ShowDashboard();

        if (checkForUpdatesOnStartup)
        {
            Dispatcher.UIThread.Post(() => _ = CheckForUpdatesAsync(manual: false), DispatcherPriority.Background);
        }
    }

    public string AppTitle { get; } = "SL Home Budget";

    public string HouseholdLabel { get; } = "Household budget";

    public string AppVersionDisplay { get; } = "Installed: " + AppVersion.Display;

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public ObservableCollection<PeriodOptionViewModel> PeriodOptions { get; }

    public DashboardViewModel Dashboard { get; }

    public ICommand NavigateCommand { get; }

    public ICommand OpenCategoryCommand { get; }

    public ICommand OpenSubcategoryCommand { get; }

    public ICommand SelectPeriodCommand { get; }

    public ICommand CheckForUpdatesCommand { get; }

    public ICommand OpenReleaseCommand { get; }

    public ICommand DownloadAndInstallCommand { get; }

    public ICommand OpenReleaseNotesCommand { get; }

    public ICommand CloseReleaseNotesCommand { get; }

    public ICommand DismissUpdateCommand { get; }

    public ICommand OpenStartFreshCommand { get; }

    public ICommand CloseStartFreshCommand { get; }

    public ICommand DismissSampleDataCommand { get; }

    public ICommand ZeroAllAmountsCommand { get; }

    public ICommand ClearAllItemsCommand { get; }

    public ViewModelBase CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public string CurrentPageId
    {
        get => _currentPageId;
        private set => SetProperty(ref _currentPageId, value);
    }

    public BudgetPeriod SelectedPeriod
    {
        get => _selectedPeriod;
        private set => SetProperty(ref _selectedPeriod, value);
    }

    public string SelectedPeriodLabel
    {
        get => _selectedPeriodLabel;
        private set => SetProperty(ref _selectedPeriodLabel, value);
    }

    public string HeaderSubtitle
    {
        get => _headerSubtitle;
        private set => SetProperty(ref _headerSubtitle, value);
    }

    public string HeadlineIncome
    {
        get => _headlineIncome;
        private set => SetProperty(ref _headlineIncome, value);
    }

    public string HeadlineOutgoing
    {
        get => _headlineOutgoing;
        private set => SetProperty(ref _headlineOutgoing, value);
    }

    public string HeadlineRemaining
    {
        get => _headlineRemaining;
        private set => SetProperty(ref _headlineRemaining, value);
    }

    public bool IsDashboardVisible
    {
        get => _isDashboardVisible;
        private set
        {
            if (SetProperty(ref _isDashboardVisible, value))
            {
                OnPropertyChanged(nameof(IsPeriodSwitcherVisible));
                UpdateHeaderSubtitle();
            }
        }
    }

    public bool IsPeriodSwitcherVisible => IsDashboardVisible;

    public bool IsCategoryVisible
    {
        get => _isCategoryVisible;
        private set => SetProperty(ref _isCategoryVisible, value);
    }

    public CategoryDetailViewModel? CategoryPage
    {
        get => _categoryPage;
        private set => SetProperty(ref _categoryPage, value);
    }

    public bool IsUpdateAvailable
    {
        get => _isUpdateAvailable;
        private set
        {
            if (SetProperty(ref _isUpdateAvailable, value))
            {
                UpdatePanelBorderBrush = value ? AvailableUpdatePanelBorder : IdleUpdatePanelBorder;
                RaiseUpdateCommands();
            }
        }
    }

    public string AvailableUpdateLabel
    {
        get => _availableUpdateLabel;
        private set => SetProperty(ref _availableUpdateLabel, value);
    }

    public IBrush UpdatePanelBorderBrush
    {
        get => _updatePanelBorderBrush;
        private set => SetProperty(ref _updatePanelBorderBrush, value);
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set
        {
            if (SetProperty(ref _updateStatusText, value))
            {
                OnPropertyChanged(nameof(HasUpdateStatusText));
            }
        }
    }

    public bool HasUpdateStatusText => !string.IsNullOrWhiteSpace(_updateStatusText);

    public bool IsCheckingForUpdates
    {
        get => _isCheckingForUpdates;
        private set
        {
            if (SetProperty(ref _isCheckingForUpdates, value))
            {
                RaiseCommand(CheckForUpdatesCommand);
            }
        }
    }

    public bool IsInstallingUpdate
    {
        get => _isInstallingUpdate;
        private set
        {
            if (SetProperty(ref _isInstallingUpdate, value))
            {
                RaiseUpdateCommands();
            }
        }
    }

    public bool IsReleaseNotesVisible
    {
        get => _isReleaseNotesVisible;
        private set => SetProperty(ref _isReleaseNotesVisible, value);
    }

    public bool IsStartFreshVisible
    {
        get => _isStartFreshVisible;
        private set => SetProperty(ref _isStartFreshVisible, value);
    }

    public bool IsSampleDataVisible
    {
        get => _isSampleDataVisible;
        private set => SetProperty(ref _isSampleDataVisible, value);
    }

    public string ReleaseNotesTitle
    {
        get => _releaseNotesTitle;
        private set => SetProperty(ref _releaseNotesTitle, value);
    }

    public string ReleaseNotesMeta
    {
        get => _releaseNotesMeta;
        private set
        {
            if (SetProperty(ref _releaseNotesMeta, value))
            {
                OnPropertyChanged(nameof(HasReleaseNotesMeta));
            }
        }
    }

    public bool HasReleaseNotesMeta => !string.IsNullOrWhiteSpace(_releaseNotesMeta);

    public string ReleaseNotesBody
    {
        get => _releaseNotesBody;
        private set => SetProperty(ref _releaseNotesBody, value);
    }

    public void ShowPage(string pageId, string? focusSubcategoryId = null)
    {
        if (string.Equals(pageId, DashboardPageId, StringComparison.Ordinal))
        {
            ShowDashboard();
            return;
        }

        var category = _snapshot.FindCategory(pageId);
        if (category is null)
        {
            ShowDashboard();
            return;
        }

        CategoryPage = new CategoryDetailViewModel(category, ShowDashboard, OnBudgetChanged, focusSubcategoryId);
        CurrentPage = CategoryPage;
        CurrentPageId = pageId;
        IsDashboardVisible = false;
        IsCategoryVisible = true;
        UpdateNavSelection();
        UpdateHeaderSubtitle();
    }

    internal void ShowPreviewUpdate(GitHubRelease release, string latestDisplay)
    {
        ApplyAvailableUpdate(release, latestDisplay);
    }

    internal void ShowPreviewChecking()
    {
        IsCheckingForUpdates = true;
        UpdateStatusText = "Checking…";
    }

    internal void ShowPreviewDownloading()
    {
        IsInstallingUpdate = true;
        UpdateStatusText = "Downloading…";
    }

    private static BudgetSnapshot LoadDefaultSnapshot(out BudgetStore store)
    {
        store = BudgetStore.CreateDefault();
        return store.LoadOrSeed();
    }

    private void OnBudgetChanged()
    {
        _snapshot.Recalculate();
        Dashboard.Refresh();
        ApplyPeriodSelection();
        RefreshSampleDataState();
        _store?.Save(_snapshot);
        CategoryPage?.Refresh();
    }

    private void OpenStartFresh(object? parameter)
    {
        if (!_snapshot.IsSampleData)
        {
            return;
        }

        IsStartFreshVisible = true;
    }

    private void CloseStartFresh(object? parameter)
    {
        IsStartFreshVisible = false;
    }

    private void DismissSampleData(object? parameter)
    {
        _snapshot.DismissSampleData();
        IsStartFreshVisible = false;
        RefreshSampleDataState();
        _store?.Save(_snapshot);
    }

    private void ZeroAllAmounts(object? parameter)
    {
        _snapshot.ZeroAllAmounts();
        FinishStartFresh();
    }

    private void ClearAllItems(object? parameter)
    {
        _snapshot.ClearAllItems();
        FinishStartFresh();
    }

    private void FinishStartFresh()
    {
        IsStartFreshVisible = false;
        RefreshSampleDataState();
        Dashboard.Refresh();
        ApplyPeriodSelection();
        _store?.Save(_snapshot);
        CategoryPage?.Refresh();
    }

    private void RefreshSampleDataState()
    {
        IsSampleDataVisible = _snapshot.IsSampleData;
        RaiseCommand(OpenStartFreshCommand);
        RaiseCommand(DismissSampleDataCommand);
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (IsCheckingForUpdates || IsInstallingUpdate)
        {
            return;
        }

        IsCheckingForUpdates = true;
        UpdateStatusText = "Checking…";

        try
        {
            using var checker = new UpdateChecker();
            var result = await checker.CheckAsync().ConfigureAwait(true);
            ApplyUpdateResult(result, manual);
        }
        catch (Exception)
        {
            if (manual)
            {
                UpdateStatusText = "Could not check for updates";
            }
            else
            {
                UpdateStatusText = string.Empty;
            }
        }
        finally
        {
            IsCheckingForUpdates = false;
        }
    }

    private void ApplyUpdateResult(UpdateCheckResult result, bool manual)
    {
        if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Release is not null)
        {
            ApplyAvailableUpdate(result.Release, result.LatestDisplay);
            return;
        }

        if (!manual)
        {
            UpdateStatusText = string.Empty;
            return;
        }

        if (result.Status == UpdateCheckStatus.UpToDate)
        {
            UpdateStatusText = "Up to date";
            return;
        }

        UpdateStatusText = "Could not check for updates";
    }

    private async Task DownloadAndInstallAsync()
    {
        if (IsInstallingUpdate || _availableRelease is null)
        {
            return;
        }

        IsInstallingUpdate = true;
        IsReleaseNotesVisible = false;
        UpdateStatusText = "Downloading…";

        try
        {
            using var installer = new UpdateInstaller();
            var progress = new Progress<string>(text => UpdateStatusText = text);
            var result = await installer.InstallAsync(_availableRelease, progress, flushPendingState: FlushPendingState).ConfigureAwait(true);
            UpdateStatusText = result.Message;
            if (result.Status == UpdateInstallStatus.FallbackToReleasePage)
            {
                BrowserLauncher.Open(_updateReleaseUrl);
            }
        }
        catch (Exception)
        {
            UpdateStatusText = "Could not download or verify the installer.";
        }
        finally
        {
            IsInstallingUpdate = false;
        }
    }

    private void FlushPendingState()
    {
        _snapshot.Recalculate();
        _store?.Save(_snapshot);
    }

    private void ApplyAvailableUpdate(GitHubRelease release, string? latestDisplay)
    {
        _availableRelease = release;
        _updateReleaseUrl = release.HtmlUrl;
        AvailableUpdateLabel = (latestDisplay ?? "A newer release") + " available";
        ReleaseNotesTitle = string.IsNullOrWhiteSpace(release.Name)
            ? AvailableUpdateLabel
            : release.Name.Trim();
        ReleaseNotesMeta = ReleaseNotesFormatter.FormatPublishedAt(release.PublishedAt);
        ReleaseNotesBody = ReleaseNotesFormatter.ToDisplayText(release.Body);
        UpdateStatusText = string.Empty;
        IsUpdateAvailable = true;
        RaiseUpdateCommands();
    }

    private void OpenRelease(object? parameter)
    {
        BrowserLauncher.Open(_updateReleaseUrl);
    }

    private void OpenReleaseNotes(object? parameter)
    {
        if (!_isUpdateAvailable)
        {
            return;
        }

        IsReleaseNotesVisible = true;
    }

    private void CloseReleaseNotes(object? parameter)
    {
        IsReleaseNotesVisible = false;
    }

    private void DismissUpdate(object? parameter)
    {
        IsReleaseNotesVisible = false;
        IsUpdateAvailable = false;
        AvailableUpdateLabel = string.Empty;
        UpdateStatusText = string.Empty;
        _availableRelease = null;
        _updateReleaseUrl = null;
        RaiseUpdateCommands();
    }

    private void RaiseUpdateCommands()
    {
        RaiseCommand(CheckForUpdatesCommand);
        RaiseCommand(OpenReleaseCommand);
        RaiseCommand(DownloadAndInstallCommand);
        RaiseCommand(OpenReleaseNotesCommand);
        RaiseCommand(DismissUpdateCommand);
    }

    private void OpenCategory(object? parameter)
    {
        if (parameter is string categoryId && !string.IsNullOrWhiteSpace(categoryId))
        {
            ShowPage(categoryId);
        }
    }

    private void OpenSubcategory(object? parameter)
    {
        ShowPage(SampleBudget.LivingExpensesId, parameter as string);
    }

    private void Navigate(object? parameter)
    {
        if (parameter is string pageId && !string.IsNullOrWhiteSpace(pageId))
        {
            ShowPage(pageId);
        }
    }

    private void SelectPeriod(object? parameter)
    {
        if (parameter is string periodName
            && Enum.TryParse<BudgetPeriod>(periodName, ignoreCase: true, out var period))
        {
            SelectedPeriod = period;
            ApplyPeriodSelection();
        }
    }

    private void ShowDashboard()
    {
        CurrentPage = Dashboard;
        CurrentPageId = DashboardPageId;
        CategoryPage = null;
        IsDashboardVisible = true;
        IsCategoryVisible = false;
        UpdateNavSelection();
        UpdateHeaderSubtitle();
    }

    private void ApplyPeriodSelection()
    {
        SelectedPeriodLabel = MoneyMath.FormatPeriod(SelectedPeriod);
        HeadlineIncome = Dashboard.Income.AmountFor(SelectedPeriod);
        HeadlineOutgoing = Dashboard.Outgoing.AmountFor(SelectedPeriod);
        HeadlineRemaining = Dashboard.Remaining.AmountFor(SelectedPeriod);
        Dashboard.ApplyPeriod(SelectedPeriod);

        for (var i = 0; i < PeriodOptions.Count; i++)
        {
            PeriodOptions[i].IsSelected = PeriodOptions[i].Period == SelectedPeriod;
        }

        UpdateHeaderSubtitle();
    }

    private void UpdateHeaderSubtitle()
    {
        if (IsDashboardVisible)
        {
            HeaderSubtitle = SelectedPeriodLabel + " view";
            return;
        }

        HeaderSubtitle = CategoryPage?.Title ?? "Category detail";
    }

    private void UpdateNavSelection()
    {
        for (var i = 0; i < NavItems.Count; i++)
        {
            NavItems[i].IsSelected = string.Equals(NavItems[i].Id, CurrentPageId, StringComparison.Ordinal);
        }
    }

    private static void RaiseCommand(ICommand command)
    {
        if (command is RelayCommand relay)
        {
            relay.RaiseCanExecuteChanged();
        }
    }
}
