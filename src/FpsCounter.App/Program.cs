namespace FpsCounter.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(initiallyOwned: true, "FpsCounter.Singleton", out bool first);
        if (!first) return; // already running

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write($"Unexpected error: {e.Exception.GetType().Name}: {e.Exception.Message}");

        Log.Write("FPS Counter started.");
        using var app = new TrayApp();
        Application.Run(app);
        Log.Write("FPS Counter closed.");
    }
}
