using Avalonia;

namespace MediVista.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Indian formats everywhere: dd-MM-yyyy dates, lakh grouping, ₹.
        var culture = new System.Globalization.CultureInfo("en-IN");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
