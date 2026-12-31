using System;

namespace Wimpeltal
{
    static class Program
    {
        public static string ExecutablePath => AppContext.BaseDirectory;

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            {
                if (eventArgs.ExceptionObject is Exception exception)
                    CrashReport.Record("Unhandled exception", exception);
            };

            try
            {
                using var mainWindow = MainWindow.Create(args);

                mainWindow?.Run();
            }
            catch (Exception ex)
            {
                CrashReport.Record("Startup or main loop", ex);
            }
        }
    }
}
