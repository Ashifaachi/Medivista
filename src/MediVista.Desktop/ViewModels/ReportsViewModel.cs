using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class ReportsViewModel : ViewModelBase
{
    public bool FullReports => Session.Can(Policies.Reports);
    public string[] RevenueGroups { get; } = { "category", "doctor", "department" };

    [ObservableProperty] private DateTime? _from = DateTime.Today;
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    [ObservableProperty] private string _revenueGroup = "category";
    [ObservableProperty] private CollectionReport? _collection;
    [ObservableProperty] private int _tab;
    public ObservableCollection<OpCensusRow> Census { get; } = new();
    public ObservableCollection<RevenueRow> Revenue { get; } = new();

    public string CensusTotal => $"Total visits: {Census.Sum(c => c.Total)}  (new {Census.Sum(c => c.NewVisits)}, follow-up {Census.Sum(c => c.FollowUps)}, free {Census.Sum(c => c.FreeFollowUps)}, emergency {Census.Sum(c => c.Emergency)})";
    public string RevenueTotal => $"Net revenue: ₹ {Revenue.Sum(r => r.Net):#,##0.00}   (gross ₹ {Revenue.Sum(r => r.Gross):#,##0.00}, discount ₹ {Revenue.Sum(r => r.Discount):#,##0.00}, tax ₹ {Revenue.Sum(r => r.Tax):#,##0.00})";

    private string Range => $"from={(From ?? DateTime.Today):yyyy-MM-dd}&to={(To ?? From ?? DateTime.Today):yyyy-MM-dd}";

    public override Task LoadAsync() => Run();

    partial void OnRevenueGroupChanged(string value) => _ = Run();

    [RelayCommand]
    private Task Run() => RunAsync(async () =>
    {
        Collection = FullReports
            ? await Api.GetAsync<CollectionReport>($"api/reports/collection?{Range}")
            : await Api.GetAsync<CollectionReport>($"api/reports/my-collection?date={(From ?? DateTime.Today):yyyy-MM-dd}");
        if (!FullReports) return;
        Census.Clear();
        foreach (var r in await Api.GetAsync<List<OpCensusRow>>($"api/reports/op-census?{Range}")) Census.Add(r);
        Revenue.Clear();
        foreach (var r in await Api.GetAsync<List<RevenueRow>>($"api/reports/revenue?{Range}&groupBy={RevenueGroup}")) Revenue.Add(r);
        OnPropertyChanged(nameof(CensusTotal));
        OnPropertyChanged(nameof(RevenueTotal));
    });

    /// <summary>Saves the current report as CSV (opens in Excel).</summary>
    [RelayCommand]
    private Task Export() => RunAsync(async () =>
    {
        var sb = new StringBuilder();
        string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        string name;
        if (Tab == 0 && Collection != null)
        {
            name = "Collection";
            sb.AppendLine("Receipt,Date,Type,Mode,Amount,Bill,UHID,Patient,Reference,By");
            foreach (var p in Collection.Transactions)
                sb.AppendLine(string.Join(",", Q(p.ReceiptNo), Q(p.ReceivedAt.ToString("dd-MM-yyyy HH:mm")), Q(p.Type), Q(p.Mode), p.Amount, Q(p.BillNo), Q(p.Uhid), Q(p.PatientName), Q(p.Reference), Q(p.ReceivedBy)));
        }
        else if (Tab == 1)
        {
            name = "OPCensus";
            sb.AppendLine("Department,Doctor,New,FollowUp,FreeFollowUp,Emergency,Total");
            foreach (var r in Census) sb.AppendLine(string.Join(",", Q(r.Department), Q(r.Doctor), r.NewVisits, r.FollowUps, r.FreeFollowUps, r.Emergency, r.Total));
        }
        else
        {
            name = "Revenue-" + RevenueGroup;
            sb.AppendLine("Name,Items,Gross,Discount,Tax,Net");
            foreach (var r in Revenue) sb.AppendLine(string.Join(",", Q(r.Name), r.Count, r.Gross, r.Discount, r.Tax, r.Net));
        }
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MediVista Reports");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{name}-{From:yyyyMMdd}-{To:yyyyMMdd}.csv");
        await File.WriteAllTextAsync(file, sb.ToString(), new UTF8Encoding(true));
        Info = "Saved: " + file;
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { /* no CSV app */ }
    });
}
