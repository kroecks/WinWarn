using System;
using System.Threading;
using System.Windows.Forms;

namespace WinWarn;

static class Program
{
    [STAThread]
    static void Main()
    {
        // Only one WinWarn per user session. A second copy would also misread the
        // first copy's session file as a crash.
        using var mutex = new Mutex(true, @"Local\WinWarn.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show("WinWarn is already running. Look for its icon in the system tray.",
                "WinWarn", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new WinWarnApp());
    }
}
