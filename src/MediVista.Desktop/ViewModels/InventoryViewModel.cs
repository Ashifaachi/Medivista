using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Search box + result list over the drug master (used by several tabs).</summary>
public partial class DrugFinder : ObservableObject
{
    private readonly Func<List<DrugDto>> _source;
    public ObservableCollection<DrugDto> Matches { get; } = new();
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private DrugDto? _selected;

    public DrugFinder(Func<List<DrugDto>> source) => _source = source;

    partial void OnQueryChanged(string value) => Refresh();

    public void Refresh()
    {
        Matches.Clear();
        var q = Query.Trim();
        foreach (var d in _source().Where(d => q.Length == 0 || d.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                               (d.GenericName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)).Take(40))
            Matches.Add(d);
    }
}

/// <summary>Stores and purchase: stock, expiry, purchase orders, goods receipt, transfers / indents, vendors.</summary>
public partial class InventoryViewModel : ViewModelBase
{
    private List<DrugDto> _drugs = new();

    public ObservableCollection<StoreDto> Stores { get; } = new();
    public ObservableCollection<VendorDto> Vendors { get; } = new();

    public bool CanApprove => Session.Can(Policies.PurchaseApproval);
    public static readonly int[] ExpiryWindows = { 30, 60, 90, 180, 365 };

