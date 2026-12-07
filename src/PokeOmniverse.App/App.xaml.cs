using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App;

public partial class App : Application
{
    static App()
    {
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(350));
        ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(15000));
    }

    public App()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            try
            {
                var msg = args.ExceptionObject?.ToString() ?? "Unknown fatal error";
                File.WriteAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                    $"Unhandled AppDomain: {msg}\n"
                );
                MessageBox.Show($"Error fatal en PokeOmniverse:\n\n{msg}", "PokeOmniverse - Error Fatal", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
        };

        DispatcherUnhandledException += (s, args) =>
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                    $"Unhandled Dispatcher: {args.Exception}\n"
                );
                MessageBox.Show($"Error de interfaz gráfica:\n\n{args.Exception.Message}", "PokeOmniverse - Error UI", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { }
            args.Handled = true;
        };

        base.OnStartup(e);

        // Tema, colores, fuente y escala guardados por el usuario
        try { Services.ThemeService.Instance.ApplySaved(); } catch { }

        try
        {
            var mainWindow = new MainWindow();
            this.MainWindow = mainWindow;
            this.ShutdownMode = ShutdownMode.OnMainWindowClose;

            mainWindow.WindowState = WindowState.Normal;
            mainWindow.Show();
            mainWindow.Activate();
            mainWindow.Topmost = true;
            mainWindow.Topmost = false;
            mainWindow.Focus();
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                    $"Error instantiating MainWindow: {ex}\n"
                );
                MessageBox.Show($"Error al inicializar la ventana principal:\n\n{ex.Message}\n\nDetalles:\n{ex}", "PokeOmniverse Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
        }
    }
}

