using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenWithCleaner;

internal static class Program
{
    private static readonly System.Threading.Mutex _mutex =
        new System.Threading.Mutex(true, "OpenWithCleaner_SingleInstance");

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    [STAThread]
    private static void Main()
    {
        if (!_mutex.WaitOne(TimeSpan.Zero, true))
        {
            // Another instance is running — activate its window
            var hWnd = FindWindow(null, "OpenWithCleaner");
            if (hWnd != IntPtr.Zero)
            {
                ShowWindow(hWnd, SW_RESTORE); // restore if minimized
                SetForegroundWindow(hWnd);    // bring to front
            }
            return;
        }

        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
        finally
        {
            _mutex.ReleaseMutex();
        }
    }
}
