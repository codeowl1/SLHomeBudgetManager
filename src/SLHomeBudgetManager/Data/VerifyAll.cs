using System.Diagnostics;
using System.Reflection;

namespace SLHomeBudgetManager.Data;

internal static class VerifyAll
{
    public static int Run()
    {
        var failures = 0;
        failures += ExpectCatalogComplete();

        var results = new List<(string Flag, bool Passed)>();
        for (var i = 0; i < VerifierCatalog.All.Length; i++)
        {
            var entry = VerifierCatalog.All[i];
            Console.WriteLine();
            Console.WriteLine("=== " + entry.Flag + " ===");
            var passed = false;
            try
            {
                passed = RunIsolated(entry.Flag) == 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL " + entry.Flag + " crashed: " + ex);
            }

            results.Add((entry.Flag, passed));
            if (!passed)
            {
                failures++;
            }
        }

        Console.WriteLine();
        Console.WriteLine("Verifier summary");
        for (var i = 0; i < results.Count; i++)
        {
            Console.WriteLine((results[i].Passed ? "PASS " : "FAIL ") + results[i].Flag);
        }

        var passedCount = 0;
        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Passed)
            {
                passedCount++;
            }
        }

        Console.WriteLine(passedCount + " passed, " + (results.Count - passedCount) + " failed, " + results.Count + " total.");
        if (failures == 0)
        {
            Console.WriteLine("All verifiers passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " verifier run(s) failed.");
        return 1;
    }

    private static int RunIsolated(string flag)
    {
        var start = CreateStartInfo(flag);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start verifier process for " + flag);
        process.WaitForExit();
        return process.ExitCode;
    }

    private static ProcessStartInfo CreateStartInfo(string flag)
    {
        var processPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not resolve the current process path.");
        var start = new ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false
        };

        if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = processPath;
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add(flag);
            return start;
        }

        start.FileName = processPath;
        start.ArgumentList.Add(flag);
        return start;
    }

    private static int ExpectCatalogComplete()
    {
        var failures = 0;
        if (VerifierCatalog.All.Length != VerifierCatalog.RequiredFlags.Length)
        {
            Console.Error.WriteLine("FAIL verifier catalog length does not match the required flag list");
            failures++;
        }

        for (var i = 0; i < VerifierCatalog.RequiredFlags.Length; i++)
        {
            var required = VerifierCatalog.RequiredFlags[i];
            var found = false;
            for (var j = 0; j < VerifierCatalog.All.Length; j++)
            {
                if (string.Equals(VerifierCatalog.All[j].Flag, required, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                Console.Error.WriteLine("FAIL required verifier is missing from --verify-all: " + required);
                failures++;
            }
        }

        return failures;
    }
}
