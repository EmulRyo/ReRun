using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        UpdateMaximizedPadding();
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
