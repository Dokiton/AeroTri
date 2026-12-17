using System.Windows;
using System.Windows.Threading;
using AeroTri.Core;

namespace AeroTri;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        var store = new Store();
        var window = new MainWindow(store);
        MainWindow = window;
        window.Show();
        if (store.LoadWarning is { } warning)
            MessageBox.Show(window, warning, "AeroTri", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show("Произошла ошибка: " + e.Exception.Message, "AeroTri", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
