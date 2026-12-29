using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SLHomeBudgetManager.Sync;

internal static class TokenProtector
{
    public static ITokenProtector CreateDefault()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsDpapiTokenProtector();
        }

        return new LocalFileKeyTokenProtector(DefaultKeyPath);
    }

    public static string DefaultDirectory
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SLHomeBudgetManager");

    public static string DefaultTokenPath => Path.Combine(DefaultDirectory, "drive-token.bin");

    public static string DefaultKeyPath => Path.Combine(DefaultDirectory, "drive-token.key");
}

internal sealed class LocalFileKeyTokenProtector : ITokenProtector
{
    private readonly string _keyPath;

    public LocalFileKeyTokenProtector(string keyPath)
    {
        _keyPath = keyPath;
    }

    public byte[] Protect(byte[] plaintext)
    {
        var key = LoadOrCreateKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        var packed = new byte[nonce.Length + tag.Length + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, packed, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, packed, nonce.Length, tag.Length);
        Buffer.BlockCopy(ciphertext, 0, packed, nonce.Length + tag.Length, ciphertext.Length);
        return packed;
    }

    public byte[] Unprotect(byte[] ciphertext)
    {
        if (ciphertext.Length < 28)
        {
            throw new CryptographicException("The stored token is truncated.");
        }

        var key = LoadOrCreateKey();
        var nonce = ciphertext.AsSpan(0, 12);
        var tag = ciphertext.AsSpan(12, 16);
        var payload = ciphertext.AsSpan(28);
        var plaintext = new byte[payload.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, payload, tag, plaintext);
        return plaintext;
    }

    private byte[] LoadOrCreateKey()
    {
        var directory = Path.GetDirectoryName(_keyPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(_keyPath))
        {
            return File.ReadAllBytes(_keyPath);
        }

        var key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(_keyPath, key);
        TryRestrictPermissions(_keyPath);
        return key;
    }

    private static void TryRestrictPermissions(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        catch (Exception)
        {
        }
    }
}

internal sealed class WindowsDpapiTokenProtector : ITokenProtector
{
    public byte[] Protect(byte[] plaintext) => CryptProtect(plaintext, protect: true);

    public byte[] Unprotect(byte[] ciphertext) => CryptProtect(ciphertext, protect: false);

    private static byte[] CryptProtect(byte[] input, bool protect)
    {
        var inputBlob = new DataBlob();
        var outputBlob = new DataBlob();
        var entropyBlob = new DataBlob();
        var inputPtr = Marshal.AllocHGlobal(input.Length);
        var entropyBytes = Encoding.UTF8.GetBytes("SLHomeBudgetManager.DriveToken");
        var entropyPtr = Marshal.AllocHGlobal(entropyBytes.Length);
        try
        {
            Marshal.Copy(input, 0, inputPtr, input.Length);
            Marshal.Copy(entropyBytes, 0, entropyPtr, entropyBytes.Length);
            inputBlob.cbData = input.Length;
            inputBlob.pbData = inputPtr;
            entropyBlob.cbData = entropyBytes.Length;
            entropyBlob.pbData = entropyPtr;

            var ok = protect
                ? CryptProtectData(ref inputBlob, "SLHomeBudgetManager", ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0, ref outputBlob)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0, ref outputBlob);
            if (!ok)
            {
                throw new InvalidOperationException("Windows could not protect the Google Drive token.");
            }

            var output = new byte[outputBlob.cbData];
            Marshal.Copy(outputBlob.pbData, output, 0, outputBlob.cbData);
            return output;
        }
        finally
        {
            Marshal.FreeHGlobal(inputPtr);
            Marshal.FreeHGlobal(entropyPtr);
            if (outputBlob.pbData != IntPtr.Zero)
            {
                LocalFree(outputBlob.pbData);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string szDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}

internal sealed class DriveTokenStore
{
    private readonly string _path;
    private readonly ITokenProtector _protector;

    public DriveTokenStore(string path, ITokenProtector protector)
    {
        _path = path;
        _protector = protector;
    }

    public static DriveTokenStore CreateDefault()
        => new(TokenProtector.DefaultTokenPath, TokenProtector.CreateDefault());

    public void Save(string refreshToken)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var protectedBytes = _protector.Protect(Encoding.UTF8.GetBytes(refreshToken));
        File.WriteAllBytes(_path, protectedBytes);
    }

    public string? TryLoad()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            var plaintext = _protector.Unprotect(File.ReadAllBytes(_path));
            var token = Encoding.UTF8.GetString(plaintext);
            return string.IsNullOrWhiteSpace(token) ? null : token;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
        catch (Exception)
        {
        }
    }
}
