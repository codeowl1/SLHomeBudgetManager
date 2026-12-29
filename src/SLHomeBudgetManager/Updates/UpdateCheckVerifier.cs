namespace SLHomeBudgetManager.Updates;

internal static class UpdateCheckVerifier
{
    public static int Run()
    {
        var failures = 0;
        failures += Expect(VersionParser.TryParse("v0.1.9", out var v019) && v019 == new Version(0, 1, 9), "parse v0.1.9");
        failures += Expect(VersionParser.TryParse("0.1.10", out var v0110) && v0110 == new Version(0, 1, 10), "parse 0.1.10");
        failures += Expect(VersionParser.TryParse("v0.1.10+abc1234", out var v0110Meta) && v0110Meta == new Version(0, 1, 10), "parse informational suffix");
        failures += Expect(VersionParser.IsNewer(v0110, v019), "0.1.10 > 0.1.9");
        failures += Expect(!VersionParser.IsNewer(v019, v0110), "0.1.9 is not newer than 0.1.10");
        failures += Expect(!VersionParser.IsNewer(v019, v019), "equal versions are not newer");
        failures += Expect(!VersionParser.TryParse("not-a-version", out _), "reject invalid version");

        const string json = """
            {
              "tag_name": "v0.1.10",
              "name": "SL Home Budget Manager 0.1.10",
              "html_url": "https://github.com/codeowl1/SLHomeBudgetManager/releases/tag/v0.1.10",
              "body": "## What's Changed\n* Soften dashboard totals",
              "published_at": "2026-12-28T04:59:30Z",
              "assets": [
                {
                  "name": "SLHomeBudgetManager-Setup-0.1.10-win-x64.exe",
                  "browser_download_url": "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/SLHomeBudgetManager-Setup-0.1.10-win-x64.exe"
                },
                {
                  "name": "SHA256SUMS.txt",
                  "browser_download_url": "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/SHA256SUMS.txt"
                }
              ]
            }
            """;

        var release = UpdateChecker.ParseReleaseJson(json);
        failures += Expect(release is not null, "deserialize release");
        failures += Expect(release?.TagName == "v0.1.10", "tag_name");
        failures += Expect(release?.Name == "SL Home Budget Manager 0.1.10", "name");
        failures += Expect(release?.HtmlUrl == "https://github.com/codeowl1/SLHomeBudgetManager/releases/tag/v0.1.10", "html_url");
        failures += Expect(release?.Body == "## What's Changed\n* Soften dashboard totals", "body");
        failures += Expect(release?.PublishedAt == "2026-12-28T04:59:30Z", "published_at");
        failures += Expect(release?.Assets is { Length: 2 }, "assets length");
        failures += Expect(release?.Assets?[0].Name == "SLHomeBudgetManager-Setup-0.1.10-win-x64.exe", "asset name");
        failures += VerifyInstallAssets(release);
        failures += Expect(ReleaseNotesFormatter.ToDisplayText(null) == ReleaseNotesFormatter.EmptyFallback, "empty notes fallback");
        failures += Expect(ReleaseNotesFormatter.ToDisplayText("## What's Changed\n* Soften dashboard totals") == "What's Changed\n• Soften dashboard totals", "plain-text notes");
        failures += Expect(ReleaseNotesFormatter.FormatPublishedAt("2026-12-28T04:59:30Z") == "Published 28 December 2026", "published date");

        var newer = UpdateChecker.Evaluate(release, new Version(0, 1, 9));
        failures += Expect(newer.Status == UpdateCheckStatus.UpdateAvailable, "newer release is detected");
        failures += Expect(newer.LatestDisplay == "v0.1.10", "latest display");

        var current = UpdateChecker.Evaluate(release, new Version(0, 1, 10));
        failures += Expect(current.Status == UpdateCheckStatus.UpToDate, "matching release is up to date");

        var olderRemote = UpdateChecker.ParseReleaseJson("""{"tag_name":"v0.1.9","name":"old","html_url":"https://example.invalid","assets":[]}""");
        var upToDate = UpdateChecker.Evaluate(olderRemote, new Version(0, 1, 10));
        failures += Expect(upToDate.Status == UpdateCheckStatus.UpToDate, "older remote release is not an update");

        failures += UpdateInstallVerifier.Run();

        if (failures == 0)
        {
            Console.WriteLine("Update checker verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " update checker verification check(s) failed.");
        return 1;
    }

    private static int VerifyInstallAssets(GitHubRelease? release)
    {
        var failures = 0;
        var selected = ReleaseAssetSelector.Select(release);
        failures += Expect(selected.Installer?.Name == "SLHomeBudgetManager-Setup-0.1.10-win-x64.exe", "select windows installer asset");
        failures += Expect(selected.Checksums?.Name == "SHA256SUMS.txt", "select SHA256SUMS asset");
        failures += Expect(ReleaseAssetSelector.IsWindowsInstallerName("SLHomeBudgetManager-Setup-0.1.8-win-x64.exe"), "installer name pattern");
        failures += Expect(AppInstanceMutex.Name == "SLHomeBudgetManager_SingleInstance", "app mutex name stays stable for the installer");
        failures += Expect(AppInstanceMutex.LocalName == @"Local\SLHomeBudgetManager_SingleInstance", "local app mutex name stays stable for the installer");
        failures += Expect(!ReleaseAssetSelector.IsWindowsInstallerName("SLHomeBudgetManager.exe"), "reject non-setup exe");
        failures += Expect(ReleaseAssetSelector.IsAllowedDownloadUrl("https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/SHA256SUMS.txt"), "allow github.com https");
        failures += Expect(ReleaseAssetSelector.IsAllowedDownloadUrl("https://objects.githubusercontent.com/github-production-release-asset/file"), "allow objects.githubusercontent.com");
        failures += Expect(ReleaseAssetSelector.IsAllowedDownloadUrl("https://release-assets.githubusercontent.com/github-production-release-asset/file"), "allow release-assets.githubusercontent.com");
        failures += Expect(!ReleaseAssetSelector.IsAllowedDownloadUrl("http://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/SHA256SUMS.txt"), "reject http download");
        failures += Expect(!ReleaseAssetSelector.IsAllowedDownloadUrl("https://example.invalid/SHA256SUMS.txt"), "reject untrusted host");

        var tempPath = Path.Combine(Path.GetTempPath(), "slhbm-sha256-verify.bin");
        try
        {
            File.WriteAllBytes(tempPath, "sl-home-budget-update"u8.ToArray());
            var hash = ReleaseAssetSelector.ComputeSha256Hex(tempPath);
            var sums = hash + "  SLHomeBudgetManager-Setup-0.1.10-win-x64.exe\n";
            failures += Expect(ReleaseAssetSelector.TryGetExpectedHash(sums, "SLHomeBudgetManager-Setup-0.1.10-win-x64.exe", out var expected) && expected == hash, "parse SHA256SUMS line");
            failures += Expect(ReleaseAssetSelector.FileMatchesHash(tempPath, hash), "matching SHA-256 hash");
            failures += Expect(!ReleaseAssetSelector.FileMatchesHash(tempPath, new string('0', 64)), "mismatched SHA-256 hash");
            failures += Expect(!ReleaseAssetSelector.TryGetExpectedHash(sums, "other.exe", out _), "missing SHA256SUMS filename");
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        return failures;
    }

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }
}
