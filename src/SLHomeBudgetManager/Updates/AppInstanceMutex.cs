using System.Runtime.InteropServices;

namespace SLHomeBudgetManager.Updates;

internal static class AppInstanceMutex
{
    public const string Name = "SLHomeBudgetManager_SingleInstance";
    public const string LocalName = @"Local\SLHomeBudgetManager_SingleInstance";

    private static Mutex? _sessionMutex;
    private static Mutex? _localMutex;

    public static void Acquire()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _sessionMutex = CreateHeldMutex(Name);
        _localMutex = CreateHeldMutex(LocalName);
        RegisterRestart();
    }

    private static Mutex CreateHeldMutex(string name)
    {
        var mutex = new Mutex(initiallyOwned: true, name, out var createdNew);
        if (!createdNew)
        {
            try
            {
                mutex.WaitOne(TimeSpan.Zero);
            }
            catch (AbandonedMutexException)
            {
                // The previous instance exited without releasing the mutex.
            }
        }

        return mutex;
    }

    private static void RegisterRestart()
    {
        try
        {
            RegisterApplicationRestart(null, 0);
        }
        catch (Exception)
        {
            // Restart Manager registration is best-effort; install can still replace the binary.
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterApplicationRestart(string? commandLine, int flags);
}
