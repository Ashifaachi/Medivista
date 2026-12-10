using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class PoLine : ObservableObject
{
    public int DrugId { get; init; }
    public string DrugName { get; init; } = "";
    public decimal Received { get; init; }
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _rate;
    [ObservableProperty] private decimal _gstPercent;
    public decimal Amount => Math.Round(Quantity * Rate * (1 + GstPercent / 100m), 2);
    public event Action? Changed;
    partial void OnQuantityChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
    partial void OnRateChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
    partial void OnGstPercentChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
}

public partial class GrnLine : ObservableObject
{
    public int DrugId { get; init; }
    public string DrugName { get; init; } = "";
    public int? PurchaseOrderItemId { get; init; }
    [ObservableProperty] private string _batchNo = "";
    [ObservableProperty] private DateTime? _expiry;
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _freeQuantity;
    [ObservableProperty] private decimal _rate;
    [ObservableProperty] private decimal _mrp;
    [ObservableProperty] private decimal _gstPercent;
    public decimal Total => Math.Round(Quantity * Rate * (1 + GstPercent / 100m), 2);
    /// <summary>Profit margin on MRP, to catch typing mistakes.</summary>
    public string MarginText => Mrp <= 0 || Quantity <= 0 ? "" :
        $"{(Mrp - Rate * (1 + GstPercent / 100m) * Quantity / (Quantity + FreeQuantity)) / Mrp * 100m:0}%";
    public event Action? Changed;
    partial void OnQuantityChanged(decimal value) => Touch();
    partial void OnFreeQuantityChanged(decimal value) => Touch();
    partial void OnRateChanged(decimal value) => Touch();
    partial void OnMrpChanged(decimal value) => Touch();
    partial void OnGstPercentChanged(decimal value) => Touch();
    private void Touch() { OnPropertyChanged(nameof(Total)); OnPropertyChanged(nameof(MarginText)); Changed?.Invoke(); }
}

public partial class InventoryViewModel
{
    public static readonly decimal[] GstRates = { 0, 5, 12, 18, 28 };

    // ================================================================ purchase orders

    public DrugFinder PoFinder { get; }
    public ObservableCollection<PurchaseOrderDto> Pos { get; } = new();
    public ObservableCollection<PoLine> PoLines { get; } = new();
    [ObservableProperty] private bool _openPosOnly = true;
    [ObservableProperty] private PurchaseOrderDto? _selectedPo;
    [ObservableProperty] private PurchaseOrderDto? _editingPo;   // null = new order
    [ObservableProperty] private VendorDto? _poVendor;
    [ObservableProperty] private StoreDto? _poStore;
    [ObservableProperty] private DateTime? _poExpected;
    [ObservableProperty] private string? _poRemarks;

    public bool PoEditable => EditingPo == null || EditingPo.Status == PurchaseOrderStatus.Draft;
    public bool PoSaved => EditingPo != null;
    [ObservableProperty] private GrnDto? _selectedGrn;

    [RelayCommand]
    private Task PrintPo() => EditingPo == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/purchase-order/{EditingPo.Id}", "PO" + EditingPo.PoNo));

    [RelayCommand]
    private Task PrintGrn() => SelectedGrn == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/grn/{SelectedGrn.Id}", "GRN" + SelectedGrn.GrnNo));

    public bool PoCanApprove => CanApprove && EditingPo?.Status == PurchaseOrderStatus.Draft;
    public bool PoCanReceive => EditingPo?.Status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartlyReceived;
    public bool PoCanCancel => CanApprove && EditingPo?.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartlyReceived;
    public string PoTitle => EditingPo == null ? "New purchase order" : $"{EditingPo.PoNo} · {EditingPo.Status}" + (EditingPo.ApprovedBy != null ? $" · approved by {EditingPo.ApprovedBy}" : "");
    public string PoTotalText => $"Total with GST: ₹ {PoLines.Sum(l => l.Amount):#,##0.00}";

