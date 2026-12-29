using System.Security.Cryptography;
using System.Text;

namespace SLHomeBudgetManager.Sync.OAuth;

internal static class Pkce
{
    public static string CreateVerifier()
        => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string CreateChallenge(string verifier)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64Url(hash);
    }

    public static string CreateState()
        => Base64Url(RandomNumberGenerator.GetBytes(16));

    public static string Base64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
