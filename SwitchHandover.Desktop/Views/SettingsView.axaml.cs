using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SwitchHandover.Desktop.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    async void SelectLogo(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || DataContext is not SettingsViewModel model) return;
        try
        {
            if (await FileDialogs.OpenAsync(window, "Report logo", "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp") is { } path)
                model.UseLogo(path);
        }
        catch (Exception ex) { model.LogoText = "The logo could not be opened: " + ex.Message; }
    }
}
