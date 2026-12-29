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
    public const string HistoryPageId = "history";
    private static readonly IBrush IdleUpdatePanelBorder = Brush.Parse("#24343D");
    private static readonly IBrush AvailableUpdatePanelBorder = Brush.Parse("#3DDC84");

    private BudgetArchive _archive;
    private BudgetSnapshot _snapshot;
    private readonly BudgetStore? _store;
    private readonly AppSettingsStore? _settingsStore;
    private bool _hideBulkAssignHint;
    private BudgetArchive? _pendingBackup;
    private ViewModelBase _currentPage = null!;
    private string _currentPageId = DashboardPageId;
    private BudgetPeriod _selectedPeriod = BudgetPeriod.Weekly;
    private bool _isCategoryVisible;
    private bool _isHistoryVisible;
    private CategoryDetailViewModel? _categoryPage;
    private HistoryViewModel? _historyPage;
    private bool _isNewYearVisible;
    private bool _isDeleteYearVisible;
    private bool _copyCurrentYear = true;
    private string _newYearText = string.Empty;
    private string _newYearError = string.Empty;
    private string _deleteYearConfirmText = string.Empty;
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
    private bool _isBackupBusy;
    private bool _isRestoreConfirmVisible;
    private bool _backupStatusIsError;
    private string _backupStatusText = string.Empty;
    private string _restoreConfirmMessage = string.Empty;
    private string _releaseNotesTitle = string.Empty;
    private string _releaseNotesMeta = string.Empty;
    private string _releaseNotesBody = ReleaseNotesFormatter.EmptyFallback;
    private bool _isUnsavedChangesVisible;
    private string _unsavedChangesMessage = string.Empty;
    private Action? _pendingUnsavedLeave;
    private bool _bypassUnsavedGuard;
    private bool _windowCloseRequested;

    public MainWindowViewModel()
        : this(LoadDefaultArchive(out var store), store, checkForUpdatesOnStartup: true)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot)
        : this(BudgetArchive.FromSingleYear(snapshot, BudgetArchive.CurrentCalendarYear), store: null, checkForUpdatesOnStartup: true)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot, bool checkForUpdatesOnStartup)
        : this(BudgetArchive.FromSingleYear(snapshot, BudgetArchive.CurrentCalendarYear), store: null, checkForUpdatesOnStartup)
    {
    }

    public MainWindowViewModel(BudgetArchive archive, bool checkForUpdatesOnStartup)
        : this(archive, store: null, checkForUpdatesOnStartup)
    {
    }

    public MainWindowViewModel(BudgetSnapshot snapshot, BudgetStore? store, bool checkForUpdatesOnStartup)
        : this(BudgetArchive.FromSingleYear(snapshot, BudgetArchive.CurrentCalendarYear), store, checkForUpdatesOnStartup)
    {
    }

    public MainWindowViewModel(BudgetArchive archive, BudgetStore? store, bool checkForUpdatesOnStartup)
    {
        _archive = archive;
        _snapshot = archive.ActiveSnapshot;
        _store = store;
        _settingsStore = store is null ? null : AppSettingsStore.ForBudgetFile(store.FilePath);
        _hideBulkAssignHint = _settingsStore?.LoadHideBulkAssignHint() == true;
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
        SelectYearCommand = new RelayCommand(SelectYear);
        OpenNewYearCommand = new RelayCommand(OpenNewYear);
        CloseNewYearCommand = new RelayCommand(CloseNewYear);
        ConfirmNewYearCommand = new RelayCommand(ConfirmNewYear);
        ChooseCopyYearCommand = new RelayCommand(_ => CopyCurrentYear = true);
        ChooseBlankYearCommand = new RelayCommand(_ => CopyCurrentYear = false);
        OpenDeleteYearCommand = new RelayCommand(OpenDeleteYear, _ => _archive.CanDeleteYear);
        CloseDeleteYearCommand = new RelayCommand(CloseDeleteYear);
        ConfirmDeleteYearCommand = new RelayCommand(ConfirmDeleteYear, _ => _archive.CanDeleteYear);
        ExportBackupCommand = new RelayCommand(_ => RequestExportBackup(), _ => !_isBackupBusy && !_isRestoreConfirmVisible);
        LoadBackupCommand = new RelayCommand(_ => RequestLoadBackup(), _ => !_isBackupBusy && !_isRestoreConfirmVisible);
        CancelLoadBackupCommand = new RelayCommand(CancelLoadBackup);
        ConfirmLoadBackupCommand = new RelayCommand(ConfirmLoadBackup, _ => _pendingBackup is not null);
        ConfirmItemDeleteCommand = new RelayCommand(_ => CategoryPage?.ConfirmDeleteCommand.Execute(null));
        CancelItemDeleteCommand = new RelayCommand(_ => CategoryPage?.CancelDeleteCommand.Execute(null));
        ConfirmSubcategoryDeleteCommand = new RelayCommand(_ => CategoryPage?.Manager.ConfirmDeleteCommand.Execute(null));
        CancelSubcategoryDeleteCommand = new RelayCommand(_ => CategoryPage?.Manager.CancelDeleteCommand.Execute(null));
        KeepEditingCommand = new RelayCommand(KeepEditingUnsavedChanges);
        DiscardUnsavedChangesCommand = new RelayCommand(DiscardUnsavedChanges);
        DontShowBulkAssignHintAgainCommand = new RelayCommand(_ => CategoryPage?.HideBulkAssignHintForever());

        NavItems =
        [
            new NavItemViewModel(DashboardPageId, "Dashboard", "#E8EEF2", NavigateCommand, showDividerAfter: true),
            new NavItemViewModel(SampleBudget.IncomeId, "Income", "#3DDC84", NavigateCommand),
            new NavItemViewModel(SampleBudget.LivingExpensesId, "Living Expenses", "#E07A5F", NavigateCommand),
            new NavItemViewModel(SampleBudget.DebtId, "Debt", "#E06A6A", NavigateCommand),
            new NavItemViewModel(SampleBudget.SavingsId, "Savings", "#8FCB74", NavigateCommand),
            new NavItemViewModel(SampleBudget.CharityId, "Charity", "#B3A4DC", NavigateCommand),
            new NavItemViewModel(SampleBudget.EntertainmentId, "Entertainment", "#7FB8C2", NavigateCommand),
            new NavItemViewModel(HistoryPageId, "History", "#F0C36A", NavigateCommand, showDividerBefore: true)
        ];

        YearOptions = [];

        PeriodOptions =
        [
            new PeriodOptionViewModel(BudgetPeriod.Weekly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Fortnightly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Monthly, SelectPeriodCommand),
            new PeriodOptionViewModel(BudgetPeriod.Yearly, SelectPeriodCommand)
        ];

        Dashboard = new DashboardViewModel(_snapshot, OpenCategoryCommand, OpenSubcategoryCommand, PeriodOptions);
        HistoryPage = new HistoryViewModel(_archive, OpenNewYearFromHistory);
        _isSampleDataVisible = _snapshot.IsSampleData;
        RefreshYearOptions();
        ApplyPeriodSelection();
        ShowDashboard();

        if (checkForUpdatesOnStartup)
        {
            Dispatcher.UIThread.Post(() => _ = CheckForUpdatesAsync(manual: false), DispatcherPriority.Background);
        }
    }

    public string AppVersionDisplay { get; } = "Installed: " + AppVersion.Display;

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public ObservableCollection<PeriodOptionViewModel> PeriodOptions { get; }

    public DashboardViewModel Dashboard { get; private set; }

    public ObservableCollection<YearOptionViewModel> YearOptions { get; }

    public HistoryViewModel HistoryPage
    {
        get => _historyPage!;
        private set => SetProperty(ref _historyPage, value);
    }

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

    public ICommand SelectYearCommand { get; }

    public ICommand OpenNewYearCommand { get; }

    public ICommand CloseNewYearCommand { get; }

    public ICommand ConfirmNewYearCommand { get; }

    public ICommand ChooseCopyYearCommand { get; }

    public ICommand ChooseBlankYearCommand { get; }

    public ICommand OpenDeleteYearCommand { get; }

    public ICommand CloseDeleteYearCommand { get; }

    public ICommand ConfirmDeleteYearCommand { get; }

    public ICommand ExportBackupCommand { get; }

    public ICommand LoadBackupCommand { get; }

    public ICommand CancelLoadBackupCommand { get; }

    public ICommand ConfirmLoadBackupCommand { get; }

    public ICommand ConfirmItemDeleteCommand { get; }

    public ICommand CancelItemDeleteCommand { get; }

    public ICommand ConfirmSubcategoryDeleteCommand { get; }

    public ICommand CancelSubcategoryDeleteCommand { get; }

    public ICommand KeepEditingCommand { get; }

    public ICommand DiscardUnsavedChangesCommand { get; }

    internal event EventHandler? ExportBackupRequested;

    internal event EventHandler? LoadBackupRequested;

    internal event EventHandler? CloseWindowRequested;

    internal BudgetSnapshot Snapshot => _snapshot;

    internal BudgetArchive Archive => _archive;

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

    public bool IsHistoryVisible
    {
        get => _isHistoryVisible;
        private set => SetProperty(ref _isHistoryVisible, value);
    }

    public string ActiveYearLabel => _archive.ActiveYear.ToString();

    public bool CanDeleteActiveYear => _archive.CanDeleteYear;

    public bool IsNewYearVisible
    {
        get => _isNewYearVisible;
        private set => SetProperty(ref _isNewYearVisible, value);
    }

    public bool IsDeleteYearVisible
    {
        get => _isDeleteYearVisible;
        private set => SetProperty(ref _isDeleteYearVisible, value);
    }

    public bool CopyCurrentYear
    {
        get => _copyCurrentYear;
        private set
        {
            if (SetProperty(ref _copyCurrentYear, value))
            {
                OnPropertyChanged(nameof(StartBlankYear));
                OnPropertyChanged(nameof(CopyYearOptionLabel));
            }
        }
    }

    public bool StartBlankYear => !CopyCurrentYear;

    public string CopyYearOptionLabel => "Copy items & categories from " + _archive.ActiveYear;

    public string NewYearText
    {
        get => _newYearText;
        set => SetProperty(ref _newYearText, value);
    }

    public string NewYearError
    {
        get => _newYearError;
        private set
        {
            if (SetProperty(ref _newYearError, value))
            {
                OnPropertyChanged(nameof(HasNewYearError));
            }
        }
    }

    public bool HasNewYearError => !string.IsNullOrWhiteSpace(_newYearError);

    public string DeleteYearConfirmText
    {
        get => _deleteYearConfirmText;
        private set => SetProperty(ref _deleteYearConfirmText, value);
    }

    public bool IsCategoryVisible
    {
        get => _isCategoryVisible;
        private set => SetProperty(ref _isCategoryVisible, value);
    }

    public CategoryDetailViewModel? CategoryPage
    {
        get => _categoryPage;
        private set
        {
            if (ReferenceEquals(_categoryPage, value))
            {
                return;
            }

            DetachCategoryPage(_categoryPage);
            if (SetProperty(ref _categoryPage, value))
            {
                AttachCategoryPage(_categoryPage);
                RaiseDeleteConfirmState();
                OnPropertyChanged(nameof(IsBulkAssignHintVisible));
            }
        }
    }

    public bool IsItemDeleteConfirmVisible => CategoryPage?.IsDeleteConfirmVisible == true;

    public string ItemDeleteConfirmText => CategoryPage?.DeleteConfirmText ?? string.Empty;

    public bool IsSubcategoryDeleteConfirmVisible => CategoryPage?.Manager.IsDeleteConfirmVisible == true;

    public string SubcategoryDeleteConfirmText => CategoryPage?.Manager.DeleteConfirmText ?? string.Empty;

    public bool IsBulkAssignHintVisible => CategoryPage?.IsBulkAssignHintVisible == true;

    public ICommand DontShowBulkAssignHintAgainCommand { get; }

    public bool HasUnsavedChanges => CategoryPage?.HasUnsavedChanges == true;

    public bool IsUnsavedChangesVisible
    {
        get => _isUnsavedChangesVisible;
        private set => SetProperty(ref _isUnsavedChangesVisible, value);
    }

    public string UnsavedChangesMessage
    {
        get => _unsavedChangesMessage;
        private set => SetProperty(ref _unsavedChangesMessage, value);
    }

    internal bool WindowCloseRequested => _windowCloseRequested;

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

    public bool IsBackupBusy
    {
        get => _isBackupBusy;
        private set
        {
            if (SetProperty(ref _isBackupBusy, value))
            {
                RaiseBackupCommands();
            }
        }
    }

    public bool IsRestoreConfirmVisible
    {
        get => _isRestoreConfirmVisible;
        private set
        {
            if (SetProperty(ref _isRestoreConfirmVisible, value))
            {
                RaiseBackupCommands();
            }
        }
    }

    public string BackupStatusText
    {
        get => _backupStatusText;
        private set
        {
            if (SetProperty(ref _backupStatusText, value))
            {
                OnPropertyChanged(nameof(HasBackupStatusText));
                OnPropertyChanged(nameof(HasBackupSuccessText));
            }
        }
    }

    public bool HasBackupStatusText => !string.IsNullOrWhiteSpace(_backupStatusText);

    public bool HasBackupSuccessText => HasBackupStatusText && !_backupStatusIsError;

    public bool BackupStatusIsError
    {
        get => _backupStatusIsError;
        private set
        {
            if (SetProperty(ref _backupStatusIsError, value))
            {
                OnPropertyChanged(nameof(HasBackupSuccessText));
            }
        }
    }

    public string RestoreConfirmMessage
    {
        get => _restoreConfirmMessage;
        private set => SetProperty(ref _restoreConfirmMessage, value);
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
        if (!TryLeaveUnsavedChanges(() => ShowPage(pageId, focusSubcategoryId)))
        {
            return;
        }

        if (string.Equals(pageId, DashboardPageId, StringComparison.Ordinal))
        {
            ShowDashboard();
            return;
        }

        if (string.Equals(pageId, HistoryPageId, StringComparison.Ordinal))
        {
            ShowHistory();
            return;
        }

        var category = _snapshot.FindCategory(pageId);
        if (category is null)
        {
            ShowDashboard();
            return;
        }

        CategoryPage = new CategoryDetailViewModel(
            category,
            ShowDashboard,
            OnBudgetChanged,
            focusSubcategoryId,
            TryLeaveUnsavedChanges,
            ShouldShowBulkAssignHint,
            PersistHideBulkAssignHint);
        CurrentPage = CategoryPage;
        CurrentPageId = pageId;
        IsCategoryVisible = true;
        IsHistoryVisible = false;
        UpdateNavSelection();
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

    internal void ShowPreviewRestoreConfirm(string fileName, int yearCount, int itemCount)
    {
        _pendingBackup = _archive;
        RestoreConfirmMessage = BuildRestoreConfirmMessage(fileName, yearCount, itemCount);
        IsRestoreConfirmVisible = true;
        RaiseCommand(ConfirmLoadBackupCommand);
    }

    internal string CreateBackupJson() => BudgetBackup.Serialize(_archive);

    internal bool ExportBackupToPath(string filePath)
    {
        try
        {
            BudgetBackup.WriteFile(filePath, _archive);
            ReportBackupSaved(Path.GetFileName(filePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportBackupError("Could not save the backup file.");
            return false;
        }
    }

    internal void ReportBackupSaved(string fileName)
    {
        BackupStatusIsError = false;
        BackupStatusText = "Saved " + fileName;
    }

    internal void ReportBackupError(string message)
    {
        BackupStatusIsError = true;
        BackupStatusText = string.IsNullOrWhiteSpace(message)
            ? "Could not complete the backup action."
            : message;
    }

    internal void BeginBackupOperation() => IsBackupBusy = true;

    internal void EndBackupOperation() => IsBackupBusy = false;

    internal bool TryPrepareBackupRestore(string filePath, out string error)
    {
        error = string.Empty;
        if (!BudgetBackup.TryReadFile(filePath, out var archive, out error) || archive is null)
        {
            ReportBackupError(error);
            return false;
        }

        PrepareBackupRestore(archive, Path.GetFileName(filePath));
        return true;
    }

    internal bool TryPrepareBackupRestoreFromJson(string json, string fileName, out string error)
    {
        error = string.Empty;
        if (!BudgetBackup.TryParse(json, out var archive, out error) || archive is null)
        {
            ReportBackupError(error);
            return false;
        }

        PrepareBackupRestore(archive, fileName);
        return true;
    }

    private static BudgetArchive LoadDefaultArchive(out BudgetStore store)
    {
        store = BudgetStore.CreateDefault();
        return store.LoadOrSeed();
    }

    private bool ShouldShowBulkAssignHint() => !_hideBulkAssignHint;

    private void PersistHideBulkAssignHint()
    {
        _hideBulkAssignHint = true;
        _settingsStore?.SaveHideBulkAssignHint(true);
    }

    private void OnBudgetChanged()
    {
        _snapshot.Recalculate();
        Dashboard.Refresh();
        HistoryPage.Refresh();
        ApplyPeriodSelection();
        RefreshSampleDataState();
        SaveArchive();
        CategoryPage?.Refresh();
    }

    private void SaveArchive() => _store?.Save(_archive);

    private void OpenStartFresh(object? parameter)
    {
        if (!_snapshot.IsSampleData)
        {
            return;
        }

        if (!TryLeaveUnsavedChanges(() => OpenStartFresh(parameter)))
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
        SaveArchive();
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
        HistoryPage.Refresh();
        ApplyPeriodSelection();
        SaveArchive();
        CategoryPage?.Refresh();
    }

    private void RefreshSampleDataState()
    {
        IsSampleDataVisible = _snapshot.IsSampleData;
        RaiseCommand(OpenStartFreshCommand);
        RaiseCommand(DismissSampleDataCommand);
    }

    private void RequestExportBackup()
    {
        if (IsBackupBusy || IsRestoreConfirmVisible)
        {
            return;
        }

        if (!TryLeaveUnsavedChanges(() => RequestExportBackup()))
        {
            return;
        }

        ExportBackupRequested?.Invoke(this, EventArgs.Empty);
    }

    private void RequestLoadBackup()
    {
        if (IsBackupBusy || IsRestoreConfirmVisible)
        {
            return;
        }

        if (!TryLeaveUnsavedChanges(() => RequestLoadBackup()))
        {
            return;
        }

        LoadBackupRequested?.Invoke(this, EventArgs.Empty);
    }

    private void PrepareBackupRestore(BudgetArchive archive, string fileName)
    {
        _pendingBackup = archive;
        RestoreConfirmMessage = BuildRestoreConfirmMessage(
            fileName,
            archive.YearCount,
            BudgetBackup.CountItems(archive));
        BackupStatusText = string.Empty;
        BackupStatusIsError = false;
        IsRestoreConfirmVisible = true;
        RaiseCommand(ConfirmLoadBackupCommand);
    }

    private void CancelLoadBackup(object? parameter)
    {
        _pendingBackup = null;
        RestoreConfirmMessage = string.Empty;
        IsRestoreConfirmVisible = false;
        RaiseCommand(ConfirmLoadBackupCommand);
    }

    private void ConfirmLoadBackup(object? parameter)
    {
        if (_pendingBackup is null)
        {
            return;
        }

        var restored = _pendingBackup;
        var summary = BudgetBackup.FormatYearItemSummary(restored.YearCount, BudgetBackup.CountItems(restored));
        _pendingBackup = null;
        RestoreConfirmMessage = string.Empty;
        IsRestoreConfirmVisible = false;
        ReplaceArchive(restored);
        BackupStatusIsError = false;
        BackupStatusText = "Restored " + summary;
        RaiseCommand(ConfirmLoadBackupCommand);
    }

    private void ReplaceArchive(BudgetArchive restored)
    {
        _archive = restored;
        _snapshot = restored.ActiveSnapshot;
        Dashboard = new DashboardViewModel(_snapshot, OpenCategoryCommand, OpenSubcategoryCommand, PeriodOptions);
        OnPropertyChanged(nameof(Dashboard));
        HistoryPage = new HistoryViewModel(_archive, OpenNewYearFromHistory);
        RefreshYearOptions();
        OnPropertyChanged(nameof(ActiveYearLabel));
        OnPropertyChanged(nameof(CanDeleteActiveYear));
        OnPropertyChanged(nameof(CopyYearOptionLabel));
        RaiseCommand(OpenDeleteYearCommand);
        RaiseCommand(ConfirmDeleteYearCommand);

        var pageId = _currentPageId;
        var focusSubcategoryId = _categoryPage?.FocusSubcategoryId;
        if (string.Equals(pageId, DashboardPageId, StringComparison.Ordinal))
        {
            ShowDashboard();
        }
        else
        {
            ShowPage(pageId, focusSubcategoryId);
        }

        ApplyPeriodSelection();
        RefreshSampleDataState();
        SaveArchive();
    }

    private static string BuildRestoreConfirmMessage(string fileName, int yearCount, int itemCount)
        => "Load backup from " + fileName + "? This will replace your current budget with "
            + BudgetBackup.FormatYearItemSummary(yearCount, itemCount) + ".";


    private void RaiseBackupCommands()
    {
        RaiseCommand(ExportBackupCommand);
        RaiseCommand(LoadBackupCommand);
        RaiseCommand(ConfirmLoadBackupCommand);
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

        if (!TryLeaveUnsavedChanges(() => _ = DownloadAndInstallAsync()))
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
        SaveArchive();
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
        if (!TryLeaveUnsavedChanges(ShowDashboard))
        {
            return;
        }

        CurrentPage = Dashboard;
        CurrentPageId = DashboardPageId;
        CategoryPage = null;
        IsCategoryVisible = false;
        IsHistoryVisible = false;
        UpdateNavSelection();
    }

    private void ShowHistory()
    {
        if (!TryLeaveUnsavedChanges(ShowHistory))
        {
            return;
        }

        HistoryPage.Refresh();
        CurrentPage = HistoryPage;
        CurrentPageId = HistoryPageId;
        CategoryPage = null;
        IsCategoryVisible = false;
        IsHistoryVisible = true;
        UpdateNavSelection();
    }

    private void SelectYear(object? parameter)
    {
        if (parameter is int year)
        {
            SwitchYear(year);
            return;
        }

        if (parameter is string text && int.TryParse(text, out var parsed))
        {
            SwitchYear(parsed);
        }
    }

    private void SwitchYear(int year)
    {
        if (!TryLeaveUnsavedChanges(() => SwitchYear(year)))
        {
            return;
        }

        if (!_archive.TrySetActiveYear(year))
        {
            return;
        }

        ApplyActiveYear();
        SaveArchive();
    }

    private void OpenNewYear(object? parameter)
    {
        if (!TryLeaveUnsavedChanges(() => OpenNewYear(parameter)))
        {
            return;
        }

        NewYearText = (_archive.HighestYear + 1).ToString();
        NewYearError = string.Empty;
        CopyCurrentYear = true;
        IsNewYearVisible = true;
        OnPropertyChanged(nameof(CopyYearOptionLabel));
    }

    private void OpenNewYearFromHistory() => OpenNewYear(null);

    private void CloseNewYear(object? parameter)
    {
        IsNewYearVisible = false;
        NewYearError = string.Empty;
    }

    private void ConfirmNewYear(object? parameter)
    {
        if (!int.TryParse(NewYearText.Trim(), out var year) || !BudgetArchive.IsValidYear(year))
        {
            NewYearError = "Enter a year between 1900 and 2200.";
            return;
        }

        if (_archive.ContainsYear(year))
        {
            NewYearError = year + " already exists.";
            return;
        }

        if (!_archive.TryCreateYear(year, CopyCurrentYear))
        {
            NewYearError = "Could not create that year.";
            return;
        }

        IsNewYearVisible = false;
        ApplyActiveYear();
        SaveArchive();
        if (IsHistoryVisible)
        {
            ShowHistory();
        }
    }

    private void OpenDeleteYear(object? parameter)
    {
        if (!_archive.CanDeleteYear)
        {
            return;
        }

        if (!TryLeaveUnsavedChanges(() => OpenDeleteYear(parameter)))
        {
            return;
        }

        DeleteYearConfirmText = "Delete the " + _archive.ActiveYear + " budget? This cannot be undone.";
        IsDeleteYearVisible = true;
    }

    private void CloseDeleteYear(object? parameter)
    {
        IsDeleteYearVisible = false;
    }

    private void ConfirmDeleteYear(object? parameter)
    {
        if (!_archive.TryDeleteYear(_archive.ActiveYear))
        {
            IsDeleteYearVisible = false;
            return;
        }

        IsDeleteYearVisible = false;
        ApplyActiveYear();
        SaveArchive();
    }

    private void ApplyActiveYear()
    {
        _snapshot = _archive.ActiveSnapshot;
        Dashboard = new DashboardViewModel(_snapshot, OpenCategoryCommand, OpenSubcategoryCommand, PeriodOptions);
        OnPropertyChanged(nameof(Dashboard));
        HistoryPage.Refresh();
        RefreshYearOptions();
        RefreshSampleDataState();
        ApplyPeriodSelection();
        OnPropertyChanged(nameof(ActiveYearLabel));
        OnPropertyChanged(nameof(CanDeleteActiveYear));
        OnPropertyChanged(nameof(CopyYearOptionLabel));
        RaiseCommand(OpenDeleteYearCommand);
        RaiseCommand(ConfirmDeleteYearCommand);

        if (IsHistoryVisible)
        {
            CurrentPage = HistoryPage;
            return;
        }

        if (IsCategoryVisible && !string.IsNullOrWhiteSpace(CurrentPageId))
        {
            ShowPage(CurrentPageId, CategoryPage?.FocusSubcategoryId);
            return;
        }

        ShowDashboard();
    }

    private void RefreshYearOptions()
    {
        YearOptions.Clear();
        var years = _archive.GetYears();
        for (var i = 0; i < years.Count; i++)
        {
            YearOptions.Add(new YearOptionViewModel(years[i], SelectYearCommand)
            {
                IsSelected = years[i] == _archive.ActiveYear
            });
        }
    }

    private void ApplyPeriodSelection()
    {
        Dashboard.ApplyPeriod(SelectedPeriod);

        for (var i = 0; i < PeriodOptions.Count; i++)
        {
            PeriodOptions[i].IsSelected = PeriodOptions[i].Period == SelectedPeriod;
        }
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

    private void AttachCategoryPage(CategoryDetailViewModel? page)
    {
        if (page is null)
        {
            return;
        }

        page.PropertyChanged += OnCategoryPagePropertyChanged;
        page.Manager.PropertyChanged += OnCategoryManagerPropertyChanged;
    }

    private void DetachCategoryPage(CategoryDetailViewModel? page)
    {
        if (page is null)
        {
            return;
        }

        page.PropertyChanged -= OnCategoryPagePropertyChanged;
        page.Manager.PropertyChanged -= OnCategoryManagerPropertyChanged;
    }

    private void OnCategoryPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CategoryDetailViewModel.IsDeleteConfirmVisible)
            or nameof(CategoryDetailViewModel.DeleteConfirmText))
        {
            RaiseDeleteConfirmState();
        }

        if (e.PropertyName is nameof(CategoryDetailViewModel.IsBulkAssignHintVisible))
        {
            OnPropertyChanged(nameof(IsBulkAssignHintVisible));
        }
    }

    private void OnCategoryManagerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsDeleteConfirmVisible)
            or nameof(SubcategoryManagerViewModel.DeleteConfirmText))
        {
            RaiseDeleteConfirmState();
        }
    }

    private void RaiseDeleteConfirmState()
    {
        OnPropertyChanged(nameof(IsItemDeleteConfirmVisible));
        OnPropertyChanged(nameof(ItemDeleteConfirmText));
        OnPropertyChanged(nameof(IsSubcategoryDeleteConfirmVisible));
        OnPropertyChanged(nameof(SubcategoryDeleteConfirmText));
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    internal bool TryLeaveUnsavedChanges(Action continueAction)
    {
        if (_bypassUnsavedGuard || !HasUnsavedChanges)
        {
            return true;
        }

        if (!IsUnsavedChangesVisible)
        {
            _pendingUnsavedLeave = continueAction;
            var label = CategoryPage?.UnsavedChangesLabel ?? "New item";
            UnsavedChangesMessage = "You have unsaved changes to \"" + label + "\". Discard them?";
            IsUnsavedChangesVisible = true;
        }

        return false;
    }

    internal void RequestWindowClose()
    {
        if (!TryLeaveUnsavedChanges(CompleteWindowClose))
        {
            return;
        }

        CompleteWindowClose();
    }

    private void CompleteWindowClose()
    {
        _windowCloseRequested = true;
        CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    private void KeepEditingUnsavedChanges()
    {
        _pendingUnsavedLeave = null;
        IsUnsavedChangesVisible = false;
        UnsavedChangesMessage = string.Empty;
    }

    private void DiscardUnsavedChanges()
    {
        var pending = _pendingUnsavedLeave;
        _pendingUnsavedLeave = null;
        IsUnsavedChangesVisible = false;
        UnsavedChangesMessage = string.Empty;
        CategoryPage?.DiscardUnsavedChanges();
        OnPropertyChanged(nameof(HasUnsavedChanges));
        if (pending is null)
        {
            return;
        }

        _bypassUnsavedGuard = true;
        try
        {
            pending();
        }
        finally
        {
            _bypassUnsavedGuard = false;
        }
    }
}
