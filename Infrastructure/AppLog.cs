using System.Diagnostics;

namespace TweakPal.Infrastructure;

public static class AppLog
{
    private static readonly object Gate = new();

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TweakPal", "logs");

    public static string FilePath { get; private set; } = string.Empty;

    public static event Action<string>? LineWritten;

    static AppLog()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            FilePath = Path.Combine(Directory, $"app-{DateTime.Now:yyyyMMdd}.log");
        }
        catch
        {
            // Logging must never break the app.
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}";
        lock (Gate)
        {
            try
            {
                if (FilePath.Length > 0) File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch
            {
                // ignore
            }
        }

        Debug.WriteLine(line);
        try { LineWritten?.Invoke(line); } catch { /* ignore */ }
    }
}
