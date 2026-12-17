using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReRun.Controls;
using ReRun.Interop;
using ReRun.ViewModels;

namespace ReRun;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        LogoImage.Source = LoadLogo();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.ScanAsync();
        StateChanged += (_, _) => UpdateMaximizedPadding();
        DpiChanged += (_, _) => UpdateMaximizedPadding();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Dark title bar on Windows 10 20H1+ / Windows 11 (still used by the system menu and Alt+Tab frame).
        var hwnd = new WindowInteropHelper(this).Handle;
        int enabled = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int));
        // Added after WindowChrome's own hook, so it runs first and can claim the caption buttons.
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        UpdateMaximizedPadding();
    }

    // ---------- Caption buttons as real non-client buttons ----------
    //
    // Reporting HTMINBUTTON / HTMAXBUTTON / HTCLOSE for our buttons makes Windows treat them as the
    // window's own caption buttons: it shows its localized tooltips and, on Windows 11, the Snap
    // Layouts flyout over maximize. The flip side is that the mouse never reaches WPF there, so the
    // hover / pressed look and the clicks are driven from the non-client mouse messages.

    private int _hotHitTest;
    private int _pressedHitTest;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case NativeMethods.WM_NCHITTEST:
            {
                int hit = CaptionHitTest(lParam);
                if (hit != 0)
                {
                    handled = true;
                    return hit;
                }
                break;
            }

            case NativeMethods.WM_NCMOUSEMOVE:
                SetHot((int)wParam, hwnd);
                break; // let Windows see it too: it drives the tooltips and Snap Layouts

            case NativeMethods.WM_NCLBUTTONDOWN:
            case NativeMethods.WM_NCLBUTTONDBLCLK:
                if (IsCaptionButton((int)wParam))
                {
                    _pressedHitTest = (int)wParam;
                    UpdateCaptionVisuals();
                    handled = true; // otherwise Windows would draw and track its own (classic) buttons
                    return IntPtr.Zero;
                }
                break;

            case NativeMethods.WM_NCLBUTTONUP:
                if (IsCaptionButton((int)wParam))
                {
                    int pressed = _pressedHitTest;
                    _pressedHitTest = 0;
                    UpdateCaptionVisuals();
                    handled = true;
                    if (pressed == (int)wParam)
                        Dispatcher.BeginInvoke(() => InvokeCaptionButton(pressed));
                    return IntPtr.Zero;
                }
                break;

            case NativeMethods.WM_NCMOUSELEAVE:
            case NativeMethods.WM_MOUSEMOVE:
                if (_hotHitTest != 0 || _pressedHitTest != 0)
                {
                    _hotHitTest = 0;
                    _pressedHitTest = 0;
                    UpdateCaptionVisuals();
                }
                break;
        }
        return IntPtr.Zero;
    }

    private static bool IsCaptionButton(int hit) =>
        hit is NativeMethods.HTMINBUTTON or NativeMethods.HTMAXBUTTON or NativeMethods.HTCLOSE;

    private int CaptionHitTest(IntPtr lParam)
    {
        // lParam holds signed 16-bit screen coordinates in physical pixels.
        long value = lParam.ToInt64();
        var point = new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));

        if (Contains(CloseButton, point)) return NativeMethods.HTCLOSE;
        if (Contains(MaximizeButton, point)) return NativeMethods.HTMAXBUTTON;
        if (Contains(MinimizeButton, point)) return NativeMethods.HTMINBUTTON;
        return 0;
    }

    private static bool Contains(FrameworkElement element, Point screenPoint)
    {
        if (!element.IsVisible || PresentationSource.FromVisual(element) is null)
            return false;
        var topLeft = element.PointToScreen(new Point(0, 0));
        var bottomRight = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
        return screenPoint.X >= topLeft.X && screenPoint.X < bottomRight.X
            && screenPoint.Y >= topLeft.Y && screenPoint.Y < bottomRight.Y;
    }

    private void SetHot(int hit, IntPtr hwnd)
    {
        int hot = IsCaptionButton(hit) ? hit : 0;
        if (hot != 0)
        {
            // Ask for WM_NCMOUSELEAVE so the hover look clears when the mouse leaves the window.
            var tme = new NativeMethods.TRACKMOUSEEVENT
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.TRACKMOUSEEVENT>(),
                dwFlags = NativeMethods.TME_LEAVE | NativeMethods.TME_NONCLIENT,
                hwndTrack = hwnd,
            };
            NativeMethods.TrackMouseEvent(ref tme);
        }
        if (hot == _hotHitTest)
            return;
        _hotHitTest = hot;
        if (_pressedHitTest != 0 && _pressedHitTest != hot)
            _pressedHitTest = 0; // dragged off the pressed button: cancel, like the native buttons
        UpdateCaptionVisuals();
    }

    private void UpdateCaptionVisuals()
    {
        foreach (var (button, hit) in new[]
                 {
                     (MinimizeButton, NativeMethods.HTMINBUTTON),
                     (MaximizeButton, NativeMethods.HTMAXBUTTON),
                     (CloseButton, NativeMethods.HTCLOSE),
                 })
        {
            CaptionButtonState.SetIsHot(button, _hotHitTest == hit);
            CaptionButtonState.SetIsDown(button, _pressedHitTest == hit);
        }
    }

    private void InvokeCaptionButton(int hit)
    {
        _hotHitTest = 0;
        UpdateCaptionVisuals();
        switch (hit)
        {
            case NativeMethods.HTMINBUTTON: MinimizeButton_Click(this, new RoutedEventArgs()); break;
            case NativeMethods.HTMAXBUTTON: MaximizeButton_Click(this, new RoutedEventArgs()); break;
            case NativeMethods.HTCLOSE: CloseButton_Click(this, new RoutedEventArgs()); break;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _viewModel.Shutdown();
        base.OnClosing(e);
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    /// <summary>
    /// Takes the largest frame of the app icon (an Image pointed at the .ico would pick the 16 px one)
    /// and lets WPF scale it down, so the header logo stays sharp at any DPI.
    /// </summary>
    private static ImageSource? LoadLogo()
    {
        try
        {
            var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/ReRun;component/Assets/ReRun.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// With a custom caption (WindowChrome), a maximized window extends past the screen edges by the
    /// width of the resize frame. Pad the content by that amount so nothing is cut off.
    /// </summary>
    private void UpdateMaximizedPadding()
    {
        if (WindowState != WindowState.Maximized)
        {
            RootBorder.Padding = new Thickness(0);
            return;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        uint dpi = NativeMethods.GetDpiForWindow(hwnd);
        if (dpi == 0)
            dpi = 96;
        int padded = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXPADDEDBORDER, dpi);
        int frameX = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXSIZEFRAME, dpi) + padded;
        int frameY = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CYSIZEFRAME, dpi) + padded;
        double scale = dpi / 96.0;
        RootBorder.Padding = new Thickness(frameX / scale, frameY / scale, frameX / scale, frameY / scale);
    }
}
