using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SwitchHandover.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow();
            // Only the real desktop app remembers preferences; headless tests keep the defaults.
            mainWindow.Model.AttachSettings(new Services.SettingsStore(Services.SettingsStore.DefaultPath));
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => mainWindow.DisposeVault();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
