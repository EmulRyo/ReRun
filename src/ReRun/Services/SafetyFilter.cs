using System.IO;
using System.Text.RegularExpressions;

namespace ReRun.Services;

/// <summary>
/// Decides which processes and services are safe to show (and therefore close).
/// Anything critical for Windows, the shell, security or audio is hidden.
/// </summary>
public static partial class SafetyFilter
{
    private static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        // Kernel / session management
        "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit",
        "winlogon", "services", "lsass", "LsaIso", "lsm", "svchost", "fontdrvhost", "WUDFHost", "dwm",
        "conhost", "dllhost", "sihost", "taskhostw", "ctfmon", "audiodg", "spoolsv", "wlanext", "dasHost",
        "SgrmBroker", "unsecapp", "WmiPrvSE", "msdtc", "vmmem", "vmmemWSL", "vmcompute",
        // Shell / UI
        "explorer", "RuntimeBroker", "StartMenuExperienceHost", "ShellExperienceHost", "ShellHost",
        "SearchHost", "SearchApp", "SearchIndexer", "SearchProtocolHost", "SearchFilterHost", "TextInputHost",
        "ApplicationFrameHost", "SystemSettingsBroker", "LockApp", "LogonUI", "UserOOBEBroker",
        "Widgets", "WidgetService", "CrossDeviceResume", "ApplicationFrameWindow", "PhoneExperienceHost",
        "SecurityHealthSystray", "SecurityHealthService", "smartscreen", "consent", "AggregatorHost",
        "backgroundTaskHost", "CompPkgSrv", "MoUsoCoreWorker", "TiWorker", "TrustedInstaller",
        // Security
        "MsMpEng", "MpDefenderCoreService", "DefenderSessionHelper", "MpCmdRun", "MsMpEngCP", "NisSrv", "MsSense", "SenseCE", "SenseIR", "SenseNdr",
        // Accessibility / input
        "osk", "Magnify", "Narrator", "TabTip", "ChsIME", "IMEBroker",
        // The app itself
        "ReRun",
    };

    private static readonly HashSet<string> CriticalServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "Winmgmt", "EventLog", "EventSystem", "Audiosrv",
        "AudioEndpointBuilder", "Dhcp", "Dnscache", "nsi", "BFE", "mpssvc", "WinDefend", "WdNisSvc",
        "SecurityHealthService", "Sense", "MDCoreSvc", "CryptSvc", "Power", "ProfSvc", "Schedule", "SamSs", "PlugPlay",
        "gpsvc", "UserManager", "CoreMessagingRegistrar", "BrokerInfrastructure", "SystemEventsBroker",
        "StateRepository", "TimeBrokerSvc", "Wcmsvc", "WlanSvc", "netprofm", "NlaSvc", "LanmanWorkstation",
        "LanmanServer", "Themes", "ShellHWDetection", "KeyIso", "VaultSvc", "TokenBroker", "camsvc",
        "AppXSvc", "ClipSVC", "TrustedInstaller", "msiserver", "DeviceInstall", "DsmSvc", "DispBrokerDesktopSvc",
        "FontCache", "SENS", "Netman", "NcbService", "iphlpsvc", "WinHttpAutoProxySvc", "WpnService",
        "TextInputManagementService", "TabletInputService", "hidserv", "seclogon", "SgrmBroker",
        "VBoxSDS", "vmcompute", "vmms", "HvHost", "W32Time", "tzautoupdate", "LicenseManager", "sppsvc",
        "EFS", "BDESVC", "WinRM", "TermService", "UmRdpService", "SessionEnv", "Appinfo", "AppIDSvc",
        "wscsvc", "mpsdrv", "DeviceAssociationService", "DevQueryBroker", "embeddedmode", "InstallService",
        "UsoSvc", "WaaSMedicSvc", "webthreatdefsvc", "webthreatdefusersvc", "SystemMgmtService",
    };

    /// <summary>Windows services that are known to be safe to stop temporarily.</summary>
    private static readonly HashSet<string> SafeWindowsServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "Spooler", "PrintNotify", "WSearch", "SysMain", "DiagTrack", "wuauserv", "BITS", "Fax",
        "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc", "MapsBroker", "lfsvc",
        "RetailDemo", "WMPNetworkSvc", "RemoteRegistry", "TrkWks", "WerSvc", "PcaSvc", "DoSvc",
        "dmwappushservice", "PhoneSvc", "stisvc", "WbioSrvc", "icssvc", "SharedAccess", "TapiSrv",
        "WalletService", "wisvc", "SCardSvr", "ScDeviceEnum", "lmhosts", "SSDPSRV", "upnphost", "FDResPub",
    };

    private static readonly string WindowsDir =
        Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";

    private static readonly string SystemAppsDir = WindowsDir + "SystemApps\\";

    /// <summary>Security software folders: never touch anything running from here.</summary>
    private static readonly string[] ProtectedDirs =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender") + "\\",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender") + "\\",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender Advanced Threat Protection") + "\\",
    ];

    private static bool IsInProtectedDir(string? path) =>
        !string.IsNullOrEmpty(path) && ProtectedDirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"_[0-9a-f]{4,8}$", RegexOptions.IgnoreCase)]
    private static partial Regex PerUserServiceSuffix();

    public static bool IsCriticalProcessName(string processName) =>
        CriticalProcesses.Contains(StripExe(processName));

    public static bool IsUnderWindowsDir(string? path) =>
        !string.IsNullOrEmpty(path) && path.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a user-session process may be listed.</summary>
    /// <param name="hasWindow">The process has a visible top-level window.</param>
    public static bool IsProcessSafeToShow(string processName, string? exePath, bool hasWindow)
    {
        if (IsCriticalProcessName(processName))
            return false;
        if (string.IsNullOrEmpty(exePath))
            return false; // Protected or inaccessible: leave it alone.
        if (exePath.StartsWith(SystemAppsDir, StringComparison.OrdinalIgnoreCase) || IsInProtectedDir(exePath))
            return false;
        // Windows binaries without a window are system plumbing; ones with a window
        // (Notepad, Command Prompt, Task Manager...) are user apps.
        if (IsUnderWindowsDir(exePath) && !hasWindow)
            return false;
        return true;
    }

    /// <summary>Whether a running, stoppable service may be listed.</summary>
    public static bool IsServiceSafeToShow(string serviceName, string? binaryPath)
    {
        if (CriticalServices.Contains(serviceName))
            return false;
        if (PerUserServiceSuffix().IsMatch(serviceName))
            return false;
        if (SafeWindowsServices.Contains(serviceName))
            return true;

        var exe = CommandLineHelper.GetExecutable(binaryPath);
        if (string.IsNullOrEmpty(exe) || IsInProtectedDir(exe))
            return false;
        // Only third-party services (binaries outside the Windows directory).
        return !IsUnderWindowsDir(exe);
    }

    private static string StripExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
