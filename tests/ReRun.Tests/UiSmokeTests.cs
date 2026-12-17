using System.Windows;

namespace ReRun.Tests;

/// <summary>Loads the real main window off-screen so XAML / resource errors fail the build.</summary>
public class UiSmokeTests
{
    [Fact]
    public void MainWindow_LoadsAndLaysOut()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var window = new MainWindow();
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(1200, 780));
                content.Arrange(new Rect(0, 0, 1200, 780));
                content.UpdateLayout();
                Assert.True(content.ActualWidth > 0);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }
}
