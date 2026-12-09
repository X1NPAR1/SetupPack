using System.IO;
using System.Text;

namespace SetupPack.App;

/// <summary>One running copy per user session; a second launch brings the first window to the front.</summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\SetupPack.SingleInstance";
    private const string EventName = @"Local\SetupPack.Show";
    private static Mutex? _mutex;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
        return created;
    }

    public static bool IsRunning()
    {
        try
        {
            if (Mutex.TryOpenExisting(MutexName, out var m))
            {
                m.Dispose();
                return true;
            }

            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // exists but owned by the elevated copy
        }
    }

    public static void SignalExisting()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(EventName);
            ev.Set();
            return;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        // Fallback across integrity levels: restore the existing window directly.
        var hwnd = FindWindow(null, "SetupPack");
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, 9); // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? cls, string title);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    public static void ListenForShow(Action show)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        var t = new Thread(() =>
        {
            while (ev.WaitOne())
            {
                show();
            }
        })
        { IsBackground = true, Name = "SetupPack.ShowListener" };
        t.Start();
    }
}

/// <summary>Plain-text daily log in %LOCALAPPDATA%\SetupPack\logs, kept for 14 days. Never throws.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SetupPack", "logs");

    public static string CurrentFile => Path.Combine(Dir, $"setuppack-{DateTime.Now:yyyyMMdd}.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    public static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(CurrentFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Deletes log files older than <paramref name="days"/> days.</summary>
    public static int Prune(int days = 14)
    {
        var n = 0;
        try
        {
            if (!Directory.Exists(Dir))
            {
                return 0;
            }

            foreach (var f in new DirectoryInfo(Dir).GetFiles("setuppack-*.log").Where(f => f.LastWriteTime < DateTime.Now.AddDays(-days)))
            {
                f.Delete();
                n++;
            }
        }
        catch (IOException)
        {
        }

        return n;
    }
}
