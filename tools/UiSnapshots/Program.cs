// Renders every desktop screen against a running API and saves PNG screenshots (for checking the UI on a build machine).
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using MediVista.Desktop;
using MediVista.Desktop.Services;
using MediVista.Desktop.ViewModels;
using MediVista.Desktop.Views;
using MediVista.Shared;

var outDir = args.Length > 0 ? args[0] : "snapshots";
var server = args.Length > 1 ? args[1] : "http://localhost:5080";
var user = args.Length > 2 ? args[2] : "admin";
var pass = args.Length > 3 ? args[3] : "Admin@123";
Directory.CreateDirectory(outDir);

System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("en-IN");
SnapshotApp.BuildAvaloniaApp().SetupWithoutStarting();
SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
Console.WriteLine("setup done");
var cts = new CancellationTokenSource();
Exception? failure = null;
var work = Run();
_ = work.ContinueWith(t => { failure = t.Exception; cts.Cancel(); });
Dispatcher.UIThread.MainLoop(cts.Token);
if (failure != null) { Console.WriteLine(failure); return 1; }
return 0;

async Task Run()
{
    async Task Settle(int ms = 1500)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < end) { Dispatcher.UIThread.RunJobs(); await Task.Delay(50); }
    }

    Console.WriteLine("start");
    // login screen
    var login = new LoginWindow { Width = 900, Height = 560 };
    login.Show();
    await Settle(500);
    login.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "00-login.png"));
    login.Close();
    Console.WriteLine("login captured");

    Session.Api.Configure(server);
    var r = await Session.Api.PostAsync<LoginResponse>("api/auth/login", new LoginRequest { Username = user, Password = pass });
    Session.Api.SetToken(r.Token);
    Session.User = r.User;
    Session.User.MustChangePassword = false;
    Session.Hospital = await Session.Api.GetAsync<HospitalSettingDto>("api/settings");

    Console.WriteLine("logged in");
    var main = new MainWindow { Width = 1440, Height = 900, WindowState = Avalonia.Controls.WindowState.Normal };
    main.Show();
    var vm = (MainViewModel)main.DataContext!;
    int i = 1;
    foreach (var nav in vm.Nav.ToList())
    {
        Console.WriteLine("-> " + nav.Title);
        vm.NavigateCommand.Execute(nav);
        await Settle();
        Console.WriteLine("   loaded");
        if (vm.Page is PatientsViewModel p && p.Results.Count > 0) { Console.WriteLine("   select patient"); p.Selected = p.Results[0]; await Settle(); }
        if (vm.Page is OpQueueViewModel q && q.Visits.Count > 0) { q.Selected = q.Visits[0]; await Settle(); }
        if (vm.Page is BillsViewModel b && b.Bills.Count > 0) { b.Selected = b.Bills[0]; await Settle(); }
        if (vm.Page is MastersViewModel m && m.Doctors.Count > 0) { m.SelectedDoctor = m.Doctors[0]; await Settle(); }
        if (vm.Page is AppointmentsViewModel a && a.Doctors.Count > 0) { a.Doctor = a.Doctors[0]; await Settle(); }
        var file = Path.Combine(outDir, $"{i++:00}-{string.Concat(nav.Title.Where(char.IsLetterOrDigit))}.png");
        main.CaptureRenderedFrame()?.Save(file);
        Console.WriteLine($"{file}  error={vm.Page?.Error}");
    }
    main.Close();
}

public class SnapshotApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
