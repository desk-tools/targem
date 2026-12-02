using System.IO;

namespace Targem.Core;

/// <summary>Minimal error log in the settings folder. Never logs translated text or keys.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private const long MaxBytes = 512 * 1024;

    public static string FilePath => Path.Combine(SettingsStore.Folder, "targem.log");

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);
    public static void Info(string message) => Write("INFO", message, null);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > MaxBytes)
                    File.Move(FilePath, FilePath + ".old", overwrite: true);

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
                if (ex is not null) line += Environment.NewLine + "    " + ex.GetType().Name + ": " + ex.Message;
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Logging must never break the app.
        }
    }
}
