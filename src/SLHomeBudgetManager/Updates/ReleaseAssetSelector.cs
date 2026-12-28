using System.Security.Cryptography;

namespace SLHomeBudgetManager.Updates;

internal sealed class SelectedReleaseAssets
{
    public GitHubReleaseAsset? Installer { get; init; }

    public GitHubReleaseAsset? Checksums { get; init; }
}

internal static class ReleaseAssetSelector
{
    public const string InstallerPrefix = "SLHomeBudgetManager-Setup-";
    public const string InstallerSuffix = "-win-x64.exe";
    public const string ChecksumsFileName = "SHA256SUMS.txt";

    public static SelectedReleaseAssets Select(GitHubRelease? release)
    {
        GitHubReleaseAsset? installer = null;
        GitHubReleaseAsset? checksums = null;
        var assets = release?.Assets;
        if (assets is null)
        {
            return new SelectedReleaseAssets();
        }

        for (var i = 0; i < assets.Length; i++)
        {
            var asset = assets[i];
            if (installer is null && IsWindowsInstallerName(asset.Name))
            {
                installer = asset;
            }
            else if (checksums is null && IsChecksumsName(asset.Name))
            {
                checksums = asset;
            }
        }

        return new SelectedReleaseAssets
        {
            Installer = installer,
            Checksums = checksums
        };
    }

    public static bool IsWindowsInstallerName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var fileName = Path.GetFileName(name.Trim());
        return fileName.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase)
            && fileName.EndsWith(InstallerSuffix, StringComparison.OrdinalIgnoreCase)
            && fileName.Length > InstallerPrefix.Length + InstallerSuffix.Length;
    }

    public static bool IsChecksumsName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return string.Equals(Path.GetFileName(name.Trim()), ChecksumsFileName, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsAllowedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return IsAllowedHost(uri.Host);
    }

    public static bool IsAllowedHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryGetExpectedHash(string? sumsText, string fileName, out string hash)
    {
        hash = string.Empty;
        if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var expectedName = Path.GetFileName(fileName.Trim());
        using var reader = new StringReader(sumsText);
        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (!TryParseSumsLine(line, out var lineHash, out var lineName))
            {
                continue;
            }

            if (string.Equals(Path.GetFileName(lineName), expectedName, StringComparison.OrdinalIgnoreCase))
            {
                hash = lineHash;
                return true;
            }
        }

        return false;
    }

    public static string ComputeSha256Hex(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool FileMatchesHash(string filePath, string expectedHash)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(expectedHash) || !File.Exists(filePath))
        {
            return false;
        }

        var actual = ComputeSha256Hex(filePath);
        return string.Equals(actual, expectedHash.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseSumsLine(string line, out string hash, out string fileName)
    {
        hash = string.Empty;
        fileName = string.Empty;

        var separator = line.IndexOfAny([' ', '\t']);
        if (separator <= 0)
        {
            return false;
        }

        var candidateHash = line[..separator].Trim();
        if (!IsSha256Hex(candidateHash))
        {
            return false;
        }

        var remainder = line[separator..].Trim();
        if (remainder.StartsWith('*'))
        {
            remainder = remainder[1..].Trim();
        }

        if (remainder.Length == 0)
        {
            return false;
        }

        hash = candidateHash.ToLowerInvariant();
        fileName = remainder;
        return true;
    }

    private static bool IsSha256Hex(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsAsciiHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }
}
