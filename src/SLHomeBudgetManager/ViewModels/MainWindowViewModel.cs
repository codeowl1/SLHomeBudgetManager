using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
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
    private readonly DriveSyncCoordinator? _sync;
    private bool _hideBulkAssignHint;
    private BudgetArchive? _pendingBackup;
    private BudgetArchive? _pendingRemoteArchive;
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
    private bool _isSettingsVisible;
    private SettingsSection _settingsSection = SettingsSection.Backup;
    private bool _isClearLogConfirmVisible;
    private bool _isResetConfirmVisible;
    private BudgetResetKind _pendingResetKind;
    private string _resetConfirmTitle = string.Empty;
    private string _resetConfirmMessage = string.Empty;
    private string _resetConfirmActionLabel = "Reset";
    private string _logText = string.Empty;
    private string _logSaveStatusText = string.Empty;
    private bool _isDriveChoiceVisible;
    private bool _isShareVisible;
    private bool _isDriveBusy;
    private bool _isDriveInteractiveWait;
    private string _driveInteractiveWaitText = string.Empty;
    private CancellationTokenSource? _driveInteractiveCts;
    private string _driveStatusText = string.Empty;
    private string _driveAccountEmail = string.Empty;
    private string _shareEmail = string.Empty;
    private string _shareStatusText = string.Empty;
    private string _driveErrorText = string.Empty;
    private bool _isSyncRunning;
    private DispatcherTimer? _saveSyncTimer;
    private bool _pendingOverwriteRemote;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    public MainWindowViewModel()
        : this(LoadDefaultArchive(out var store, out var sync), store, checkForUpdatesOnStartup: true, sync)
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
        : this(archive, store, checkForUpdatesOnStartup, sync: null)
    {
    }

    internal MainWindowViewModel(BudgetArchive archive, BudgetStore? store, bool checkForUpdatesOnStartup, DriveSyncCoordinator? sync)
    {
        _archive = archive;
        _snapshot = archive.ActiveSnapshot;
        _store = store;
        _settingsStore = store is null ? null : AppSettingsStore.ForBudgetFile(store.FilePath);
        _hideBulkAssignHint = _settingsStore?.LoadHideBulkAssignHint() == true;
        _sync = sync;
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
        OpenSettingsCommand = new RelayCommand(OpenSettings);
        CloseSettingsCommand = new RelayCommand(CloseSettings);
        SelectBackupTabCommand = new RelayCommand(_ => SelectSettingsSection(SettingsSection.Backup));
        SelectCloudSyncTabCommand = new RelayCommand(_ => SelectSettingsSection(SettingsSection.CloudSync));
        SelectLogTabCommand = new RelayCommand(_ => SelectSettingsSection(SettingsSection.Log));
        SelectResetTabCommand = new RelayCommand(_ => SelectSettingsSection(SettingsSection.Reset));
        SelectAboutTabCommand = new RelayCommand(_ => SelectSettingsSection(SettingsSection.About));
        OpenGitHubPageCommand = new RelayCommand(_ => BrowserLauncher.Open(GitHubPageUrl));
        OpenReleasesPageCommand = new RelayCommand(_ => BrowserLauncher.Open(ReleasesPageUrl));
        OpenLicenseCommand = new RelayCommand(_ => BrowserLauncher.Open(LicenseUrl));
        OpenResetSampleCommand = new RelayCommand(_ => RequestReset(BudgetResetKind.Sample));
        OpenClearItemsCommand = new RelayCommand(_ => RequestReset(BudgetResetKind.ClearItems));
        OpenClearItemsAndSubcategoriesCommand = new RelayCommand(_ => RequestReset(BudgetResetKind.ClearItemsAndUserSubcategories));
        CancelResetCommand = new RelayCommand(_ => CancelReset());
        ConfirmResetCommand = new RelayCommand(_ => ConfirmReset());
        BackupBeforeResetCommand = new RelayCommand(_ => RequestExportBackup());
        CopyLogCommand = new RelayCommand(_ => CopyLogRequested?.Invoke(this, EventArgs.Empty), _ => true);
        SaveLogCommand = new RelayCommand(_ => SaveLogRequested?.Invoke(this, EventArgs.Empty), _ => true);
        OpenClearLogCommand = new RelayCommand(_ => IsClearLogConfirmVisible = true);
        CancelClearLogCommand = new RelayCommand(_ => IsClearLogConfirmVisible = false);
        ConfirmClearLogCommand = new RelayCommand(_ => ConfirmClearLog());
        ConnectGoogleDriveCommand = new RelayCommand(_ => _ = ConnectGoogleDriveAsync(), _ => CanConnectGoogleDrive);
        DisconnectGoogleDriveCommand = new RelayCommand(DisconnectGoogleDrive, _ => (IsDriveConnected || NeedsDriveReconnect) && !_isDriveBusy);
        CreateSharedBudgetCommand = new RelayCommand(_ => _ = CreateSharedBudgetAsync(), _ => !_isDriveBusy);
        OpenSharedBudgetCommand = new RelayCommand(_ => _ = OpenSharedBudgetAsync(), _ => !_isDriveBusy);
        CloseDriveChoiceCommand = new RelayCommand(CloseDriveChoice);
        CancelDriveInteractiveCommand = new RelayCommand(_ => CancelDriveInteractive(), _ => _isDriveInteractiveWait);
        OpenShareCommand = new RelayCommand(OpenShare, _ => IsDriveConnected && !_isDriveBusy);
        CloseShareCommand = new RelayCommand(CloseShare);
        ConfirmShareCommand = new RelayCommand(_ => _ = ConfirmShareAsync(), _ => !_isDriveBusy);
        RetrySyncCommand = new RelayCommand(_ => _ = RetrySyncAsync(), _ => IsDriveConnected && !_isDriveBusy);
        SyncNowCommand = new RelayCommand(_ => _ = SyncNowAsync(), _ => CanSyncNow);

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

        RefreshDriveState();
        if (_sync?.IsConnected == true)
        {
            Dispatcher.UIThread.Post(() => _ = SyncNowAsync(), DispatcherPriority.Background);
        }
    }

    public string ProductName { get; } = "SL Home Budget Manager";
    public const string GitHubPageUrl = "https://github.com/codeowl1/SLHomeBudgetManager";
    public const string ReleasesPageUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases";
    public const string LicenseUrl = "https://github.com/codeowl1/SLHomeBudgetManager/blob/main/LICENSE";

    public string AppVersionDisplay { get; } = "Installed: " + AppVersion.Display;

    public string AboutVersionDisplay { get; } = AppVersion.Display;

    public string AboutCopyright { get; } = "Copyright (C) 2026 Scotty Laughton";

    public string AboutLicenseNotice { get; } =
        "SL Home Budget Manager is free software released under the GNU General Public License v3.0. It comes with ABSOLUTELY NO WARRANTY. You can redistribute and modify it under the terms of the GPL-3.0.";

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

    public ICommand OpenSettingsCommand { get; }

    public ICommand CloseSettingsCommand { get; }

    public ICommand SelectBackupTabCommand { get; }

    public ICommand SelectCloudSyncTabCommand { get; }

    public ICommand SelectLogTabCommand { get; }

    public ICommand SelectResetTabCommand { get; }

    public ICommand SelectAboutTabCommand { get; }

    public ICommand OpenGitHubPageCommand { get; }

    public ICommand OpenReleasesPageCommand { get; }

    public ICommand OpenLicenseCommand { get; }

    public ICommand OpenResetSampleCommand { get; }

    public ICommand OpenClearItemsCommand { get; }

    public ICommand OpenClearItemsAndSubcategoriesCommand { get; }

    public ICommand CancelResetCommand { get; }

    public ICommand ConfirmResetCommand { get; }

    public ICommand BackupBeforeResetCommand { get; }

    public ICommand CopyLogCommand { get; }

    public ICommand SaveLogCommand { get; }

    public ICommand OpenClearLogCommand { get; }

    public ICommand CancelClearLogCommand { get; }

    public ICommand ConfirmClearLogCommand { get; }

    public ICommand ConnectGoogleDriveCommand { get; }

    public ICommand DisconnectGoogleDriveCommand { get; }

    public ICommand CreateSharedBudgetCommand { get; }

    public ICommand OpenSharedBudgetCommand { get; }

    public ICommand CloseDriveChoiceCommand { get; }

    public ICommand CancelDriveInteractiveCommand { get; }

    public ICommand OpenShareCommand { get; }

    public ICommand CloseShareCommand { get; }

    public ICommand ConfirmShareCommand { get; }

    public ICommand RetrySyncCommand { get; }

    public ICommand SyncNowCommand { get; }

    internal event EventHandler? ExportBackupRequested;

    internal event EventHandler? LoadBackupRequested;

    internal event EventHandler? CopyLogRequested;

    internal event EventHandler? SaveLogRequested;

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

    public bool IsSettingsVisible
    {
        get => _isSettingsVisible;
        private set => SetProperty(ref _isSettingsVisible, value);
    }

    public bool SettingsBackupTab => _settingsSection == SettingsSection.Backup;

    public bool SettingsCloudSyncTab => _settingsSection == SettingsSection.CloudSync;

    public bool SettingsLogTab => _settingsSection == SettingsSection.Log;

    public bool SettingsResetTab => _settingsSection == SettingsSection.Reset;

    public bool SettingsAboutTab => _settingsSection == SettingsSection.About;

    public bool IsResetConfirmVisible
    {
        get => _isResetConfirmVisible;
        private set => SetProperty(ref _isResetConfirmVisible, value);
    }

    public string ResetConfirmTitle
    {
        get => _resetConfirmTitle;
        private set => SetProperty(ref _resetConfirmTitle, value);
    }

    public string ResetConfirmMessage
    {
        get => _resetConfirmMessage;
        private set => SetProperty(ref _resetConfirmMessage, value);
    }

    public string ResetConfirmActionLabel
    {
        get => _resetConfirmActionLabel;
        private set => SetProperty(ref _resetConfirmActionLabel, value);
    }

    public string LogText
    {
        get => _logText;
        private set => SetProperty(ref _logText, value);
    }

    public string LogSaveStatusText
    {
        get => _logSaveStatusText;
        private set
        {
            if (SetProperty(ref _logSaveStatusText, value))
            {
                OnPropertyChanged(nameof(HasLogSaveStatusText));
            }
        }
    }

    public bool HasLogSaveStatusText => !string.IsNullOrWhiteSpace(_logSaveStatusText);

    internal string CreateLogSaveText()
    {
        var text = AppLog.ReadAll();
        return text == "Could not read the log file." ? string.Empty : text;
    }

    internal void ReportLogSaved(string fileName)
        => LogSaveStatusText = "Saved log to " + fileName + ".";

    internal void ReportLogSaveError(string message)
        => LogSaveStatusText = message;

    public bool IsClearLogConfirmVisible
    {
        get => _isClearLogConfirmVisible;
        private set => SetProperty(ref _isClearLogConfirmVisible, value);
    }

    public bool IsDriveChoiceVisible
    {
        get => _isDriveChoiceVisible;
        private set => SetProperty(ref _isDriveChoiceVisible, value);
    }

    public bool IsShareVisible
    {
        get => _isShareVisible;
        private set => SetProperty(ref _isShareVisible, value);
    }

    public bool IsDriveConnected => _sync?.IsConnected == true || _previewDriveConnected;

    public bool NeedsDriveReconnect => _sync?.NeedsReconnect == true && !_previewDriveConnected;

    public bool IsDriveDisconnected => !IsDriveConnected && !NeedsDriveReconnect;

    public bool HasGoogleSession => _sync?.HasGoogleSession == true || _previewDriveConnected;

    public bool ShowDriveChoiceActions => HasGoogleSession && !IsDriveConnected && !NeedsDriveReconnect;

    public bool ShowSyncNowButton => IsDriveConnected;

    public bool ShowFullWidthSettingsButton => !ShowSyncNowButton;

    public bool CanSyncNow => IsDriveConnected && !_isSyncRunning && !_isDriveBusy;

    public bool IsDriveSyncActive => IsDriveConnected;

    public string DriveAccountEmail
    {
        get => _driveAccountEmail;
        private set => SetProperty(ref _driveAccountEmail, value);
    }

    public string DriveStatusText
    {
        get => _driveStatusText;
        private set
        {
            if (SetProperty(ref _driveStatusText, value))
            {
                OnPropertyChanged(nameof(HasDriveStatusText));
                OnPropertyChanged(nameof(ShowSidebarSyncStatus));
            }
        }
    }

    public bool HasDriveStatusText => !string.IsNullOrWhiteSpace(_driveStatusText);

    public bool ShowSidebarSyncStatus => (IsDriveConnected || NeedsDriveReconnect) && HasDriveStatusText;

    public bool DriveStatusIsError => (_sync?.IsConnected == true && _sync.Status == DriveSyncStatus.Error) || _previewDriveError;

    public string DriveErrorText
    {
        get => _driveErrorText;
        private set
        {
            if (SetProperty(ref _driveErrorText, value))
            {
                OnPropertyChanged(nameof(HasDriveErrorText));
            }
        }
    }

    public bool HasDriveErrorText => !string.IsNullOrWhiteSpace(_driveErrorText);

    public string ShareEmail
    {
        get => _shareEmail;
        set => SetProperty(ref _shareEmail, value);
    }

    public string ShareStatusText
    {
        get => _shareStatusText;
        private set
        {
            if (SetProperty(ref _shareStatusText, value))
            {
                OnPropertyChanged(nameof(HasShareStatusText));
            }
        }
    }

    public bool HasShareStatusText => !string.IsNullOrWhiteSpace(_shareStatusText);

    public const string DriveUnconfiguredMessageText = "Google Drive sync isn't configured in this build.";

    public string DriveUnconfiguredMessage => DriveUnconfiguredMessageText;

    public bool IsDriveBuildConfigured => GoogleDriveBuildConfig.IsConfigured || _previewDriveConfigured;

    public bool ShowDriveUnconfiguredMessage => !IsDriveBuildConfigured;

    public bool CanConnectGoogleDrive => IsDriveBuildConfigured && !_isDriveBusy;

    public bool IsDriveInteractiveWait
    {
        get => _isDriveInteractiveWait;
        private set
        {
            if (SetProperty(ref _isDriveInteractiveWait, value))
            {
                RaiseCommand(CancelDriveInteractiveCommand);
            }
        }
    }

    public string DriveInteractiveWaitText
    {
        get => _driveInteractiveWaitText;
        private set => SetProperty(ref _driveInteractiveWaitText, value);
    }

    public string? ConnectGoogleDriveTooltip => ShowDriveUnconfiguredMessage ? DriveUnconfiguredMessageText : null;

    private bool _previewDriveConnected;
    private bool _previewDriveConfigured;
    private bool _previewDriveError;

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

    private static BudgetArchive LoadDefaultArchive(out BudgetStore store, out DriveSyncCoordinator sync)
    {
        store = BudgetStore.CreateDefault();
        sync = DriveSyncCoordinator.CreateDefault(store);
        return sync.LoadActiveArchive();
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
        ApplyPendingRemoteArchive();
    }

    private void SaveArchive() => SaveArchive(overwriteRemote: false);

    private void SaveArchive(bool overwriteRemote)
    {
        if (_sync is null)
        {
            _store?.Save(_archive);
            return;
        }

        if (!_sync.IsConnected)
        {
            _store?.Save(_archive);
            RefreshDriveState();
            return;
        }

        if (!_sync.HasTransport)
        {
            _sync.RestoreSession();
        }

        _sync.SaveCache(_archive);
        ScheduleSaveSync(overwriteRemote);
    }

    private void SaveCacheOnly()
    {
        if (_sync is null)
        {
            _store?.Save(_archive, stampLocalEdits: false);
            return;
        }

        _sync.SaveCache(_archive, stampLocalEdits: false);
    }

    private void ScheduleSaveSync(bool overwriteRemote)
    {
        if (overwriteRemote)
        {
            _pendingOverwriteRemote = true;
            StopSaveSyncTimer();
            _ = SaveConnectedAsync(overwriteRemote: true);
            return;
        }

        if (_saveSyncTimer is null)
        {
            _saveSyncTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(450)
            };
            _saveSyncTimer.Tick += OnSaveSyncTimerTick;
        }

        _saveSyncTimer.Stop();
        _saveSyncTimer.Start();
    }

    private void OnSaveSyncTimerTick(object? sender, EventArgs e)
    {
        StopSaveSyncTimer();
        var overwrite = _pendingOverwriteRemote;
        _pendingOverwriteRemote = false;
        _ = SaveConnectedAsync(overwrite);
    }

    private void StopSaveSyncTimer()
    {
        if (_saveSyncTimer is null)
        {
            return;
        }

        _saveSyncTimer.Stop();
    }

    private async Task FlushSaveSyncAsync()
    {
        if (_saveSyncTimer is null || !_saveSyncTimer.IsEnabled)
        {
            return;
        }

        StopSaveSyncTimer();
        var overwrite = _pendingOverwriteRemote;
        _pendingOverwriteRemote = false;
        await SaveConnectedAsync(overwrite).ConfigureAwait(true);
    }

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
        _archive.Touch();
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
        ReplaceArchive(restored, overwriteRemote: true);
        BackupStatusIsError = false;
        BackupStatusText = "Restored " + summary;
        RaiseCommand(ConfirmLoadBackupCommand);
    }

    private void ReplaceArchive(BudgetArchive restored)
        => ReplaceArchive(restored, overwriteRemote: false);

    private void ReplaceArchive(BudgetArchive restored, bool overwriteRemote)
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
        SaveArchive(overwriteRemote);
        ApplyPendingRemoteArchive();
    }

    private void ApplyRemoteArchive(BudgetArchive restored)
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
        SaveCacheOnly();
        ApplyPendingRemoteArchive();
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
        catch (Exception ex)
        {
            AppLog.Error("Update: check failed.", ex);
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
        catch (Exception ex)
        {
            AppLog.Error("Update: Download & Install failed.", ex);
            UpdateStatusText = UpdateInstaller.WithLogHint(UpdateInstaller.GenericFailureMessage);
        }
        finally
        {
            IsInstallingUpdate = false;
        }
    }

    private void FlushPendingState()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Invoke(FlushPendingState);
            return;
        }

        _snapshot.Recalculate();
        SaveArchive();
        StopSaveSyncTimer();
        if (_sync?.IsConnected == true)
        {
            _ = SaveConnectedAsync(overwriteRemote: false);
        }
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
        page.Editor.PropertyChanged += OnCategoryEditorPropertyChanged;
        page.Manager.PropertyChanged += OnCategoryManagerPropertyChanged;
    }

    private void DetachCategoryPage(CategoryDetailViewModel? page)
    {
        if (page is null)
        {
            return;
        }

        page.PropertyChanged -= OnCategoryPagePropertyChanged;
        page.Editor.PropertyChanged -= OnCategoryEditorPropertyChanged;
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

    private void OnCategoryEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen) && CategoryPage?.Editor.IsOpen != true)
        {
            ApplyPendingRemoteArchive();
        }
    }

    private void OnCategoryManagerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsDeleteConfirmVisible)
            or nameof(SubcategoryManagerViewModel.DeleteConfirmText))
        {
            RaiseDeleteConfirmState();
        }

        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsAddFormOpen)
            && CategoryPage?.Manager.IsAddFormOpen != true)
        {
            ApplyPendingRemoteArchive();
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
        ApplyPendingRemoteArchive();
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

    internal void ShowPreviewDriveConnected(string email, string status)
    {
        _previewDriveConfigured = true;
        _previewDriveConnected = true;
        _previewDriveError = false;
        DriveAccountEmail = email;
        DriveStatusText = status;
        DriveErrorText = string.Empty;
        RaiseDriveState();
    }

    internal void ShowPreviewDriveDisconnected()
    {
        _previewDriveConfigured = true;
        _previewDriveConnected = false;
        DriveAccountEmail = string.Empty;
        DriveStatusText = string.Empty;
        DriveErrorText = string.Empty;
        RaiseDriveState();
    }

    internal void ShowPreviewDriveChoice()
    {
        ShowPreviewDriveDisconnected();
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.CloudSync);
        IsDriveChoiceVisible = true;
    }

    internal void ShowPreviewDriveInteractiveWait()
    {
        ShowPreviewDriveDisconnected();
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.CloudSync);
        IsDriveBusy = true;
        IsDriveInteractiveWait = true;
        DriveInteractiveWaitText = "Waiting for Google sign-in and file selection. You can cancel if you closed the browser.";
    }

    internal Task PollDriveAsync() => SyncNowAsync();

    internal Task SyncNowAsync() => SyncNowCoreAsync();

    private void OpenSettings(object? parameter)
    {
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.Backup);
        RefreshDriveState();
    }

    private void CloseSettings(object? parameter)
    {
        IsSettingsVisible = false;
        IsDriveChoiceVisible = false;
        IsShareVisible = false;
        IsClearLogConfirmVisible = false;
        CancelReset();
    }

    private void SelectSettingsSection(SettingsSection section)
    {
        if (_settingsSection != section)
        {
            _settingsSection = section;
            OnPropertyChanged(nameof(SettingsBackupTab));
            OnPropertyChanged(nameof(SettingsCloudSyncTab));
            OnPropertyChanged(nameof(SettingsLogTab));
            OnPropertyChanged(nameof(SettingsResetTab));
            OnPropertyChanged(nameof(SettingsAboutTab));
        }

        if (section == SettingsSection.Log)
        {
            RefreshLogText();
            LogSaveStatusText = string.Empty;
        }
    }

    private void RefreshLogText()
    {
        var text = AppLog.ReadAll();
        LogText = string.IsNullOrWhiteSpace(text) ? "No log entries yet." : text;
    }

    internal void ShowPreviewLog(string text)
    {
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.Log);
        LogText = text;
    }

    private void ConfirmClearLog()
    {
        AppLog.Clear();
        IsClearLogConfirmVisible = false;
        RefreshLogText();
    }

    private void RequestReset(BudgetResetKind kind)
    {
        if (!TryLeaveUnsavedChanges(() => RequestReset(kind)))
        {
            return;
        }

        _pendingResetKind = kind;
        if (kind == BudgetResetKind.Sample)
        {
            ResetConfirmTitle = "Reset to sample data";
            ResetConfirmActionLabel = "Reset to sample data";
            ResetConfirmMessage = BuildResetConfirmMessage(
                "This wipes every year, item, subcategory, and budget setting, then restores the built-in sample data exactly as on first run.");
        }
        else if (kind == BudgetResetKind.ClearItems)
        {
            ResetConfirmTitle = "Clear items";
            ResetConfirmActionLabel = "Clear items";
            ResetConfirmMessage = BuildResetConfirmMessage(
                "This deletes every item in every year. Years, subcategories, names, colours, and Subcategories toggles stay as they are now.");
        }
        else
        {
            ResetConfirmTitle = "Clear items and user-created subcategories";
            ResetConfirmActionLabel = "Clear items and subcategories";
            ResetConfirmMessage = BuildResetConfirmMessage(
                "This deletes every item in every year, removes every user-created subcategory, and restores the default subcategories, names, colours, and toggles. Years stay.");
        }

        IsResetConfirmVisible = true;
    }

    private string BuildResetConfirmMessage(string action)
    {
        var message = action
            + " This can't be undone. Back up data first if you want to keep a copy.";
        if (IsDriveConnected)
        {
            message += " Google Drive sync is connected, so this will also replace the shared Drive copy.";
        }

        return message;
    }

    private void CancelReset()
    {
        IsResetConfirmVisible = false;
        ResetConfirmTitle = string.Empty;
        ResetConfirmMessage = string.Empty;
    }

    private void ConfirmReset()
    {
        if (!IsResetConfirmVisible)
        {
            return;
        }

        var kind = _pendingResetKind;
        CancelReset();
        var reset = BudgetReset.Create(_archive, kind);
        ReplaceArchive(reset, overwriteRemote: false);
        if (kind == BudgetResetKind.Sample)
        {
            AppLog.Info("Reset: restored built-in sample data.");
        }
        else if (kind == BudgetResetKind.ClearItems)
        {
            AppLog.Info("Reset: cleared every item and kept years and subcategories.");
        }
        else
        {
            AppLog.Info("Reset: cleared every item and restored factory subcategories.");
        }
    }

    internal void ShowPreviewResetTab()
    {
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.Reset);
    }

    internal void ShowPreviewAboutTab()
    {
        IsSettingsVisible = true;
        SelectSettingsSection(SettingsSection.About);
    }

    internal void ShowPreviewResetConfirm(BudgetResetKind kind)
    {
        ShowPreviewResetTab();
        RequestReset(kind);
    }

    private async Task ConnectGoogleDriveAsync()
    {
        if (!IsDriveBuildConfigured)
        {
            return;
        }

        DriveErrorText = string.Empty;
        if (_sync is null)
        {
            if (_previewDriveConfigured)
            {
                IsDriveChoiceVisible = true;
                SelectSettingsSection(SettingsSection.CloudSync);
                IsSettingsVisible = true;
                return;
            }

            DriveErrorText = "Google Drive sync isn't configured in this build.";
            return;
        }

        if (_sync.NeedsReconnect)
        {
            await ReconnectGoogleDriveAsync().ConfigureAwait(true);
            return;
        }

        IsDriveChoiceVisible = true;
        SelectSettingsSection(SettingsSection.CloudSync);
        IsSettingsVisible = true;
    }

    private async Task ReconnectGoogleDriveAsync()
    {
        if (_sync is null)
        {
            return;
        }

        IsDriveBusy = true;
        DriveStatusText = "Syncing…";
        try
        {
            using var interactive = BeginInteractiveWait("Waiting for Google sign-in. You can cancel if you closed the browser.");
            await _sync.ConnectGoogleAsync(interactive.Token).ConfigureAwait(true);
            _sync.RestoreSession();
            RefreshDriveState();
            if (_sync.IsConnected)
            {
                using var timeout = _sync.CreateTimeoutSource();
                var merged = await _sync.SyncNowAsync(_archive, timeout.Token).ConfigureAwait(true);
                if (merged is not null)
                {
                    AcceptRemoteArchive(merged);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Drive sync: reconnect failed.", ex);
            DriveErrorText = InteractiveError(ex, "Could not reconnect Google Drive.");
            DriveStatusText = "Reconnect";
        }
        finally
        {
            EndInteractiveWait();
            IsDriveBusy = false;
        }
    }

    private async Task CreateSharedBudgetAsync()
    {
        if (_sync is null)
        {
            return;
        }

        IsDriveBusy = true;
        DriveErrorText = string.Empty;
        try
        {
            if (!_sync.HasGoogleSession)
            {
                using var interactive = BeginInteractiveWait("Waiting for Google sign-in. You can cancel if you closed the browser.");
                await _sync.ConnectGoogleAsync(interactive.Token).ConfigureAwait(true);
                EndInteractiveWait();
            }

            using var timeout = _sync.CreateTimeoutSource();
            await _sync.CreateSharedBudgetAsync(_archive, timeout.Token).ConfigureAwait(true);
            IsDriveChoiceVisible = false;
            RefreshDriveState();
        }
        catch (Exception ex)
        {
            AppLog.Error("Drive sync: create shared budget failed.", ex);
            DriveErrorText = InteractiveError(ex, "Could not create the shared budget.");
            RefreshDriveState();
        }
        finally
        {
            EndInteractiveWait();
            IsDriveBusy = false;
        }
    }

    private async Task OpenSharedBudgetAsync()
    {
        if (_sync is null)
        {
            return;
        }

        IsDriveBusy = true;
        DriveErrorText = string.Empty;
        try
        {
            string fileId;
            using (var interactive = BeginInteractiveWait("Waiting for Google sign-in and file selection. You can cancel if you closed the browser."))
            {
                fileId = await _sync.PickSharedBudgetAsync(interactive.Token).ConfigureAwait(true);
            }

            EndInteractiveWait();
            using var timeout = _sync.CreateTimeoutSource();
            await _sync.OpenSharedBudgetByIdAsync(fileId, timeout.Token).ConfigureAwait(true);
            IsDriveChoiceVisible = false;
            ReplaceArchive(_sync.LoadActiveArchive());
            RefreshDriveState();
        }
        catch (Exception ex)
        {
            AppLog.Error("Drive sync: open shared budget failed.", ex);
            DriveErrorText = InteractiveError(ex, "Could not open the shared budget.");
            RefreshDriveState();
        }
        finally
        {
            EndInteractiveWait();
            IsDriveBusy = false;
        }
    }

    private CancellationTokenSource BeginInteractiveWait(string message)
    {
        _driveInteractiveCts?.Dispose();
        _driveInteractiveCts = _sync!.CreateInteractiveTimeoutSource();
        DriveInteractiveWaitText = message;
        IsDriveInteractiveWait = true;
        IsDriveChoiceVisible = false;
        SelectSettingsSection(SettingsSection.CloudSync);
        IsSettingsVisible = true;
        return _driveInteractiveCts;
    }

    private void EndInteractiveWait()
    {
        IsDriveInteractiveWait = false;
        DriveInteractiveWaitText = string.Empty;
        _driveInteractiveCts?.Dispose();
        _driveInteractiveCts = null;
    }

    private void CancelDriveInteractive()
        => _driveInteractiveCts?.Cancel();

    private static string InteractiveError(Exception exception, string fallback)
    {
        if (exception is OperationCanceledException or TaskCanceledException)
        {
            return "Google sign-in was cancelled.";
        }

        return string.IsNullOrWhiteSpace(exception.Message) ? fallback : exception.Message;
    }

    private void CloseDriveChoice(object? parameter) => IsDriveChoiceVisible = false;

    private void DisconnectGoogleDrive(object? parameter)
    {
        _sync?.Disconnect(_archive);
        _store?.Save(_archive);
        RefreshDriveState();
    }

    private void OpenShare(object? parameter)
    {
        ShareEmail = string.Empty;
        ShareStatusText = string.Empty;
        IsShareVisible = true;
    }

    private void CloseShare(object? parameter) => IsShareVisible = false;

    private async Task ConfirmShareAsync()
    {
        if (_sync is null || string.IsNullOrWhiteSpace(ShareEmail))
        {
            ShareStatusText = "Enter an email address.";
            return;
        }

        IsDriveBusy = true;
        try
        {
            await _sync.ShareAsync(ShareEmail.Trim(), CancellationToken.None).ConfigureAwait(true);
            ShareStatusText = "Shared with " + ShareEmail.Trim() + ".";
        }
        catch (Exception ex)
        {
            AppLog.Error("Drive sync: share failed.", ex);
            ShareStatusText = ex.Message;
        }
        finally
        {
            IsDriveBusy = false;
        }
    }

    private async Task RetrySyncAsync()
    {
        await FlushSaveSyncAsync().ConfigureAwait(true);
        await SyncNowCoreAsync().ConfigureAwait(true);
    }

    private async Task SaveConnectedAsync(bool overwriteRemote)
    {
        if (_sync is null || !_sync.IsConnected)
        {
            RefreshDriveState();
            return;
        }

        await RunDriveSyncAsync(async cancellationToken =>
        {
            var saved = await _sync.SaveAndSyncAsync(_archive, overwriteRemote, cancellationToken).ConfigureAwait(true);
            AcceptRemoteArchive(saved);
        }).ConfigureAwait(true);
    }

    private async Task SyncNowCoreAsync()
    {
        if (_sync is null || !_sync.IsConnected)
        {
            RefreshDriveState();
            return;
        }

        await FlushSaveSyncAsync().ConfigureAwait(true);
        await RunDriveSyncAsync(async cancellationToken =>
        {
            var merged = await _sync.SyncNowAsync(_archive, cancellationToken).ConfigureAwait(true);
            if (merged is null)
            {
                return;
            }

            AcceptRemoteArchive(merged);
        }).ConfigureAwait(true);
    }

    private async Task RunDriveSyncAsync(Func<CancellationToken, Task> work)
    {
        if (_sync is null)
        {
            return;
        }

        await _syncLock.WaitAsync().ConfigureAwait(true);
        _isSyncRunning = true;
        DriveStatusText = "Syncing…";
        RaiseDriveState();
        try
        {
            using var timeout = _sync.CreateTimeoutSource();
            await work(timeout.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Drive sync: operation failed.", ex);
            if (_sync.Status == DriveSyncStatus.Syncing || _sync.Status == DriveSyncStatus.Synced)
            {
                DriveStatusText = IsTimeout(ex) ? "Offline" : "Error";
                DriveErrorText = IsTimeout(ex) ? string.Empty : ex.Message;
            }
        }
        finally
        {
            _isSyncRunning = false;
            RefreshDriveState();
            _syncLock.Release();
        }
    }

    private static bool IsTimeout(Exception exception)
        => exception is TimeoutException
            || exception is OperationCanceledException
            || exception is TaskCanceledException
            || (exception.InnerException is not null && IsTimeout(exception.InnerException));

    internal Task FlushPendingDriveSaveAsync() => FlushSaveSyncAsync();

    private void AcceptRemoteArchive(BudgetArchive remote)
    {
        if (ReferenceEquals(remote, _archive))
        {
            return;
        }

        if (ShouldDeferRemoteArchive())
        {
            _pendingRemoteArchive = remote;
            return;
        }

        ApplyRemoteArchive(ReconcileRemoteArchive(remote));
    }

    private bool ShouldDeferRemoteArchive()
        => HasUnsavedChanges
            || CategoryPage?.Editor.IsOpen == true
            || CategoryPage?.Manager.IsAddFormOpen == true;

    private BudgetArchive ReconcileRemoteArchive(BudgetArchive remote)
    {
        var localDocument = BudgetStore.ToDocument(_archive);
        var remoteDocument = BudgetStore.ToDocument(remote);
        if (BudgetMerge.SameContent(localDocument, remoteDocument))
        {
            return remote;
        }

        return BudgetStore.ApplyDocument(BudgetMerge.Merge(localDocument, remoteDocument));
    }

    private void ApplyPendingRemoteArchive()
    {
        if (_pendingRemoteArchive is null || ShouldDeferRemoteArchive())
        {
            return;
        }

        var pending = _pendingRemoteArchive;
        _pendingRemoteArchive = null;
        ApplyRemoteArchive(ReconcileRemoteArchive(pending));
    }

    private void RefreshDriveState()
    {
        if (_previewDriveConnected)
        {
            RaiseDriveState();
            return;
        }

        DriveAccountEmail = _sync?.AccountEmail ?? string.Empty;
        if (_sync?.NeedsReconnect == true)
        {
            DriveErrorText = "Reconnect Google Drive.";
            DriveStatusText = "Reconnect";
            RaiseDriveState();
            return;
        }

        DriveErrorText = _sync?.IsConnected == true && _sync.Status == DriveSyncStatus.Error
            ? (_sync.LastError ?? "Sync error")
            : string.Empty;
        DriveStatusText = _sync?.IsConnected == true
            ? _sync.Status switch
            {
                DriveSyncStatus.Synced => FormatLastSynced(_sync.LastSyncedAt),
                DriveSyncStatus.Syncing => "Syncing…",
                DriveSyncStatus.Offline => "Offline",
                DriveSyncStatus.Error => "Error",
                _ => string.Empty
            }
            : string.Empty;
        if (_isSyncRunning && _sync?.IsConnected == true && _sync.Status != DriveSyncStatus.Error)
        {
            DriveStatusText = "Syncing…";
        }
        RaiseDriveState();
    }

    private void RaiseDriveState()
    {
        OnPropertyChanged(nameof(IsDriveConnected));
        OnPropertyChanged(nameof(NeedsDriveReconnect));
        OnPropertyChanged(nameof(IsDriveDisconnected));
        OnPropertyChanged(nameof(HasGoogleSession));
        OnPropertyChanged(nameof(ShowDriveChoiceActions));
        OnPropertyChanged(nameof(IsDriveSyncActive));
        OnPropertyChanged(nameof(ShowSyncNowButton));
        OnPropertyChanged(nameof(ShowFullWidthSettingsButton));
        OnPropertyChanged(nameof(CanSyncNow));
        OnPropertyChanged(nameof(ShowSidebarSyncStatus));
        OnPropertyChanged(nameof(DriveStatusIsError));
        OnPropertyChanged(nameof(IsDriveBuildConfigured));
        OnPropertyChanged(nameof(ShowDriveUnconfiguredMessage));
        OnPropertyChanged(nameof(CanConnectGoogleDrive));
        OnPropertyChanged(nameof(ConnectGoogleDriveTooltip));
        RaiseCommand(ConnectGoogleDriveCommand);
        RaiseCommand(DisconnectGoogleDriveCommand);
        RaiseCommand(CreateSharedBudgetCommand);
        RaiseCommand(OpenSharedBudgetCommand);
        RaiseCommand(CancelDriveInteractiveCommand);
        RaiseCommand(OpenShareCommand);
        RaiseCommand(ConfirmShareCommand);
        RaiseCommand(RetrySyncCommand);
        RaiseCommand(SyncNowCommand);
    }

    private static string FormatLastSynced(DateTimeOffset? lastSyncedAt)
    {
        if (lastSyncedAt is null)
        {
            return "Synced";
        }

        return "Last synced " + lastSyncedAt.Value.ToLocalTime().ToString("h:mm tt");
    }

    private enum SettingsSection
    {
        Backup,
        CloudSync,
        Log,
        Reset,
        About
    }

    public bool IsDriveBusy
    {
        get => _isDriveBusy;
        private set
        {
            if (SetProperty(ref _isDriveBusy, value))
            {
                RaiseDriveState();
            }
        }
    }
}
