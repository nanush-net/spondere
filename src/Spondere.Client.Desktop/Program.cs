using Avalonia;
using Avalonia.X11;
using Spondere.Client.UI;

// Spondere desktop client - Avalonia app entry point.
class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions
            {
                EnableDrawnDecorations = true,
            });
}
