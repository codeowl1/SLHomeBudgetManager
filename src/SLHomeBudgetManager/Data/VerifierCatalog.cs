using SLHomeBudgetManager.Updates;

namespace SLHomeBudgetManager.Data;

internal static class VerifierCatalog
{
    public static readonly VerifierEntry[] All =
    [
        new("--verify-updates", UpdateCheckVerifier.Run),
        new("--verify-crud", CrudVerifier.Run),
        new("--verify-history", HistoryVerifier.Run),
        new("--verify-backup", BackupVerifier.Run),
        new("--verify-bulk-assign", BulkAssignVerifier.Run),
        new("--verify-remaining-colour", RemainingColourVerifier.Run),
        new("--verify-unsaved-changes", UnsavedChangesVerifier.Run),
        new("--verify-autofocus", AutofocusVerifier.Run),
        new("--verify-sync", SyncVerifier.Run),
        new("--verify-cloud-sync", CloudSyncVerifier.Run),
        new("--verify-reset", ResetVerifier.Run),
        new("--verify-drive-session", DriveSessionVerifier.Run),
        new("--verify-sync-convergence", SyncConvergenceVerifier.Run),
        new("--verify-sync-status", SyncStatusVerifier.Run),
        new("--verify-about", AboutVerifier.Run),
        new("--verify-edit-session", EditSessionVerifier.Run),
        new("--verify-calculations", CalculationsVerifier.Run),
        new("--verify-years", YearsVerifier.Run),
        new("--verify-migration", MigrationVerifier.Run),
        new("--verify-drive-picker", DrivePickerVerifier.Run),
        new("--verify-budget-maths", BudgetMathsVerifier.Run),
        new("--verify-delete-next", DeleteNextVerifier.Run),
        new("--verify-hero-periods", HeroPeriodVerifier.Run)
    ];

    public static readonly string[] RequiredFlags =
    [
        "--verify-updates",
        "--verify-crud",
        "--verify-history",
        "--verify-backup",
        "--verify-bulk-assign",
        "--verify-remaining-colour",
        "--verify-unsaved-changes",
        "--verify-autofocus",
        "--verify-sync",
        "--verify-cloud-sync",
        "--verify-reset",
        "--verify-drive-session",
        "--verify-sync-convergence",
        "--verify-sync-status",
        "--verify-about",
        "--verify-edit-session",
        "--verify-calculations",
        "--verify-years",
        "--verify-migration",
        "--verify-drive-picker",
        "--verify-budget-maths",
        "--verify-delete-next",
        "--verify-hero-periods"
    ];
}

internal readonly record struct VerifierEntry(string Flag, Func<int> Run);
