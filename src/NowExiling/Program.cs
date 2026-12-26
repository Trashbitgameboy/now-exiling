namespace NowExiling;

internal static class Program
{
    // STA ist nötig, damit die Zwischenablage gelesen werden kann.
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "now-exiling", out var first);
        if (!first)
        {
            // Nach einem Update läuft die alte Version noch einen Moment.
            if (!args.Contains(Updater.RestartArgument)) return;
            try { if (!mutex.WaitOne(TimeSpan.FromSeconds(15))) return; }
            catch (AbandonedMutexException) { } // Die alte Version ist beendet, der Mutex gehört jetzt uns.
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrayApp());
    }
}
