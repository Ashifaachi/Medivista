using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Ward / OPD store: see stock, ask the central store for items (indent), and charge consumables used on a patient.</summary>
public partial class WardStockViewModel : ViewModelBase
{
    private List<DrugDto> _drugs = new();

    public ObservableCollection<StoreDto> Stores { get; } = new();
    public ObservableCollection<StoreDto> SupplyStores { get; } = new();
    public ObservableCollection<StockSummaryDto> Stock { get; } = new();
    public ObservableCollection<QtyLine> IndentLines { get; } = new();
    public ObservableCollection<IndentDto> MyIndents { get; } = new();
    public ObservableCollection<PatientListItem> PatientResults { get; } = new();
    public ObservableCollection<QtyLine> IssueLines { get; } = new();
    public DrugFinder IndentFinder { get; }

    [ObservableProperty] private StoreDto? _store;
    [ObservableProperty] private StoreDto? _supplyStore;
    [ObservableProperty] private string? _indentRemarks;
    [ObservableProperty] private StockSummaryDto? _selectedStock;
    [ObservableProperty] private string _patientQuery = "";
    [ObservableProperty] private PatientListItem? _patient;
    [ObservableProperty] private string? _issueRemarks;
    [ObservableProperty] private BillDto? _lastIssue;

    public bool HasLastIssue => LastIssue != null;

    public WardStockViewModel() => IndentFinder = new DrugFinder(() => _drugs);

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            _drugs = await Api.GetAsync<List<DrugDto>>("api/drugs?take=500");
            IndentFinder.Refresh();
            var stores = await Api.GetAsync<List<StoreDto>>("api/stores");
            Stores.Clear(); SupplyStores.Clear();
            foreach (var s in stores) Stores.Add(s);
            foreach (var s in stores.Where(s => s.Type != StoreType.SubStore)) SupplyStores.Add(s);
            Store = stores.FirstOrDefault(s => s.Type == StoreType.SubStore) ?? stores.FirstOrDefault();
            SupplyStore = stores.FirstOrDefault(s => s.Type == StoreType.CentralStore) ?? SupplyStores.FirstOrDefault();
        });
    }

    partial void OnStoreChanged(StoreDto? value) => _ = RunAsync(Reload);

    [RelayCommand]
    private Task Refresh() => RunAsync(Reload);

    private async Task Reload()
    {
        if (Store == null) return;
        Stock.Clear();
        foreach (var s in await Api.GetAsync<List<StockSummaryDto>>($"api/stock?storeId={Store.Id}")) Stock.Add(s);
        MyIndents.Clear();
        foreach (var i in (await Api.GetAsync<List<IndentDto>>($"api/indents?storeId={Store.Id}")).Where(i => i.FromStoreId == Store.Id).Take(30)) MyIndents.Add(i);
    }

    // ---------------- indent

    [RelayCommand]
    private void AddIndentItem()
    {
        var d = IndentFinder.Selected;
        if (d == null || IndentLines.Any(l => l.DrugId == d.Id)) return;
        IndentLines.Add(new QtyLine { DrugId = d.Id, DrugName = d.Name, Unit = d.Unit, Quantity = Math.Max(1, d.ReorderLevel) });
    }

    /// <summary>Asks for everything below its reorder level in this ward.</summary>
    [RelayCommand]
    private Task AddLowItems() => Store == null ? Task.CompletedTask : RunAsync(async () =>
    {
        var low = await Api.GetAsync<List<StockSummaryDto>>($"api/stock?storeId={Store.Id}&belowReorder=true");
        foreach (var s in low.Where(s => IndentLines.All(l => l.DrugId != s.DrugId)))
            IndentLines.Add(new QtyLine { DrugId = s.DrugId, DrugName = s.DrugName, Unit = s.Unit, Quantity = Math.Max(1, s.ReorderLevel * 2 - s.SaleableQuantity) });
        if (low.Count == 0) Info = "Nothing is below its reorder level here.";
    });

    [RelayCommand]
    private void RemoveIndentLine(QtyLine l) => IndentLines.Remove(l);

    [RelayCommand]
    private async Task SendIndent()
    {
        if (Store == null || SupplyStore == null) { Error = "Choose your ward store and the store to ask."; return; }
        if (IndentLines.Count == 0) { Error = "Add the items you need."; return; }
        IndentDto? i = null;
        if (await RunAsync(async () => i = await Api.PostAsync<IndentDto>("api/indents", new CreateIndentRequest
            {
                FromStoreId = Store.Id, ToStoreId = SupplyStore.Id, Remarks = IndentRemarks,
                Items = IndentLines.Select(l => new StockQtyInput { DrugId = l.DrugId, Quantity = l.Quantity }).ToList()
            })))
        {
            Info = $"Indent {i!.IndentNo} sent to {i.ToStoreName}.";
            IndentLines.Clear(); IndentRemarks = null;
            await RunAsync(Reload);
        }
    }

    // ---------------- consumables used on a patient

    [RelayCommand]
    private Task SearchPatient() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery)}&pageSize=20");
        PatientResults.Clear();
        foreach (var p in r.Items) PatientResults.Add(p);
        if (r.Items.Count == 1) Patient = r.Items[0];
    });

    [RelayCommand]
    private void AddIssueItem(StockSummaryDto? s)
    {
        s ??= SelectedStock;
        if (s == null) return;
        var existing = IssueLines.FirstOrDefault(l => l.DrugId == s.DrugId);
        if (existing != null) { existing.Quantity += 1; return; }
        IssueLines.Add(new QtyLine { DrugId = s.DrugId, DrugName = s.DrugName, Unit = s.Unit, Pending = s.SaleableQuantity });
    }

    [RelayCommand]
    private void RemoveIssueLine(QtyLine l) => IssueLines.Remove(l);

    [RelayCommand]
    private async Task IssueToPatient()
    {
        if (Store == null) return;
        if (Patient == null) { Error = "Select the patient."; return; }
        if (IssueLines.Count == 0) { Error = "Double-click the items used."; return; }
        BillDto? b = null;
        if (await RunAsync(async () => b = await Api.PostAsync<BillDto>("api/pharmacy/patient-issue", new PatientIssueRequest
            {
                PatientId = Patient.Id, StoreId = Store.Id, Remarks = IssueRemarks,
                Items = IssueLines.Select(l => new StockQtyInput { DrugId = l.DrugId, Quantity = l.Quantity }).ToList()
            })))
        {
            LastIssue = b;
            OnPropertyChanged(nameof(HasLastIssue));
            Info = $"{b!.Items.Count} item(s) charged to {b.PatientName} on bill {b.BillNo} (₹ {b.NetAmount:0.00}, collect at billing).";
            IssueLines.Clear(); IssueRemarks = null;
            await RunAsync(Reload);
        }
    }

    [RelayCommand]
    private Task PrintIssue() => LastIssue == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{LastIssue.Id}", "Bill" + LastIssue.BillNo));
}