    partial void OnOpenPosOnlyChanged(bool value) => _ = RunAsync(LoadPos);
    partial void OnSelectedPoChanged(PurchaseOrderDto? value) { if (value != null) ShowPo(value); }
    partial void OnEditingPoChanged(PurchaseOrderDto? value)
    {
        OnPropertyChanged(nameof(PoEditable)); OnPropertyChanged(nameof(PoSaved)); OnPropertyChanged(nameof(PoCanApprove)); OnPropertyChanged(nameof(PoCanReceive));
        OnPropertyChanged(nameof(PoCanCancel)); OnPropertyChanged(nameof(PoTitle));
    }

    private async Task LoadPos()
    {
        var list = await Api.GetAsync<List<PurchaseOrderDto>>($"api/purchase-orders?openOnly={OpenPosOnly}");
        var open = OpenPosOnly ? list : await Api.GetAsync<List<PurchaseOrderDto>>("api/purchase-orders?openOnly=true");
        Pos.Clear();
        IEnumerable<PurchaseOrderDto> shown = list;
        if (OpenPosOnly)
            shown = list.Concat(await Api.GetAsync<List<PurchaseOrderDto>>("api/purchase-orders?status=Draft")).DistinctBy(p => p.Id).OrderByDescending(p => p.Id);
        foreach (var p in shown) Pos.Add(p);
        OpenGrnPos.Clear();
        foreach (var p in open) OpenGrnPos.Add(p);
    }

    private void ShowPo(PurchaseOrderDto po)
    {
        EditingPo = po;
        PoVendor = Vendors.FirstOrDefault(v => v.Id == po.VendorId);
        PoStore = Stores.FirstOrDefault(s => s.Id == po.StoreId);
        PoExpected = po.ExpectedDate?.ToDateTime(TimeOnly.MinValue);
        PoRemarks = po.Remarks;
        PoLines.Clear();
        foreach (var i in po.Items) AddPoLine(new PoLine { DrugId = i.DrugId, DrugName = i.DrugName, Quantity = i.Quantity, Rate = i.Rate, GstPercent = i.GstPercent, Received = i.ReceivedQuantity });
    }

    private void AddPoLine(PoLine l) { l.Changed += () => OnPropertyChanged(nameof(PoTotalText)); PoLines.Add(l); OnPropertyChanged(nameof(PoTotalText)); }

    [RelayCommand]
    private void NewPo()
    {
        SelectedPo = null; EditingPo = null; PoLines.Clear(); PoRemarks = null; PoExpected = null;
        OnPropertyChanged(nameof(PoTotalText));
    }

    [RelayCommand]
    private void AddPoDrug()
    {
        var d = PoFinder.Selected;
        if (d == null || !PoEditable) return;
        if (PoLines.Any(l => l.DrugId == d.Id)) { Error = $"{d.Name} is already on the order."; return; }
        AddPoLine(new PoLine { DrugId = d.Id, DrugName = d.Name, Quantity = Math.Max(d.ReorderLevel, 1), GstPercent = d.GstPercent });
    }

    /// <summary>Fills the order with everything below reorder level in the chosen store.</summary>
    [RelayCommand]
    private Task AddReorderItems() => PoStore == null ? Task.CompletedTask : RunAsync(async () =>
    {
        var low = await Api.GetAsync<List<StockSummaryDto>>($"api/stock?storeId={PoStore.Id}&belowReorder=true");
        var added = 0;
        foreach (var s in low.Where(s => PoLines.All(l => l.DrugId != s.DrugId)))
        {
            var d = _drugs.FirstOrDefault(x => x.Id == s.DrugId);
            AddPoLine(new PoLine { DrugId = s.DrugId, DrugName = s.DrugName, Quantity = Math.Max(1, s.ReorderLevel * 2 - s.SaleableQuantity), GstPercent = d?.GstPercent ?? 12, Rate = s.LastPurchaseRate ?? 0 });
            added++;
        }
        Info = added == 0 ? "Nothing is below its reorder level in this store." : $"{added} item(s) below reorder level added (quantity tops up to twice the reorder level, rate from the last purchase). Check them before saving.";
    });

    [RelayCommand]
    private void RemovePoLine(PoLine l) { if (PoEditable) { PoLines.Remove(l); OnPropertyChanged(nameof(PoTotalText)); } }

