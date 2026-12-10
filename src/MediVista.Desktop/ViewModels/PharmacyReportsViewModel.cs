using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Pharmacy sales with GST by rate, purchase register, stock valuation and the Schedule H1 / X register.</summary>
public partial class PharmacyReportsViewModel : ViewModelBase
{
    private static readonly StoreDto AllStores = new() { Id = 0, Name = "All stores" };

    [ObservableProperty] private DateTime? _from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    [ObservableProperty] private int _tab;
    [ObservableProperty] private StoreDto? _store;
    [ObservableProperty] private PharmacySalesReport? _sales;
    [ObservableProperty] private PurchaseRegister? _purchases;

    public ObservableCollection<StoreDto> Stores { get; } = new();
    public ObservableCollection<StockValuationRow> StockValue { get; } = new();
    public ObservableCollection<ScheduleRegisterRow> Register { get; } = new();

    public string SalesSummary => Sales == null ? "" :
        $"{Sales.Bills} bill{(Sales.Bills == 1 ? "" : "s")}   ·   Sales ₹ {Sales.Sales:#,##0.00}   ·   Returns ₹ {Sales.Returns:#,##0.00}   ·   Net ₹ {Sales.NetSales:#,##0.00}   ·   GST ₹ {Sales.ByGst.Sum(g => g.NetTax):#,##0.00}";
    public string PurchaseSummary => Purchases == null ? "" :
        $"{Purchases.Rows.Count} invoices   ·   Taxable ₹ {Purchases.Rows.Sum(r => r.Taxable):#,##0.00}   ·   Input GST ₹ {Purchases.Rows.Sum(r => r.Gst):#,##0.00}   ·   Total ₹ {Purchases.Rows.Sum(r => r.Total):#,##0.00}" +
        (Purchases.Returns.Count == 0 ? "" : $"   ·   Returned to vendors ₹ {Purchases.Returns.Sum(r => r.Total):#,##0.00} ({Purchases.Returns.Count} debit notes)");
    public string StockSummary =>
        $"{StockValue.Count} items   ·   Cost value ₹ {StockValue.Sum(r => r.CostValue):#,##0.00}   ·   MRP value ₹ {StockValue.Sum(r => r.MrpValue):#,##0.00}" +
        (StockValue.Any(r => r.ExpiredQuantity > 0) ? $"   ·   {StockValue.Count(r => r.ExpiredQuantity > 0)} items have expired stock" : "");

    private string Range => $"from={(From ?? DateTime.Today):yyyy-MM-dd}&to={(To ?? From ?? DateTime.Today):yyyy-MM-dd}";
    private string StoreArg => Store is { Id: > 0 } s ? $"&storeId={s.Id}" : "";

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Stores.Clear();
            Stores.Add(AllStores);
            foreach (var s in await Api.GetAsync<List<StoreDto>>("api/stores")) Stores.Add(s);
            Store = AllStores;
        });
        await Run();
    }

    partial void OnTabChanged(int value) => _ = Run();

    [RelayCommand]
    private Task Run() => RunAsync(async () =>
    {
        switch (Tab)
        {
            case 0:
                Sales = await Api.GetAsync<PharmacySalesReport>($"api/pharmacy-reports/sales?{Range}{StoreArg}");
                OnPropertyChanged(nameof(SalesSummary));
                break;
            case 1:
                Purchases = await Api.GetAsync<PurchaseRegister>($"api/pharmacy-reports/purchases?{Range}");
                OnPropertyChanged(nameof(PurchaseSummary));
                break;
            case 2:
                StockValue.Clear();
                foreach (var r in await Api.GetAsync<List<StockValuationRow>>($"api/pharmacy-reports/stock-value?x=1{StoreArg}")) StockValue.Add(r);
                OnPropertyChanged(nameof(StockSummary));
                break;
            default:
                Register.Clear();
                foreach (var r in await Api.GetAsync<List<ScheduleRegisterRow>>($"api/pharmacy-reports/schedule-register?{Range}")) Register.Add(r);
                break;
        }
    });

    /// <summary>Saves the current tab as CSV (opens in Excel).</summary>
    [RelayCommand]
    private Task Export() => RunAsync(async () =>
    {
        var sb = new StringBuilder();
        string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        string name;
        switch (Tab)
        {
            case 0:
                name = "PharmacySales";
                sb.AppendLine("GST %,Sales taxable,Sales GST,Returns taxable,Returns GST,Net taxable,Net GST,Net total");
                foreach (var g in Sales?.ByGst ?? new())
                    sb.AppendLine(string.Join(",", g.GstPercent, g.SalesTaxable, g.SalesTax, g.ReturnTaxable, g.ReturnTax, g.NetTaxable, g.NetTax, g.NetTotal));
                sb.AppendLine();
                sb.AppendLine("Medicine,Sold,Returned,Net amount");
                foreach (var d in Sales?.ByDrug ?? new()) sb.AppendLine(string.Join(",", Q(d.DrugName), d.QuantitySold, d.QuantityReturned, d.Amount));
                break;
            case 1:
                name = "PurchaseRegister";
                sb.AppendLine("GRN,Received,Invoice,Invoice date,Vendor,GSTIN,Store,Taxable,GST,Total");
                foreach (var r in Purchases?.Rows ?? new())
                    sb.AppendLine(string.Join(",", Q(r.GrnNo), Q(r.ReceivedAt.ToString("dd-MM-yyyy")), Q(r.InvoiceNo), Q(r.InvoiceDate.ToString("dd-MM-yyyy")),
                        Q(r.VendorName), Q(r.VendorGstin), Q(r.StoreName), r.Taxable, r.Gst, r.Total));
                if (Purchases?.Returns.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Debit note,Date,Reason,,Vendor,GSTIN,Store,Taxable,GST,Total");
                    foreach (var r in Purchases.Returns)
                        sb.AppendLine(string.Join(",", Q(r.GrnNo), Q(r.ReceivedAt.ToString("dd-MM-yyyy")), Q(r.InvoiceNo), "", Q(r.VendorName), Q(r.VendorGstin),
                            Q(r.StoreName), -r.Taxable, -r.Gst, -r.Total));
                }
                break;
            case 2:
                name = "StockValuation";
                sb.AppendLine("Store,Medicine,Unit,Quantity,Expired,Cost value,MRP value");
                foreach (var r in StockValue)
                    sb.AppendLine(string.Join(",", Q(r.StoreName), Q(r.DrugName), Q(r.Unit), r.Quantity, r.ExpiredQuantity, r.CostValue, r.MrpValue));
                break;
            default:
                name = "ScheduleRegister";
                sb.AppendLine("Date,Bill,Patient,UHID,Medicine,Schedule,Batch,Quantity,Prescriber,Rx No,Sold by");
                foreach (var r in Register)
                    sb.AppendLine(string.Join(",", Q(r.Date.ToString("dd-MM-yyyy HH:mm")), Q(r.BillNo), Q(r.PatientName), Q(r.Uhid), Q(r.DrugName), r.Schedule,
                        Q(r.BatchNo), r.Quantity, Q(r.PrescriberName), Q(r.PrescriptionRef), Q(r.SoldBy)));
                break;
        }
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MediVista Reports");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{name}-{From:yyyyMMdd}-{To:yyyyMMdd}.csv");
        await File.WriteAllTextAsync(file, sb.ToString(), new UTF8Encoding(true));
        Info = "Saved: " + file;
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { /* no CSV app */ }
    });
}
