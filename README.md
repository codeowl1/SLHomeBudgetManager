# SL Home Budget Manager

[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-blue.svg)](LICENSE)

Avalonia desktop app for a household budget. The app keeps a seven-tab structure and colour identity, with softened fills so the figures stay readable. Items can be added, edited, and deleted on every category tab, and Living Expenses subcategories can be added, renamed, recoloured, or deleted when unused. Changes persist locally.

## Tutorial

Watch the 5-minute tour: a narrated tutorial of SL Home Budget Manager.

[![Watch the 5-minute tour](https://img.youtube.com/vi/on5O41CVRQY/maxresdefault.jpg)](https://youtu.be/on5O41CVRQY)

## Requirements

- .NET 11 SDK (`net11.0`)
- Avalonia 11.3.24 packages only (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Fonts.Inter`, `Avalonia.Headless`)
- Native AOT toolchain (`clang` and `zlib` development headers on Linux)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) to compile the Windows installer locally

MVVM is hand-written with `INotifyPropertyChanged` and `ICommand`. The project does not reference CommunityToolkit.Mvvm, updater frameworks, or other optional third-party libraries.

## Run

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj
```

## Local builds

```bash
dotnet build src/SLHomeBudgetManager/SLHomeBudgetManager.csproj
```

The build must complete with 0 warnings and 0 errors.

New features and bug fixes need regression coverage. Run every verifier with:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-all
```

`--verify-all` prints a pass/fail summary and exits non-zero if any check fails. See [AGENTS.md](AGENTS.md).

## Automatic per-commit versioning

Every build derives the product version from the Git commit count:

```text
0.1.<git-commit-count>
```

`Directory.Build.props` runs `git rev-list --count HEAD` and sets:

| Property | Value |
| --- | --- |
| `Version` | `0.1.<count>` |
| `AssemblyVersion` | `0.1.<count>.0` |
| `FileVersion` | `0.1.<count>.0` |
| `InformationalVersion` | `0.1.<count>+<short-sha>` |

Pass an explicit override from CI or a local publish:

```bash
dotnet publish src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -c Release -p:Version=0.1.12
```

If `.git` is absent, the version falls back to `0.1.0`. The running version is shown in the sidebar updates panel (for example `v0.1.1`).

## Native AOT publish

Linux:

```bash
dotnet publish src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -c Release -r linux-x64 --self-contained true
```

Windows:

```bash
dotnet publish src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -c Release -r win-x64 --self-contained true
```

Publish output is a Native AOT binary. Source-generated `System.Text.Json` is used for update checks so trimming stays reflection-free.

## Windows installer

Publish the `win-x64` Native AOT binary, then compile the Inno Setup script:

```bash
dotnet publish src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -c Release -r win-x64 -p:Version=0.1.12 --self-contained true
iscc /DMyAppVersion=0.1.12 installer/SLHomeBudgetManager.iss
```

The Windows app, window chrome, installer, Start Menu shortcut, Desktop shortcut, and Apps list use `src/SLHomeBudgetManager/Assets/app-icon.ico`. The vector source is `Assets/app-icon.svg`.

The script at `installer/SLHomeBudgetManager.iss` produces `SLHomeBudgetManager-Setup-<version>-win-x64.exe` and:

- Installs per-user by default (`PrivilegesRequired=lowest`, with `PrivilegesRequiredOverridesAllowed=dialog`)
- Adds a Start Menu shortcut and an optional Desktop shortcut
- Registers a clean Add/Remove Programs entry and uninstaller
- Upgrades in place over an older install of the same application
- Detects a running `SLHomeBudgetManager` instance through the `SLHomeBudgetManager_SingleInstance` mutex, force-closes it before replacing `SLHomeBudgetManager.exe`, and restarts the app after a successful upgrade

On Windows, **Download & Install** starts the verified installer and then shuts the running app down on the UI thread so the executable lock is released before Setup copies files.

## GitHub Releases

`.github/workflows/release.yml` runs on pushes to `main` and on `workflow_dispatch`:

1. Checks out the full history (`fetch-depth: 0`) so `git rev-list --count HEAD` is exact
2. Computes `VERSION="0.1.$(git rev-list --count HEAD)"`
3. Installs the .NET 11 SDK from `global.json`
4. Publishes the Native AOT `win-x64` binary with `-p:Version=$VERSION`, injecting Google Drive client ID and client secret from GitHub Actions secrets when those values are set
5. Compiles the Inno Setup installer (`iscc` on `windows-latest`, with a `choco install innosetup` fallback)
6. Writes `SHA256SUMS.txt` for the installer
7. Creates a GitHub Release tagged `v$VERSION` with generated notes, attaching the installer and checksum file

If that tag already exists, the release step exits without failing the workflow.

## Built-in startup update checker

On startup the app quietly asks GitHub for the latest release:

```text
GET https://api.github.com/repos/codeowl1/SLHomeBudgetManager/releases/latest
User-Agent: SLHomeBudgetManager/<version>
```

The checker uses only `HttpClient` and source-generated `System.Text.Json`. It times out after about 8 seconds and stays silent when the machine is offline or GitHub cannot be reached.

The response `tag_name` is stripped of a leading `v` and compared with `System.Version` against the running version, so `0.1.10` is newer than `0.1.9`. The same JSON payload also supplies `name`, `body`, `published_at`, and `html_url`.

The Updates card at the bottom of the left sidebar shows **Installed: vX.Y.Z** and **Check for updates**. A manual check always reports status directly under the button: **Checking…**, then **Up to date** or a short error. When a newer release exists, that card expands in place with the available version, **Download & Install**, **Release Notes**, **View Release Page** (opens `html_url` in the system browser), and **Dismiss**. Release notes open in a scrollable overlay and use the GitHub `body` already returned by `/releases/latest`. Empty notes show **No release notes provided.** Escape, **Close**, or the dimmed backdrop dismiss the overlay.

On Windows, **Download & Install** reads the installer (`SLHomeBudgetManager-Setup-*-win-x64.exe`) and `SHA256SUMS.txt` assets from the same `/releases/latest` payload, downloads the installer to `%TEMP%\SLHomeBudgetManager-Updates\`, verifies the SHA-256 hash, then launches the installer and shuts down the app so Setup can replace the executable. Download URLs must be HTTPS on `github.com`, `objects.githubusercontent.com`, or `release-assets.githubusercontent.com`. Before Setup starts, the app saves pending budget data on the UI thread. A failed download, hash check, or installer launch leaves the app running and shows a specific status under the Updates card, including a pointer to **Settings → Log**. On non-Windows machines, or when the Windows installer asset is missing, the app opens the release page instead.

Updater steps and errors, plus Drive sync errors, are written to a rolling log at `%LocalAppData%/SLHomeBudgetManager/logs/app.log` (about 1 MB, with one previous file kept as `app.log.1`). **Settings → Log** shows that log in a read-only view, with **Copy** and **Clear log**.

Verify parsing, comparison, fake installer download, UI-thread flush, and the Settings Log tab:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-updates
```

## Local budget persistence

Living Expenses subcategories (id, name, and pastel fill colour) are stored in the same `budget.json`. Older files that only stored subcategory ids upgrade automatically to the eight default groups and colours.

On first launch the app seeds sample figures into:

```text
%LocalAppData%/SLHomeBudgetManager/budget.json
```

On Linux that is `$XDG_DATA_HOME` or `~/.local/share/SLHomeBudgetManager/budget.json` via `Environment.SpecialFolder.LocalApplicationData`. Later launches load that file. Add, edit, and delete actions rewrite it with source-generated `System.Text.Json`. App-level UI preferences such as hiding the bulk-assign hint live in `settings.json` in the same folder, so they survive updates and stay independent of budget backups.

`budget.json` stores multiple yearly snapshots keyed by year, plus `activeYear`. Older single-year files migrate automatically into the current calendar year without dropping items, subcategories, or per-category subcategory toggles. The sidebar year switcher opens any saved year. The **New year** plus icon clones the current snapshot or starts blank, and the **Delete year** trash icon removes an extra year while at least one year remains. Item, subcategory, and year deletes ask for confirmation in a centred modal.

The **History** tab draws native Avalonia trend charts for Overview, Categories, Subcategories, and Item scopes, with dollar and percent change year over year and across the full span.

Verify add/edit/delete recalculation and JSON round-trip without launching the UI:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-crud
```

On a category tab with subcategories on, **Bulk assign** enters a selection mode. A short hint overlay fades in, stays about 2.5 seconds, then fades out; click anywhere or Escape dismisses it early. Hovering the hint holds it open so **Don't show this again** can be clicked; leaving the hint resumes the fade. That link hides the hint immediately and stores the choice in `settings.json` next to `budget.json`, so later bulk-assign entries skip the hint, including after restart or update. Backups keep budget data only: loading a backup does not overwrite this UI preference. Tick rows or use a group select-all, filter without losing ticks, then **Assign to** a subcategory or **Uncategorised**. Clicking outside the open **Assign to** list closes it without taking another action; Escape still closes it. **Cancel** or Escape leaves the budget unchanged.

Verify bulk assign, filter-stable selection, persistence, year isolation, the hint preference, and assign-menu light-dismiss:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-bulk-assign
```

Dashboard **Total Remaining** figures are colour-coded by sign after rounding to cents: green (`#1F8A4C`, matching Total Income) when positive, red (`#C23B3B`, matching Total Outgoing) when negative, and the normal dark money colour (`#1C2830`) when the displayed amount is zero. The orange **Total Remaining** labels stay unchanged. The headline amount follows the selected period, and the KPI sub-values plus the Source table row update when items change. Each hero card's small row always shows the three periods that are not selected, in the order Weekly, Fortnightly, Monthly, Yearly. The Budget Summary subtitle is also sign-aware: a surplus keeps `Weekly surplus $X · yearly surplus $Y. Income covers outgoing with a small buffer.`, a shortfall reads `Weekly shortfall $X · yearly shortfall $Y. Outgoing is higher than income.` with unsigned amounts, and a zero remaining reads `Income exactly covers outgoing.`

Verify the remaining sign-to-colour mapping without launching the UI:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-remaining-colour
```

Verify the hero-card period labels, the three unselected small figures, and remaining colours for Weekly, Fortnightly, Monthly, and Yearly:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-hero-periods
```

Unsaved add/edit item panels, and a dirty Manage subcategories **New subcategory** form, ask before leaving, including **Back up data** and **Load backup**. **Check for updates** stays unguarded. Existing subcategory rename and recolour save immediately, so they do not prompt.

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-unsaved-changes
```

Opening a category tab, a Dashboard drill-down into a category, or any other page that has a filter input focuses that filter so typing starts immediately. Add item, New subcategory, and New year focus their first field instead. Edit item focuses the Amount field and selects the existing value so typing replaces it. New year selects the existing text so it can be replaced quickly.

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-autofocus
```

Edit item keeps the category list in place when the panel opens, saves, or cancels. Pointing at an item row shows a light hover fill. The row being edited is highlighted, and that highlight moves with **Previous** and **Next**. Hovering the edited row keeps the edit highlight. **Previous** and **Next** commit the current item locally and open the neighbouring displayed item, including any active filter. A background Drive sync never closes an open add or edit panel; remote changes apply after the panel closes.

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-edit-session
```

Verify multi-year migration, cloning, trend math, and persistence:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-history
```

## Backup and restore

The **Settings** button in the left sidebar opens a centred modal with **Backup**, **Cloud Sync**, **Log**, **Reset**, and **About** tabs. The **Backup** tab can save the complete multi-year budget store to a JSON file and restore from a previously saved backup. The **About** tab shows the product name, installed version, buttons that open the Website and Releases page, the copyright line, the GPL-3.0 notice, and a **View licence** link.

- **Back up data** opens a save dialog with the suggested name `SLHomeBudget-Backup-yyyy-MM-dd.json` and writes pretty-printed JSON for `activeYear` plus every saved year, including categories, items, subcategories, and per-category subcategory toggles.
- **Load backup** opens a JSON file, validates it first, and leaves the current budget untouched if the file is unreadable or missing required budget data. Multi-year backups restore every saved year. Single-year backup files from v0.1.13 remain supported and load as one yearly snapshot.
- A valid file opens a confirmation overlay that shows the filename plus year count and item count, for example `3 years, 144 items` or `1 year, 48 items`. **Load Backup** replaces the active store, writes `budget.json`, refreshes the dashboard, category tabs, and History, and hides the sample-data card when the restored file is not sample data.
- If Google Drive sync is connected, **Load backup** replaces the shared Drive file after the same confirmation. That restore is a deliberate full overwrite and is not merged with the previous Drive contents.

The **Reset** tab has three actions. Each one asks for confirmation, suggests backing up first, and cannot be undone.

- **Reset to sample data** wipes every year, item, subcategory, and budget setting, then restores the built-in sample data exactly as on first run, including the sample-data banner.
- **Clear items** deletes every item in every year and keeps the years, current subcategories, names, colours, and Subcategories toggles. The sample-data banner stays hidden.
- **Clear items and user-created subcategories** deletes every item in every year, removes user-created subcategories, and restores the default subcategories, names, colours, and toggles. Years stay, and the sample-data banner stays hidden.

If Google Drive sync is connected, the confirmation says the shared Drive copy will also change. Resets write tombstones and `updatedAt` stamps so other devices do not resurrect deleted items, years, or subcategories.

Verify the About tab shows the product name, installed version, app icon, GitHub buttons, copyright, GPL-3.0 notice, and View licence link, and that all five Settings tabs fit on one row:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-about
```

Verify sample reset, clear items, factory subcategory reset, unsaved-changes guards, and sync tombstones:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-reset
```

## Google Drive sync

**Settings → Cloud Sync** can connect a Google account and share one budget file. Setup steps for the Google Cloud project, OAuth client, Picker API key, and GitHub secrets are in [docs/google-drive-setup.md](docs/google-drive-setup.md). Privacy details are in [PRIVACY.md](PRIVACY.md).

- Disconnected, the app keeps using the local `budget.json`.
- If this build has no Google credentials, **Cloud Sync** shows one muted line, `Google Drive sync isn't configured in this build.`, and **Connect Google Drive** stays disabled with that explanation as a tooltip.
- **Connect Google Drive** uses the system browser, a loopback redirect, and PKCE. The app requests `drive.file` plus `openid email` so it can show the connected account.
- After the first connect, choose **Create new shared budget** or **Open a budget shared with me**.
- **Share with…** grants writer access and lets Google email the other person.
- While connected, the active store is the Drive file, with a local cache for offline use. The app syncs once on launch after restoring the saved session, pushes automatically after saves, and **Sync now** in the sidebar runs a full pull-merge-push. Saves merge concurrent item edits, and a small last-synced status appears under the sidebar buttons.
- After an update or restart, the app restores the Drive transport from the saved refresh token and `drive-sync.json`, so sync resumes without connecting again.
- If the saved connection is still marked connected but the refresh token is missing or revoked, Cloud Sync shows **Reconnect Google Drive** instead of a generic **Error**.
- If Drive was never connected, the app does not sync in the background, does not log a sync error, and shows no sync status under **Settings**.
- **Disconnect** returns to the local file and keeps a copy of the latest data.

Verify merge, tombstones, backup overwrite, and legacy ID migration without launching the UI:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-sync
```

Verify two devices converge after resets, Dismiss, Start Fresh, and Load backup, with no extra push once they match:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-sync-convergence
```

Verify that Dismiss, save, Sync now, and a failing push all leave a settled sync status:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-sync-status
```

Verify that a restart restores the Drive session, a missing token asks to reconnect, and a never-connected sync stays quiet:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-drive-session
```

Verify the unconfigured Cloud Sync tab shows the muted message once, keeps **Connect Google Drive** disabled, and leaves configured connect behaviour unchanged:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-cloud-sync
```

Verify export, restore, multi-year round-trip, and single-year backward compatibility without launching the UI:

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --verify-backup
```

## Headless screenshots

```bash
dotnet run --project src/SLHomeBudgetManager/SLHomeBudgetManager.csproj -- --screenshot --out ./screenshots
```

## Sample data

The first-launch seed figures are sample amounts for exploring the layout. `budget.json` stores `isSampleData: true` until **Start Fresh** or **Dismiss**. Older files without that property load as `false`. **Start Fresh** can zero every amount while keeping item names, or clear every item while keeping categories and subcategories.

Sample seed totals:

- Total Income: $2,300.00 weekly / $119,600.00 yearly
- Total Outgoing: $2,287.37 weekly / $118,943.05 yearly
- Total Remaining: $12.63 weekly / $656.95 yearly

Living Expenses subcategory labels use the corrected spellings **Vehicles** and **Supplements**. Item names stay as they appear in the sheet.

Each of the six category tabs has a **Subcategories** on/off toggle. Living Expenses starts with subcategories on and its eight default groups. Income, Debt, Savings, Charity, and Entertainment start with subcategories off and an empty group list. Turning the toggle off flattens that tab into a plain item list and hides the manage-subcategories button and subcategory picker, while keeping every item's saved subcategory assignment in `budget.json`. Turning it back on restores the colour groups. Older `budget.json` files without `subcategoriesEnabled` default Living Expenses to on and the other five categories to off.

## License

SL Home Budget Manager is free software licensed under the GNU General Public License v3.0. You can use, change and share it, but any modified versions you distribute must also be released under the GPL-3.0 with their source code. See [LICENSE](LICENSE).