    [RelayCommand]
    private async Task SavePo()
    {
        if (PoVendor == null || PoStore == null) { Error = "Choose the vendor and the store."; return; }
        var req = new SavePurchaseOrderRequest
        {
            VendorId = PoVendor.Id, StoreId = PoStore.Id, Remarks = PoRemarks,
            ExpectedDate = PoExpected is { } e ? DateOnly.FromDateTime(e) : null,
            Items = PoLines.Select(l => new PurchaseOrderItemDto { DrugId = l.DrugId, Quantity = l.Quantity, Rate = l.Rate, GstPercent = l.GstPercent }).ToList()
        };
        PurchaseOrderDto? saved = null;
        if (await RunAsync(async () => saved = EditingPo == null
                ? await Api.PostAsync<PurchaseOrderDto>("api/purchase-orders", req)
                : await Api.PutAsync<PurchaseOrderDto>($"api/purchase-orders/{EditingPo.Id}", req)))
        {
            await RunAsync(LoadPos);
            ShowPo(saved!);
            Info = $"Purchase order {saved!.PoNo} saved as draft. A Manager must approve it before the goods come in.";
        }
    }

    [RelayCommand]
    private async Task ApprovePo()
    {
        if (EditingPo == null) return;
        if (!await Dialogs.ConfirmAsync("Approve purchase order", $"Approve {EditingPo.PoNo} for ₹ {EditingPo.TotalAmount:#,##0.00} to {EditingPo.VendorName}?", "Approve")) return;
        PurchaseOrderDto? po = null;
        if (await RunAsync(async () => po = await Api.PostAsync<PurchaseOrderDto>($"api/purchase-orders/{EditingPo.Id}/approve", new { }), "Approved."))
        { ShowPo(po!); await RunAsync(LoadPos); }
    }

    [RelayCommand]
    private async Task CancelPo()
    {
        if (EditingPo == null) return;
        var reason = await Dialogs.PromptAsync("Cancel purchase order", $"Why is {EditingPo.PoNo} being cancelled?");
        if (reason == null) return;
        PurchaseOrderDto? po = null;
        if (await RunAsync(async () => po = await Api.PostAsync<PurchaseOrderDto>($"api/purchase-orders/{EditingPo.Id}/cancel", new ReasonRequest { Reason = reason }), "Cancelled."))
        { ShowPo(po!); await RunAsync(LoadPos); }
    }

    // ================================================================ goods receipt

    public DrugFinder GrnFinder { get; }
    public ObservableCollection<PurchaseOrderDto> OpenGrnPos { get; } = new();
    public ObservableCollection<GrnLine> GrnLines { get; } = new();
    public ObservableCollection<GrnDto> Grns { get; } = new();
    [ObservableProperty] private VendorDto? _grnVendor;
    [ObservableProperty] private StoreDto? _grnStore;
    [ObservableProperty] private PurchaseOrderDto? _grnPo;
    [ObservableProperty] private string _grnInvoiceNo = "";
    [ObservableProperty] private DateTime? _grnInvoiceDate = DateTime.Today;
    [ObservableProperty] private string? _grnRemarks;
    [ObservableProperty] private int _selectedTab;

    public string GrnTotalText => $"Invoice total with GST: ₹ {GrnLines.Sum(l => l.Total):#,##0.00}   ·   {GrnLines.Count} line(s)";

    private async Task LoadGrns()
    {
        Grns.Clear();
        foreach (var g in await Api.GetAsync<List<GrnDto>>($"api/grns?from={DateTime.Today.AddDays(-30):yyyy-MM-dd}")) Grns.Add(g);
    }

    partial void OnGrnPoChanged(PurchaseOrderDto? value)
    {
        if (value == null) return;
        GrnVendor = Vendors.FirstOrDefault(v => v.Id == value.VendorId);
        GrnStore = Stores.FirstOrDefault(s => s.Id == value.StoreId);
        GrnLines.Clear();
        foreach (var i in value.Items.Where(i => i.PendingQuantity > 0))
            AddGrnLine(new GrnLine { DrugId = i.DrugId, DrugName = i.DrugName, PurchaseOrderItemId = i.Id, Quantity = i.PendingQuantity, Rate = i.Rate, GstPercent = i.GstPercent });
    }

