using System.Text;
using ReRun.Interop;

namespace ReRun.Services;

/// <summary>Finds the visible, user-facing top-level windows of every process.</summary>
public static class WindowEnumerator
{
    private const string UwpFrameClass = "ApplicationFrameWindow";
    private const string UwpCoreClass = "Windows.UI.Core.CoreWindow";

    /// <summary>Maps process id → top-level windows that should receive WM_CLOSE.</summary>
    public static Dictionary<int, List<IntPtr>> GetAppWindows()
    {
        var map = new Dictionary<int, List<IntPtr>>();

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!IsAppWindow(hwnd, out string className))
                return true;

            NativeMethods.GetWindowThreadProcessId(hwnd, out int pid);
            Add(map, pid, hwnd);

            // Store (UWP) apps are hosted inside ApplicationFrameHost; the real app process owns a child CoreWindow.
            if (className == UwpFrameClass)
            {
                NativeMethods.EnumChildWindows(hwnd, (child, _) =>
                {
                    if (GetClassName(child) == UwpCoreClass)
                    {
                        NativeMethods.GetWindowThreadProcessId(child, out int childPid);
                        if (childPid != pid)
                            Add(map, childPid, hwnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            return true;
        }, IntPtr.Zero);

        return map;
    }

    private static bool IsAppWindow(IntPtr hwnd, out string className)
    {
        className = "";
        if (!NativeMethods.IsWindowVisible(hwnd))
            return false;
        if (NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero)
            return false;
        long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
            return false;
        if (NativeMethods.GetWindowTextLength(hwnd) == 0)
            return false;

        className = GetClassName(hwnd);

        // Cloaked windows are invisible to the user (suspended Store apps, hidden shell windows).
        // Windows on other virtual desktops are shell-cloaked; keep those unless they are UWP frames.
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            if (cloaked != NativeMethods.DWM_CLOAKED_SHELL || className == UwpFrameClass)
                return false;
        }
        return true;
    }

    private static string GetClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static void Add(Dictionary<int, List<IntPtr>> map, int pid, IntPtr hwnd)
    {
        if (!map.TryGetValue(pid, out var list))
            map[pid] = list = [];
        if (!list.Contains(hwnd))
            list.Add(hwnd);
    }
}
