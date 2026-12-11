using System.Diagnostics;

namespace CooldownClicker;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "MinecraftCooldownClicker.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Cooldown Clicker is already running.", "Cooldown Clicker",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#pragma warning disable WFO5001 // follows the Windows light/dark setting
        Application.SetColorMode(SystemColorMode.System);
#pragma warning restore WFO5001

        Native.timeBeginPeriod(1); // 1 ms timer resolution for precise waits
        try
        {
            using (var p = Process.GetCurrentProcess())
                p.PriorityClass = ProcessPriorityClass.High;

            Application.Run(new MainForm());
        }
        finally
        {
            Native.timeEndPeriod(1);
        }
    }
}
