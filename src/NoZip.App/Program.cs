using Avalonia;

namespace NoZip.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        NoShellIcons.RefreshAfterUpdate("NoZip");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
