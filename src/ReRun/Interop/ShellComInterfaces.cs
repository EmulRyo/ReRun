using System.Runtime.InteropServices;

namespace ReRun.Interop;

// Minimal COM declarations needed to ask the desktop shell (explorer.exe) to launch a
// program for us. Because explorer runs un-elevated, the launched program is un-elevated
// too, even though ReRun itself runs as administrator.
// Only the methods we call have real signatures; the rest are placeholders that keep the
// vtable order intact.

[ComImport]
[Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IShellWindows
{
    void _VtblGap_Count();
    void _VtblGap_Item();
    void _VtblGap_NewEnum();
    void _VtblGap_Register();
    void _VtblGap_RegisterPending();
    void _VtblGap_Revoke();
    void _VtblGap_OnNavigate();
    void _VtblGap_OnActivated();

    [return: MarshalAs(UnmanagedType.IDispatch)]
    object FindWindowSW(
        [MarshalAs(UnmanagedType.Struct)] ref object pvarloc,
        [MarshalAs(UnmanagedType.Struct)] ref object pvarlocRoot,
        int swClass,
        out int pHWND,
        int swfwOptions);
}

[ComImport]
[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IServiceProvider
{
    [PreserveSig]
    int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
}

[ComImport]
[Guid("000214E2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    void _VtblGap_GetWindow();
    void _VtblGap_ContextSensitiveHelp();
    void _VtblGap_InsertMenusSB();
    void _VtblGap_SetMenuSB();
    void _VtblGap_RemoveMenusSB();
    void _VtblGap_SetStatusTextSB();
    void _VtblGap_EnableModelessSB();
    void _VtblGap_TranslateAcceleratorSB();
    void _VtblGap_BrowseObject();
    void _VtblGap_GetViewStateStream();
    void _VtblGap_GetControlWindow();
    void _VtblGap_SendControlMsg();

    IShellView QueryActiveShellView();
}

[ComImport]
[Guid("000214E3-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellView
{
    void _VtblGap_GetWindow();
    void _VtblGap_ContextSensitiveHelp();
    void _VtblGap_TranslateAccelerator();
    void _VtblGap_EnableModeless();
    void _VtblGap_UIActivate();
    void _VtblGap_Refresh();
    void _VtblGap_CreateViewWindow();
    void _VtblGap_DestroyViewWindow();
    void _VtblGap_GetCurrentInfo();
    void _VtblGap_AddPropertySheetPages();
    void _VtblGap_SaveViewState();
    void _VtblGap_SelectItem();

    [return: MarshalAs(UnmanagedType.IUnknown)]
    object GetItemObject(uint uItem, ref Guid riid);
}