    public InventoryViewModel()
    {
        PoFinder = new DrugFinder(() => _drugs);
        GrnFinder = new DrugFinder(() => _drugs);
        TransferFinder = new DrugFinder(() => _drugs);
    }

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            _drugs = await Api.GetAsync<List<DrugDto>>("api/drugs?take=500");
            PoFinder.Refresh(); GrnFinder.Refresh(); TransferFinder.Refresh();
            Stores.Clear();
            foreach (var s in await Api.GetAsync<List<StoreDto>>("api/stores")) Stores.Add(s);
            await LoadVendors();
            StockStore = Stores.FirstOrDefault(s => s.Type == StoreType.Pharmacy) ?? Stores.FirstOrDefault();
            PoStore = GrnStore = Stores.FirstOrDefault(s => s.Type == StoreType.CentralStore) ?? StockStore;
            TransferFrom = Stores.FirstOrDefault(s => s.Type == StoreType.CentralStore);
            TransferTo = Stores.FirstOrDefault(s => s.Type == StoreType.SubStore) ?? Stores.FirstOrDefault(s => s.Type == StoreType.Pharmacy);
            PoVendor = GrnVendor = Vendors.FirstOrDefault();
            await LoadExpiry();
            await LoadPos();
            await LoadGrns();
            await LoadIndents();
        });
    }

    private async Task LoadVendors()
    {
        Vendors.Clear();
        foreach (var v in await Api.GetAsync<List<VendorDto>>("api/vendors?includeInactive=true")) Vendors.Add(v);
    }

    // ================================================================ stock

    public ObservableCollection<StockSummaryDto> Stock { get; } = new();
    public ObservableCollection<StockBatchDto> Batches { get; } = new();
    public ObservableCollection<StockMovementDto> Movements { get; } = new();
    [ObservableProperty] private StoreDto? _stockStore;
    [ObservableProperty] private string _stockQuery = "";
    [ObservableProperty] private bool _belowReorderOnly;
    [ObservableProperty] private StockSummaryDto? _selectedStock;
    [ObservableProperty] private StockBatchDto? _selectedBatch;
    [ObservableProperty] private string? _stockSummary;

    partial void OnStockStoreChanged(StoreDto? value) => _ = RunAsync(LoadStock);
    partial void OnBelowReorderOnlyChanged(bool value) => _ = RunAsync(LoadStock);
    partial void OnSelectedStockChanged(StockSummaryDto? value) => _ = RunAsync(LoadBatches);

    [RelayCommand]
    private Task RefreshStock() => RunAsync(LoadStock);

    private async Task LoadStock()
    {
        if (StockStore == null) return;
        var rows = await Api.GetAsync<List<StockSummaryDto>>(
            $"api/stock?storeId={StockStore.Id}&q={Uri.EscapeDataString(StockQuery.Trim())}&belowReorder={BelowReorderOnly}");
        Stock.Clear();
        foreach (var r in rows) Stock.Add(r);
        StockSummary = $"{rows.Count} item(s)  ·  Stock value ₹ {rows.Sum(r => r.StockValue):#,##0.00} (at cost)  ·  " +
                       $"{rows.Count(r => r.BelowReorder)} below reorder level";
        Batches.Clear();
        Movements.Clear();
    }

    private async Task LoadBatches()
    {
        Batches.Clear();
        Movements.Clear();
        if (SelectedStock == null || StockStore == null) return;
        foreach (var b in await Api.GetAsync<List<StockBatchDto>>($"api/stock/batches?storeId={StockStore.Id}&drugId={SelectedStock.DrugId}"))
            Batches.Add(b);
        foreach (var m in await Api.GetAsync<List<StockMovementDto>>($"api/stock/movements?storeId={StockStore.Id}&drugId={SelectedStock.DrugId}&take=100"))
            Movements.Add(m);
    }

    [RelayCommand]
    private async Task AdjustBatch()
    {
        if (SelectedBatch == null) { Error = "Select a batch first."; return; }
        var qty = await Dialogs.PromptAsync("Stock adjustment",
            $"{SelectedBatch.DrugName}, batch {SelectedBatch.BatchNo} — now {SelectedBatch.Quantity:0.###}.\nQuantity to add (e.g. 5) or remove (e.g. -3):");
        if (qty == null) return;
        if (!decimal.TryParse(qty, out var change) || change == 0) { Error = "Enter a number like 5 or -3."; return; }
        var reason = await Dialogs.PromptAsync("Stock adjustment", "Reason (physical count, damaged, breakage, expired…):");
        if (reason == null) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<StockBatchDto>("api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = SelectedBatch.Id, QuantityChange = change, Reason = reason });
            await LoadStock();
        }, "Stock adjusted.");
    }

    // ================================================================ expiry

    public ObservableCollection<StockBatchDto> Expiring { get; } = new();
    [ObservableProperty] private int _expiryDays = 90;
    [ObservableProperty] private StockBatchDto? _selectedExpiring;
    [ObservableProperty] private string? _expirySummary;

    partial void OnExpiryDaysChanged(int value) => _ = RunAsync(LoadExpiry);

    [RelayCommand]
    private Task RefreshExpiry() => RunAsync(LoadExpiry);

    private async Task LoadExpiry()
    {
        var rows = await Api.GetAsync<List<StockBatchDto>>($"api/stock/expiry?days={ExpiryDays}");
        Expiring.Clear();
        foreach (var r in rows) Expiring.Add(r);
        ExpirySummary = $"{rows.Count(r => r.IsExpired)} expired batch(es) to remove  ·  {rows.Count(r => !r.IsExpired)} expiring within {ExpiryDays} days  ·  " +
                        $"value ₹ {rows.Sum(r => r.Quantity * r.PurchaseRate):#,##0.00}";
    }

    /// <summary>Sends the selected batch (or part of it) back to its vendor and offers to print the debit note.</summary>
    [RelayCommand]
    private async Task ReturnToVendor()
    {
        var b = SelectedExpiring;
        if (b == null) { Error = "Select a batch."; return; }
        var vendor = Vendors.FirstOrDefault(v => v.Id == b.VendorId);
        if (vendor == null)
        {
            var code = await Dialogs.PromptAsync("Return to vendor", $"The vendor of batch {b.BatchNo} is not recorded (opening stock).\nEnter the vendor code:");
            if (code == null) return;
            vendor = Vendors.FirstOrDefault(v => v.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
            if (vendor == null) { Error = $"No vendor with code '{code.Trim()}'."; return; }
        }
        var qtyText = await Dialogs.PromptAsync("Return to vendor",
            $"{b.DrugName}, batch {b.BatchNo} (exp {b.ExpiryText}) in {b.StoreName}: {b.Quantity:0.###} {b.Unit} in stock.\nQuantity to return to {vendor.Name}:",
            b.Quantity.ToString("0.###"));
        if (qtyText == null) return;
        if (!decimal.TryParse(qtyText, out var qty) || qty <= 0) { Error = "Enter a valid quantity."; return; }
        var reason = await Dialogs.PromptAsync("Return to vendor", "Reason (printed on the debit note):", b.IsExpired ? "Expired stock" : "Short expiry");
        if (reason == null) return;
        PurchaseReturnDto? ret = null;
        if (await RunAsync(async () =>
            {
                ret = await Api.PostAsync<PurchaseReturnDto>("api/purchase-returns", new PurchaseReturnRequest
                {
                    VendorId = vendor.Id, StoreId = b.StoreId, Reason = reason,
                    Items = { new PurchaseReturnLineInput { DrugBatchId = b.Id, Quantity = qty } }
                });
                await LoadExpiry();
            }))
        {
            Info = $"Debit note {ret!.ReturnNo}: ₹ {ret.TotalAmount:#,##0.00} due from {ret.VendorName}.";
            if (await Dialogs.ConfirmAsync("Debit note", $"Print debit note {ret.ReturnNo} to send with the goods?", "Print"))
                await RunAsync(() => Api.OpenPrintAsync($"api/print/purchase-return/{ret.Id}", "DebitNote" + ret.ReturnNo));
        }
    }

    [RelayCommand]
    private async Task WriteOffExpired()
    {
        var b = SelectedExpiring;
        if (b == null) { Error = "Select a batch."; return; }
        if (!b.IsExpired) { Error = "This batch has not expired yet. Return it to the vendor or sell it first."; return; }
        if (!await Dialogs.ConfirmAsync("Write off expired stock", $"Remove {b.Quantity:0.###} {b.Unit} of {b.DrugName} (batch {b.BatchNo}, expired {b.ExpiryText}) from {b.StoreName}?", "Write off")) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<StockBatchDto>("api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = b.Id, QuantityChange = -b.Quantity, Reason = "Expired — written off" });
            await LoadExpiry();
        }, "Expired stock written off.");
    }
}
