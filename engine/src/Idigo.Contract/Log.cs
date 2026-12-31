namespace Idigo.Contract;

/// <summary>
/// One text file a day, kept for a week. Never write file names, paths, recognised text or searches
/// here. Use item ids. That is also why the message of an exception is left out: it often has a path.
/// </summary>
public static class Log
{
    static readonly Lock writing = new();
    static AppFolder? folder;
    static string source = "engine";

    public static void Open(AppFolder app, string name)
    {
        Directory.CreateDirectory(app.Logs);
        foreach (var old in Directory.EnumerateFiles(app.Logs, "*.log").Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)))
            app.Delete(old);
        (folder, source) = (app, name);
    }

    public static void Write(string message)
    {
        if (folder is null) return;
        lock (writing)
        {
            try
            {
                // The engine and the indexer write to files of their own, so neither waits for the other.
                File.AppendAllText(Path.Combine(folder.Logs, $"{DateTime.Now:yyyy-MM-dd}-{source}.log"), $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // A full disk must not stop the app from working.
            }
        }
    }

    public static void Error(string where, Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
            Write($"ERROR in {where}: {e.GetType().Name} 0x{e.HResult:X8}{Environment.NewLine}{e.StackTrace}");
    }
}
