// Renders every desktop screen against a running API and saves PNG screenshots (for checking the UI on a build machine).
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    if (Environment.GetEnvironmentVariable("CHECK_OPQUEUE") == "1")
    {
        // regression check: the 30-second queue refresh must not wipe what the doctor is typing
        vm.NavigateCommand.Execute(vm.Nav.First(n => n.Title is "OP Queue" or "My Patients"));
        await Settle();
        var q = (OpQueueViewModel)vm.Page!;
        if (q.Visits.Count == 0) throw new Exception("no OP visits today to check with");
        q.Selected = q.Visits[0];
        await Settle();
        q.Consult.Diagnosis = "TYPED-DIAGNOSIS";
        q.Rx.Add(new RxLine { DrugName = "TYPED-DRUG" });
        q.RefreshCommand.Execute(null);
        await Settle(2500);
        main.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "check-opqueue.png"));
        var ok = q.Selected?.Id != null && q.Consult.Diagnosis == "TYPED-DIAGNOSIS" && q.Rx.Any(r => r.DrugName == "TYPED-DRUG");
        Console.WriteLine($"CHECK_OPQUEUE {(ok ? "PASS" : "FAIL")}: selected={q.Selected?.Id} diagnosis={q.Consult.Diagnosis} rx={string.Join("|", q.Rx.Select(r => r.DrugName))}");
        vm.NavigateCommand.Execute(vm.Nav[0]);
        await Settle(300);
        return;
    }
    int i = 1;
    foreach (var nav in vm.Nav.ToList())
    {
        Console.WriteLine("-> " + nav.Title);
        vm.NavigateCommand.Execute(nav);
        await Settle();
        Console.WriteLine("   loaded");
        if (vm.Page is PatientsViewModel p && p.Results.Count > 0) { Console.WriteLine("   select patient"); p.Selected = p.Results[0]; await Settle(); }
        if (vm.Page is OpQueueViewModel q && q.Visits.Count > 0) { q.Selected = q.Visits[0]; await Settle(); }
        if (vm.Page is LabViewModel lab && lab.Items.Count > 0)
        {
            lab.Selected = lab.Items.FirstOrDefault(x => x.Status == OrderItemStatus.ResultEntered) ?? lab.Items.FirstOrDefault(x => x.Status == OrderItemStatus.Validated) ?? lab.Items.FirstOrDefault();
            await Settle();
        }
        if (vm.Page is RadiologyViewModel rad && rad.Items.Count > 0)
        {
            rad.Selected = rad.Items.FirstOrDefault(x => x.Status == OrderItemStatus.Billed) ?? rad.Items[0];
            await Settle();
        }
        if (vm.Page is BillingViewModel nb) { nb.PatientQuery = "MV0000003"; nb.SearchPatientCommand.Execute(null); await Settle(2500); }
        if (vm.Page is BillsViewModel b && b.Bills.Count > 0) { b.Selected = b.Bills[0]; await Settle(); }
        if (vm.Page is MastersViewModel m && m.Doctors.Count > 0) { m.SelectedDoctor = m.Doctors[0]; await Settle(); }
        if (vm.Page is AppointmentsViewModel a && a.Doctors.Count > 0) { a.Doctor = a.Doctors[0]; await Settle(); }
        if (vm.Page is PharmacyViewModel ph)
        {
            ph.PatientQuery = "MV0000003"; ph.SearchPatientCommand.Execute(null); await Settle(2500);
            if (ph.Visit != null) { ph.LoadPrescriptionCommand.Execute(null); await Settle(1500); }
            if (ph.StockResults.Count > 0) { ph.AddStockCommand.Execute(ph.StockResults.FirstOrDefault(x => x.Schedule != DrugSchedule.None) ?? ph.StockResults[0]); await Settle(500); }
            ph.ReturnBillNo = "PHB261200001"; ph.FindReturnBillCommand.Execute(null); await Settle(1200);
        }
        if (vm.Page is InventoryViewModel inv)
        {
            await Settle(1500);
            if (inv.Stock.Count > 0) { inv.SelectedStock = inv.Stock[0]; await Settle(1200); }
            if (inv.Pos.Count > 0) { inv.SelectedPo = inv.Pos[0]; await Settle(500); }
            if (inv.Vendors.Count > 0) { inv.SelectedVendor = inv.Vendors[0]; await Settle(300); }
            if (inv.GrnFinder.Matches.Count > 1)
            {
                inv.GrnInvoiceNo = "MPD/24-25/1182";
                inv.GrnFinder.Selected = inv.GrnFinder.Matches[1]; inv.AddGrnDrugCommand.Execute(null);
                var l = inv.GrnLines[0]; l.BatchNo = "AM2611"; l.Expiry = DateTime.Today.AddMonths(20); l.Quantity = 300; l.FreeQuantity = 30; l.Rate = 2.1m; l.Mrp = 3.36m;
                await Settle(300);
            }
        }
        if (vm.Page is InpatientViewModel ipv)
        {
            await Settle(1500);
            ipv.SelectedBed = ipv.Beds.FirstOrDefault(b => b.AdmissionId != null) ?? ipv.Beds.FirstOrDefault();
            await Settle(300);
            ipv.SelectedAdmission = ipv.Admissions.FirstOrDefault();
            await Settle(1200);
        }
        if (vm.Page is EmergencyViewModel erv) { await Settle(1500); erv.Selected = erv.Board.FirstOrDefault(); await Settle(500); }
        if (vm.Page is OtViewModel otv) { await Settle(1500); otv.Selected = otv.Surgeries.FirstOrDefault(); await Settle(500); }
        if (vm.Page is WardStockViewModel ws) { await Settle(1500); if (ws.Stock.Count > 0) { ws.AddIssueItemCommand.Execute(ws.Stock[0]); await Settle(300); } }
        var file = Path.Combine(outDir, $"{i++:00}-{string.Concat(nav.Title.Where(char.IsLetterOrDigit))}.png");
        main.CaptureRenderedFrame()?.Save(file);
        Console.WriteLine($"{file}  error={vm.Page?.Error}");
        if (vm.Page is MastersViewModel mv)
        {
            var tabs = main.GetVisualDescendants().OfType<Avalonia.Controls.TabControl>().FirstOrDefault();
            if (tabs != null)
                foreach (var ti in tabs.Items.OfType<Avalonia.Controls.TabItem>().Where(t => t.Header as string is "Lab tests" or "Drugs" or "Stores" or "Wards & beds" or "IP packages").ToList())
                {
                    tabs.SelectedItem = ti; await Settle(800);
                    if (ti.Header as string == "Lab tests" && mv.LabTests.Count > 0) { mv.SelectedLabTest = mv.LabTests.FirstOrDefault(t => t.Code == "CBC") ?? mv.LabTests[0]; await Settle(); }
                    if (ti.Header as string == "Drugs" && mv.Drugs.Count > 0) { mv.SelectedDrug = mv.Drugs[0]; await Settle(500); }
                    if (ti.Header as string == "IP packages" && mv.PackageList.Count > 0) { mv.SelectedPackage = mv.PackageList[0]; await Settle(300); }
                    main.CaptureRenderedFrame()?.Save(file.Replace(".png", "-" + string.Concat(((string)ti.Header!).Where(char.IsLetter)) + ".png"));
                }
            tabs!.SelectedIndex = 0; await Settle(300);
        }
        if (vm.Page is InventoryViewModel or PharmacyViewModel or PharmacyReportsViewModel or InpatientViewModel or EmergencyViewModel)
        {
            var tabs = main.GetVisualDescendants().OfType<Avalonia.Controls.TabControl>().FirstOrDefault();
            if (tabs != null)
                foreach (var ti in tabs.Items.OfType<Avalonia.Controls.TabItem>().Skip(1).ToList())
                {
                    tabs.SelectedItem = ti; await Settle(1000);
                    if (vm.Page is InpatientViewModel ip2 && ti.Header as string == "In-patients")
                    {
                        await Settle(1500);
                        ip2.SelectedAdmission = ip2.Admissions.FirstOrDefault();
                        await Settle(1500);
                    }
                    main.CaptureRenderedFrame()?.Save(file.Replace(".png", "-" + string.Concat(((string)ti.Header!).Where(char.IsLetter)) + ".png"));
                }
            if (tabs != null) { tabs.SelectedIndex = 0; await Settle(300); }
        }
        // long right-hand panels: save a second picture scrolled to the bottom
        foreach (var sv in main.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().Where(x => x.Extent.Height > x.Viewport.Height + 40 && x.Viewport.Height > 300))
        {
            sv.ScrollToEnd(); await Settle(400);
            main.CaptureRenderedFrame()?.Save(file.Replace(".png", "-b.png"));
            break;
        }
    }
    main.Close();
}

public class SnapshotApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
