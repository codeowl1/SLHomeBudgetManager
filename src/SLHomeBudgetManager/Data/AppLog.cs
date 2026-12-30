using System.Globalization;
using System.Text;

namespace SLHomeBudgetManager.Data;

internal static class AppLog
{
    public const string FileName = "app.log";
    public const string PreviousFileName = "app.log.1";
    public const long MaxBytes = 1_000_000;

    private static readonly object Gate = new();
    private static string? _directoryOverride;

    public static string DirectoryPath
        => _directoryOverride
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SLHomeBudgetManager",
                "logs");

    public static string FilePath => Path.Combine(DirectoryPath, FileName);

    public static string PreviousFilePath => Path.Combine(DirectoryPath, PreviousFileName);

    public static IDisposable OverrideDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        lock (Gate)
        {
            var previous = _directoryOverride;
            _directoryOverride = directory;
            return new DirectoryOverrideScope(previous);
        }
    }

    public static void Info(string message) => Write("INFO", message, exception: null);

    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    public static string SuggestedSaveFileName(DateTime? now = null)
        => "SLHomeBudgetManager-log-" + (now ?? DateTime.Now).ToString("yyyy-MM-dd-HHmm") + ".txt";

    public static string ReadAll()
    {
        lock (Gate)
        {
            try
            {
                var builder = new StringBuilder();
                AppendFile(builder, PreviousFilePath);
                AppendFile(builder, FilePath);
                return builder.ToString();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return "Could not read the log file.";
            }
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            TryDelete(FilePath);
            TryDelete(PreviousFilePath);
        }
    }

    private static void Write(string level, string message, Exception? exception)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                RollIfNeeded();

                var builder = new StringBuilder();
                builder.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
                builder.Append(' ');
                builder.Append(level);
                builder.Append(' ');
                builder.Append(message.ReplaceLineEndings(" "));
                builder.AppendLine();

                if (exception is not null)
                {
                    builder.Append(exception.GetType().FullName);
                    builder.Append(": ");
                    builder.AppendLine(exception.Message);
                    if (!string.IsNullOrWhiteSpace(exception.StackTrace))
                    {
                        builder.AppendLine(exception.StackTrace);
                    }

                    if (exception.InnerException is not null)
                    {
                        builder.Append("Inner ");
                        builder.Append(exception.InnerException.GetType().FullName);
                        builder.Append(": ");
                        builder.AppendLine(exception.InnerException.Message);
                        if (!string.IsNullOrWhiteSpace(exception.InnerException.StackTrace))
                        {
                            builder.AppendLine(exception.InnerException.StackTrace);
                        }
                    }
                }

                File.AppendAllText(FilePath, builder.ToString());
                RollIfNeeded();
            }
            catch (Exception)
            {
                // Logging must never break updates, sync, or the UI.
            }
        }
    }

    private static void RollIfNeeded()
    {
        if (!File.Exists(FilePath))
        {
            return;
        }

        var length = new FileInfo(FilePath).Length;
        if (length < MaxBytes)
        {
            return;
        }

        TryDelete(PreviousFilePath);
        File.Move(FilePath, PreviousFilePath);
    }

    private static void AppendFile(StringBuilder builder, string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var text = File.ReadAllText(path);
        if (text.Length == 0)
        {
            return;
        }

        builder.Append(text);
        if (!text.EndsWith('\n'))
        {
            builder.AppendLine();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Best-effort cleanup when rolling or clearing the log.
        }
    }

    private sealed class DirectoryOverrideScope : IDisposable
    {
        private readonly string? _previous;
        private bool _disposed;

        public DirectoryOverrideScope(string? previous)
        {
            _previous = previous;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            lock (Gate)
            {
                _directoryOverride = _previous;
                _disposed = true;
            }
        }
    }
}
