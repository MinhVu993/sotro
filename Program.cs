using System;
using Avalonia;
using UniStayDesktop.Services;

namespace UniStayDesktop;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        DatabaseSecurityService.InitializeProvider();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
