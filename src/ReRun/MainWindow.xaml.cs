using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using ReRun.Interop;
using ReRun.ViewModels;

namespace ReRun;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.ScanAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Dark title bar on Windows 10 20H1+ / Windows 11.
        var hwnd = new WindowInteropHelper(this).Handle;
        int enabled = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _viewModel.Shutdown();
        base.OnClosing(e);
    }
}
