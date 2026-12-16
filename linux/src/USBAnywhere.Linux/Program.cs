using Avalonia;

namespace USBAnywhere.Linux;

internal static class Program
{
    internal static bool StartMinimized { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        StartMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
