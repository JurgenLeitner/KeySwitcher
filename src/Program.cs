namespace KeySwitcher;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool justUpdated = Updater.WasJustUpdated(args);

        using var mutex = new Mutex(true, @"Local\KeySwitcher.SingleInstance", out bool owned);
        if (!owned && justUpdated)
        {
            // Started by the updater: the old version is still closing. Wait for it.
            try { owned = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { owned = true; }
        }
        if (!owned)
        {
            MessageBox.Show("Key Switcher is already running in the system tray.", "Key Switcher",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Error(e.Exception, "UI thread");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error(e.ExceptionObject as Exception, "unhandled");

        Updater.CleanupAfterUpdate();
        try
        {
            Application.Run(new TrayApp(justUpdated));
        }
        finally
        {
            mutex.ReleaseMutex(); // let an updated copy start right away
        }
    }
}
