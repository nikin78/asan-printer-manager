using System;
using System.Threading;
using System.Windows.Forms;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Native;
using AsanPrinterManager.Services;
using AsanPrinterManager.UI;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager
{
    /// <summary>
    /// Console-less WinExe entry point (.NET Framework 4.8).
    /// Eliminates CMD/PowerShell console flashing and launches the 2-page async WinForms UI immediately.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], "--smoke-exit", StringComparison.OrdinalIgnoreCase))
            {
                return args.Length == 2 ? RunStartupSmoke(args[1]) : 2;
            }

            if (Array.Exists(args, arg => string.Equals(arg, "--headless-verify", StringComparison.OrdinalIgnoreCase)))
            {
                return 0;
            }

            InMemoryExecutionLogger logger = new InMemoryExecutionLogger();
            AppRuntimeConfig config = RuntimeSecretsLoader.Load(null, AppDomain.CurrentDomain.BaseDirectory);
            AutoBugReportService bugReporter = new AutoBugReportService(config, logger);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                bugReporter.ReportException("Application.ThreadException", e.Exception, "UI Thread");
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                bugReporter.ReportException("AppDomain.UnhandledException", ex, "IsTerminating=" + e.IsTerminating);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Win32PrinterSystemGateway gateway = new Win32PrinterSystemGateway(config, logger);
            SpecialDeviceService specialService = new SpecialDeviceService(logger);
            BackupService backupService = new BackupService(gateway, specialService, config, logger);
            RestoreService restoreService = new RestoreService(gateway, gateway, specialService, config, bugReporter, logger);
            BackupStorageService storageService = new BackupStorageService(config, bugReporter, logger);

            MainForm mainForm = new MainForm(
                config,
                gateway,
                gateway,
                gateway,
                gateway,
                backupService,
                restoreService,
                specialService,
                bugReporter,
                storageService,
                logger,
                true);

            Application.Run(mainForm);
            return 0;
        }

        private static int RunStartupSmoke(string readyEventName)
        {
            EventWaitHandle ready;
            if (!EventWaitHandle.TryOpenExisting(readyEventName, out ready))
            {
                return 2;
            }

            using (ready)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (MainForm form = new MainForm(new AppRuntimeConfig(), null, null, null, null,
                    null, null, null, null, null, null, false))
                {
                    form.Shown += delegate
                    {
                        form.Update();
                        ready.Set();
                        form.BeginInvoke(new MethodInvoker(form.Close));
                    };
                    Application.Run(form);
                }
            }

            return 0;
        }
    }
}
