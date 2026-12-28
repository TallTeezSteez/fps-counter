namespace FpsCounter.App;

/// <summary>Small text log at %AppData%\FpsCounter\log.txt. Never throws.</summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static string? _last;

    public static string PathOnDisk =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FpsCounter", "log.txt");

    public static void Write(string message)
    {
        lock (Gate)
        {
            if (message == _last) return; // don't fill the log with the same line every few seconds
            _last = message;
            try
            {
                var path = PathOnDisk;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 200_000) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
