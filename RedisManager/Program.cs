using System.Windows.Forms;
using RedisManager.UI;

namespace RedisManager;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // Never just vanish: an unexpected error is shown, and the window
        // stays usable where it can.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorDialog.ShowUnexpected(null, e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ErrorDialog.ShowUnexpected(null, e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject)));
        TaskScheduler.UnobservedTaskException += (_, e) => e.SetObserved();

        Application.Run(new MainForm());
    }
}
