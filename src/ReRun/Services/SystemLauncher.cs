using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using ReRun.Interop;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>
/// Starts programs un-elevated (through the desktop shell, since ReRun runs as administrator)
/// and starts services through the Service Control Manager.
/// </summary>
public sealed class SystemLauncher : ILauncher
{
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

    public void LaunchProgram(ClosedItem item)
    {
        string file;
        string args = item.Arguments ?? "";
        string dir = item.WorkingDirectory ?? "";

        if (!string.IsNullOrEmpty(item.Aumid))
        {
            // Packaged (Store) apps cannot be started from their exe; use their AppUserModelID.
            file = @"shell:AppsFolder\" + item.Aumid;
            args = "";
            dir = "";
        }
        else
        {
            if (string.IsNullOrEmpty(item.ExePath) || !File.Exists(item.ExePath))
                throw new FileNotFoundException("Executable not found.", item.ExePath);
            file = item.ExePath;

            // A tray or background program started without its usual sign-in flag
            // (such as --minimized) would think the user opened it and show its window.
            if (item.Kind == ItemKind.BackgroundProcess && string.IsNullOrWhiteSpace(args))
                args = AutostartLookup.FindArguments(item.ExePath) ?? "";
        }

        // Minimized or tray programs come back minimized and without taking the focus.
        int showCmd = item.StartQuietly ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNORMAL;

        Exception? shellError = null;
        RunOnStaThread(() =>
        {
            try { ShellExecuteUnelevated(file, args, dir, showCmd); }
            catch (Exception ex) { shellError = ex; }
        });

        if (shellError is not null)
        {
            // Fallback: start it directly (it will inherit ReRun's elevation).
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = true };
            if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
            if (item.StartQuietly) psi.WindowStyle = ProcessWindowStyle.Minimized;
            Process.Start(psi);
        }

        // Many programs ignore the requested window state; minimize what they open anyway.
        if (item.StartQuietly)
            QuietWindowGuard.Watch(item);
    }

    public void StartService(string serviceName)
    {
        using var sc = new ServiceController(serviceName);
        if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
            return;
        sc.Start();
        sc.WaitForStatus(ServiceControllerStatus.Running, ServiceTimeout);
    }

    /// <summary>
    /// Asks explorer.exe to run the program via IShellDispatch2.ShellExecute, so it inherits
    /// the shell's (non-elevated) token. See Raymond Chen, "How can I launch an unelevated
    /// process from my elevated process".
    /// </summary>
    private static void ShellExecuteUnelevated(string file, string args, string dir, int showCmd)
    {
        const int SWC_DESKTOP = 8;
        const int SWFO_NEEDDISPATCH = 1;
        const uint SVGIO_BACKGROUND = 0;
        var SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        var IID_IShellBrowser = typeof(IShellBrowser).GUID;
        var IID_IDispatch = new Guid("00020400-0000-0000-C000-000000000046");

        var shellWindowsType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), throwOnError: true)!;
        object shellWindowsObj = Activator.CreateInstance(shellWindowsType)!;
        try
        {
            var shellWindows = (IShellWindows)shellWindowsObj;
            object loc = 0; // CSIDL_DESKTOP
            object root = Type.Missing;
            object desktop = shellWindows.FindWindowSW(ref loc, ref root, SWC_DESKTOP, out _, SWFO_NEEDDISPATCH)
                ?? throw new InvalidOperationException("Desktop shell window not found.");

            var sp = (Interop.IServiceProvider)desktop;
            int hr = sp.QueryService(ref SID_STopLevelBrowser, ref IID_IShellBrowser, out object browserObj);
            Marshal.ThrowExceptionForHR(hr);

            var browser = (IShellBrowser)browserObj;
            var view = browser.QueryActiveShellView();
            dynamic folderView = view.GetItemObject(SVGIO_BACKGROUND, ref IID_IDispatch);
            dynamic shellDispatch = folderView.Application;
            shellDispatch.ShellExecute(file, args, dir, "open", showCmd);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shellWindowsObj);
        }
    }

    private static void RunOnStaThread(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }
}
