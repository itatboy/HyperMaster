using System;
using System.Threading;
using System.Windows.Forms;

namespace HyperMaster
{
    /// <summary>单文件原生 WinForms 入口：无浏览器、无网页、无本地 HTTP 服务。</summary>
    internal static class Program
    {
        private const string MutexName = "Local\\HyperMaster.App";

        [STAThread]
        private static int Main(string[] args)
        {
            // UAC 提权工作进程：由主进程按需以 runas 拉起，结果通过 JSON 文件回传
            if (args.Length >= 1 && args[0] == "--worker")
                return Usbipd.RunWorker(args);
            if (args.Length >= 1 && args[0] == "--install-worker")
                return Usbipd.RunInstallWorker(args);

            using (var mutex = new Mutex(true, MutexName, out bool created))
            {
                if (!created) return 0; // 已有实例运行中
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                return 0;
            }
        }
    }
}
