using Avalonia;
namespace SwitchHandover.Desktop;
internal static class Program {
 [STAThread] public static void Main(string[] args) {
  AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", Timeout.InfiniteTimeSpan);
  BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
 }
 public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
