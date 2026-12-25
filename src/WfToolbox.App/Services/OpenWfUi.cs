using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Button = System.Windows.Controls.Button;

namespace WfToolbox.App.Services;

internal static class OpenWfUi
{
    internal static void Install()
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                if (sender is not FrameworkElement element) return;
                if (element is Window window && window.Title.StartsWith("WfToolbox"))
                    window.Title = "WfToolbox OpenWF 本地版";
                if (element.Name == "SyncGidBtn" && element is Button sync) sync.Content = "🔄 OpenWF 同步";
                bool hidden = element.Name == "GidInputBox";
                if (!hidden) return;
                element.Visibility = Visibility.Collapsed;
                element.IsEnabled = false;
                element.IsVisibleChanged += (_, _) => { if (element.Visibility != Visibility.Collapsed) element.Visibility = Visibility.Collapsed; };
            }), handledEventsToo: true);
    }
}
