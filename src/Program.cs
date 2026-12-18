namespace KeySwitcher;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\KeySwitcher.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Key Switcher is already running in the system tray.", "Key Switcher",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Error(e.Exception, "UI thread");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error(e.ExceptionObject as Exception, "unhandled");

        Application.Run(new TrayApp());
        GC.KeepAlive(mutex);
    }
}
