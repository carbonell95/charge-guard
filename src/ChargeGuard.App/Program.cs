namespace ChargeGuard.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--restore-defaults")) { Environment.ExitCode = CommandLine.RestoreDefaults(); return; }
        bool afterUpdate = args.Contains("--after-update");
        if (afterUpdate) Platform.Updater.CleanupOld();

        using var single = new Mutex(false, @"Local\ChargeGuard.SingleInstance");
        // After an update the old process may still be closing: wait for it.
        bool first = single.WaitOne(afterUpdate ? 15000 : 0);
        if (!first)
        {
            MessageBox.Show("ChargeGuard is already running (look for the battery icon near the clock).", "ChargeGuard");
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(afterUpdate));
        single.ReleaseMutex();
    }
}
