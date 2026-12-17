using System.Windows;

namespace ReRun.Controls;

/// <summary>
/// Hover / pressed state of the custom caption buttons. Windows treats those buttons as the real
/// minimize / maximize / close buttons (so it shows its own tooltips and the Snap Layouts flyout),
/// which means WPF never sees the mouse over them: MainWindow sets these flags from the
/// non-client mouse messages instead, and the button styles trigger on them.
/// </summary>
public static class CaptionButtonState
{
    public static readonly DependencyProperty IsHotProperty =
        DependencyProperty.RegisterAttached("IsHot", typeof(bool), typeof(CaptionButtonState), new PropertyMetadata(false));

    public static readonly DependencyProperty IsDownProperty =
        DependencyProperty.RegisterAttached("IsDown", typeof(bool), typeof(CaptionButtonState), new PropertyMetadata(false));

    public static bool GetIsHot(DependencyObject element) => (bool)element.GetValue(IsHotProperty);
    public static void SetIsHot(DependencyObject element, bool value) => element.SetValue(IsHotProperty, value);

    public static bool GetIsDown(DependencyObject element) => (bool)element.GetValue(IsDownProperty);
    public static void SetIsDown(DependencyObject element, bool value) => element.SetValue(IsDownProperty, value);
}
