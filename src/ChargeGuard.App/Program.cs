namespace ChargeGuard.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\ChargeGuard.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("ChargeGuard is already running (look for the battery icon near the clock).", "ChargeGuard");
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
