using Avalonia;
using System;

namespace TinyMetropolis;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // Only one copy at a time. A second copy still starts Avalonia, but only to show an
        // "already running" message (see App), then exits with code 0 so the systemd service
        // (Restart=on-failure) doesn't keep relaunching it.
        SingleInstance.TryAcquire();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}