    [RelayCommand]
    private void ReceivePo()
    {
        if (EditingPo == null) return;
        GrnPo = OpenGrnPos.FirstOrDefault(p => p.Id == EditingPo.Id);
        SelectedTab = 3;   // Goods receipt tab
    }

    private void AddGrnLine(GrnLine l) { l.Changed += () => OnPropertyChanged(nameof(GrnTotalText)); GrnLines.Add(l); OnPropertyChanged(nameof(GrnTotalText)); }

    [RelayCommand]
    private void AddGrnDrug()
    {
        var d = GrnFinder.Selected;
        if (d == null) return;
        AddGrnLine(new GrnLine { DrugId = d.Id, DrugName = d.Name, GstPercent = d.GstPercent });
    }

    [RelayCommand]
    private void RemoveGrnLine(GrnLine l) { GrnLines.Remove(l); OnPropertyChanged(nameof(GrnTotalText)); }

    [RelayCommand]
    private async Task SaveGrn()
    {
        if (GrnVendor == null || GrnStore == null) { Error = "Choose the vendor and the store."; return; }
        if (GrnLines.Count == 0) { Error = "Add the medicines received."; return; }
        if (GrnLines.FirstOrDefault(l => l.Expiry == null || string.IsNullOrWhiteSpace(l.BatchNo)) is { } bad)
        { Error = $"Enter the batch number and expiry of {bad.DrugName}."; return; }
        var req = new CreateGrnRequest
        {
            VendorId = GrnVendor.Id, StoreId = GrnStore.Id, PurchaseOrderId = GrnPo?.Id, InvoiceNo = GrnInvoiceNo,
            InvoiceDate = DateOnly.FromDateTime(GrnInvoiceDate ?? DateTime.Today), Remarks = GrnRemarks,
            Items = GrnLines.Select(l => new GrnItemInput
            {
                DrugId = l.DrugId, PurchaseOrderItemId = l.PurchaseOrderItemId, BatchNo = l.BatchNo, ExpiryDate = DateOnly.FromDateTime(l.Expiry!.Value),
                Quantity = l.Quantity, FreeQuantity = l.FreeQuantity, PurchaseRate = l.Rate, Mrp = l.Mrp, GstPercent = l.GstPercent
            }).ToList()
        };
        GrnDto? g = null;
        if (await RunAsync(async () => g = await Api.PostAsync<GrnDto>("api/grns", req)))
        {
            Info = $"{g!.GrnNo} saved: ₹ {g.TotalAmount:#,##0.00} received into {g.StoreName}. Stock is updated.";
            GrnLines.Clear(); GrnPo = null; GrnInvoiceNo = ""; GrnRemarks = null;
            OnPropertyChanged(nameof(GrnTotalText));
            await RunAsync(async () => { await LoadGrns(); await LoadPos(); });
            SelectedGrn = Grns.FirstOrDefault(x => x.Id == g.Id);
        }
    }

    // ================================================================ vendors

    [ObservableProperty] private VendorDto? _selectedVendor;
    [ObservableProperty] private VendorDto _vendorForm = new();

    partial void OnSelectedVendorChanged(VendorDto? value)
    {
        if (value == null) return;
        VendorForm = new VendorDto
        {
            Id = value.Id, Code = value.Code, Name = value.Name, Gstin = value.Gstin, DrugLicenseNo = value.DrugLicenseNo,
            ContactPerson = value.ContactPerson, Phone = value.Phone, Email = value.Email, Address = value.Address,
            CreditDays = value.CreditDays, IsActive = value.IsActive
        };
    }

    [RelayCommand]
    private void NewVendor() { SelectedVendor = null; VendorForm = new VendorDto { Code = $"V{Vendors.Count + 1:D3}", CreditDays = 30 }; }

    [RelayCommand]
    private async Task SaveVendor()
    {
        var f = VendorForm;
        if (await RunAsync(async () =>
            {
                if (f.Id == 0) await Api.PostAsync<VendorDto>("api/vendors", f);
                else await Api.PutAsync<VendorDto>($"api/vendors/{f.Id}", f);
                await LoadVendors();
            }, $"Vendor {f.Name} saved."))
            NewVendor();
    }
}
