using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class SaleLine : ObservableObject
{
    public int DrugId { get; init; }
    public string DrugName { get; init; } = "";
    public string Unit { get; init; } = "";
    public DrugSchedule Schedule { get; init; }
    public decimal Available { get; init; }
    public decimal Mrp { get; init; }
    public string? Note { get; init; }
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _discountPercent;

    public string ScheduleText => Schedule == DrugSchedule.None ? "" : "Sch " + Schedule;
    public bool IsScheduled => Schedule != DrugSchedule.None;
    public bool Short => Quantity > Available;
    /// <summary>Estimate at the first batch's MRP; the server prices each batch exactly.</summary>
    public decimal Amount => Math.Round(Quantity * Mrp * (1 - DiscountPercent / 100m), 2);
    public event Action? Changed;
    partial void OnQuantityChanged(decimal value) { OnPropertyChanged(nameof(Amount)); OnPropertyChanged(nameof(Short)); Changed?.Invoke(); }
    partial void OnDiscountPercentChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
}

public partial class ReturnLine : ObservableObject
{
    public int BillItemId { get; init; }
    public string Description { get; init; } = "";
    public string BatchNo { get; init; } = "";
    public decimal Sold { get; init; }
    public decimal Returnable { get; init; }
    public decimal Rate { get; init; }
    [ObservableProperty] private decimal _returnQuantity;
}

public partial class PharmacyViewModel : ViewModelBase
{
    public ObservableCollection<StoreDto> Stores { get; } = new();
    public ObservableCollection<PatientListItem> PatientResults { get; } = new();
    public ObservableCollection<PrescriptionVisitDto> Visits { get; } = new();
    public ObservableCollection<StockSummaryDto> StockResults { get; } = new();
    public ObservableCollection<SaleLine> Lines { get; } = new();
    public ObservableCollection<PaymentLine> Payments { get; } = new();
    public ObservableCollection<ReturnLine> ReturnLines { get; } = new();

    [ObservableProperty] private StoreDto? _store;
    [ObservableProperty] private string _patientQuery = "";
    [ObservableProperty] private PatientListItem? _selectedPatientResult;
    [ObservableProperty] private PatientDto? _patient;
    [ObservableProperty] private PrescriptionVisitDto? _visit;
    [ObservableProperty] private string _drugQuery = "";
    [ObservableProperty] private StockSummaryDto? _selectedStock;
    [ObservableProperty] private string? _prescriberName;
    [ObservableProperty] private string? _prescriptionRef;
    [ObservableProperty] private string? _discountReason;
    [ObservableProperty] private BillDto? _result;

    // returns tab
    [ObservableProperty] private string _returnBillNo = "";
    [ObservableProperty] private BillDto? _returnBill;
    [ObservableProperty] private string? _returnReason;
    [ObservableProperty] private PaymentMode _refundMode = PaymentMode.Cash;

    public bool HasPatient => Patient != null;
    public bool HasVisits => Visits.Count > 0;
    public bool HasResult => Result != null;
    public bool HasReturnBill => ReturnBill != null;
    /// <summary>Medicines the doctor prescribed in the chosen OP visit: these need no separate prescriber.</summary>
    private HashSet<int> _prescribed = new();
    public bool NeedsPrescriber => !ChargeToIp && Lines.Any(l => l.IsScheduled && !_prescribed.Contains(l.DrugId));

    /// <summary>The patient is admitted: medicines can go on the IP account instead of being paid now.</summary>
    [ObservableProperty] private AdmissionDto? _admission;
    [ObservableProperty] private bool _chargeToIp;
    public bool IsInpatient => Admission != null;
    public bool ShowPayment => !ChargeToIp;
    public string AdmissionText => Admission == null ? "" : $"In-patient {Admission.IpNo} · {Admission.BedText} · Dr. {Admission.DoctorName}";
    partial void OnAdmissionChanged(AdmissionDto? value)
    {
        ChargeToIp = value != null;
        OnPropertyChanged(nameof(IsInpatient)); OnPropertyChanged(nameof(AdmissionText));
    }
    partial void OnChargeToIpChanged(bool value) { OnPropertyChanged(nameof(ShowPayment)); OnPropertyChanged(nameof(NeedsPrescriber)); }
    public bool NeedsRxNumber => Lines.Any(l => l.Schedule == DrugSchedule.X);
    public decimal Total => Lines.Sum(l => l.Amount);
    public decimal PaidNow => Payments.Sum(p => p.Amount);
    public string TotalText => $"Total (GST included): ₹ {Total:#,##0.00}   ·   Paying now: ₹ {PaidNow:#,##0.00}   ·   Due: ₹ {Math.Max(0, Total - PaidNow):#,##0.00}";
    public string AllergyText => string.IsNullOrWhiteSpace(Patient?.Allergies) ? "" : "⚠ Allergies: " + Patient!.Allergies;
    public bool HasAllergy => !string.IsNullOrWhiteSpace(Patient?.Allergies);

    private CancellationTokenSource? _searchCts;

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Stores.Clear();
            foreach (var s in (await Api.GetAsync<List<StoreDto>>("api/stores")).Where(s => s.Type == StoreType.Pharmacy)) Stores.Add(s);
            Store = Stores.FirstOrDefault();
            if (Store == null) Error = "No pharmacy store is set up. Add one in Masters → Stores.";
        });
    }

    partial void OnStoreChanged(StoreDto? value) => _ = SearchStock();
    partial void OnVisitChanged(PrescriptionVisitDto? value) { _prescribed = new(); Recalc(); }

    partial void OnDrugQueryChanged(string value)
    {
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        _ = Task.Delay(300, cts.Token).ContinueWith(t => { if (!t.IsCanceled) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = SearchStock()); });
    }

    private async Task SearchStock()
    {
        if (Store == null) return;
        try
        {
            var q = Uri.EscapeDataString(DrugQuery.Trim());
            var rows = await Api.GetAsync<List<StockSummaryDto>>($"api/stock?storeId={Store.Id}&q={q}");
            StockResults.Clear();
            foreach (var r in rows.Take(80)) StockResults.Add(r);
        }
        catch (ApiException ex) { Error = ex.Message; }
    }

    // ---------------- patient

    [RelayCommand]
    private Task SearchPatient() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery)}&pageSize=20");
        PatientResults.Clear();
        foreach (var p in r.Items) PatientResults.Add(p);
        if (r.Items.Count == 1) SelectedPatientResult = r.Items[0];
        if (r.Items.Count == 0) Info = "No patient found. Register the patient at the front office first.";
    });

    partial void OnSelectedPatientResultChanged(PatientListItem? value)
    {
        if (value != null) _ = RunAsync(() => LoadPatient(value.Id));
    }

    private async Task LoadPatient(int id)
    {
        Patient = await Api.GetAsync<PatientDto>($"api/patients/{id}");
        Visits.Clear();
        foreach (var v in await Api.GetAsync<List<PrescriptionVisitDto>>($"api/pharmacy/prescription-visits?patientId={id}")) Visits.Add(v);
        Visit = Visits.FirstOrDefault(v => !v.AlreadySold);
        Admission = await Api.GetAsync<AdmissionDto?>($"api/admissions/patient/{id}/current");
        OnPropertyChanged(nameof(HasPatient));
        OnPropertyChanged(nameof(HasVisits));
        OnPropertyChanged(nameof(AllergyText));
        OnPropertyChanged(nameof(HasAllergy));
    }

    /// <summary>Adds the doctor's prescription with quantities worked out from frequency × days.</summary>
    [RelayCommand]
    private Task LoadPrescription() => Visit == null || Store == null ? Task.CompletedTask : RunAsync(async () =>
    {
        var fill = await Api.GetAsync<List<PrescriptionFillLine>>($"api/pharmacy/prescription/{Visit.OpVisitId}?storeId={Store.Id}");
        var stock = await Api.GetAsync<List<StockSummaryDto>>($"api/stock?storeId={Store.Id}&includeZero=true");
        _prescribed = fill.Where(f => f.DrugId != null).Select(f => f.DrugId!.Value).ToHashSet();
        var missing = new List<string>();
        foreach (var f in fill)
        {
            var s = f.DrugId is { } id ? stock.FirstOrDefault(x => x.DrugId == id) : null;
            if (s == null || f.Available == 0) { missing.Add(f.DrugName + (f.Note != null ? $" ({f.Note})" : "")); continue; }
            if (Lines.Any(l => l.DrugId == s.DrugId)) continue;
            AddLine(s, Math.Min(f.SuggestedQuantity, f.Available), f.Note);
        }
        if (missing.Count > 0) Info = "Not added: " + string.Join("; ", missing);
    });

    // ---------------- lines

    [RelayCommand]
    private void AddStock(StockSummaryDto? s)
    {
        s ??= SelectedStock;
        if (s == null) return;
        if (s.SaleableQuantity <= 0) { Error = $"'{s.DrugName}' is out of stock (or only expired stock is left)."; return; }
        var existing = Lines.FirstOrDefault(l => l.DrugId == s.DrugId);
        if (existing != null) { existing.Quantity += 1; return; }
        AddLine(s, 1, null);
    }

    private void AddLine(StockSummaryDto s, decimal qty, string? note)
    {
        var line = new SaleLine
        {
            DrugId = s.DrugId, DrugName = s.DrugName, Unit = s.Unit, Schedule = s.Schedule, Available = s.SaleableQuantity,
            Mrp = s.Mrp ?? 0, Quantity = qty, Note = note
        };
        line.Changed += Recalc;
        Lines.Add(line);
        Recalc();
    }

    [RelayCommand]
    private void RemoveLine(SaleLine l) { Lines.Remove(l); Recalc(); }

    [RelayCommand]
    private void AddPayment()
    {
        var p = new PaymentLine { Amount = Math.Max(0, Total - PaidNow) };
        p.PropertyChanged += (_, _) => Recalc();
        Payments.Add(p);
        Recalc();
    }

    [RelayCommand]
    private void RemovePayment(PaymentLine p) { Payments.Remove(p); Recalc(); }

    private void Recalc()
    {
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(PaidNow));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(NeedsPrescriber));
        OnPropertyChanged(nameof(NeedsRxNumber));
    }

    [RelayCommand]
    private async Task Sell()
    {
        if (Patient == null) { Error = "Select the patient."; return; }
        if (Store == null) { Error = "Choose the pharmacy store."; return; }
        if (Lines.Count == 0) { Error = "Add at least one medicine."; return; }
        if (Lines.FirstOrDefault(l => l.Short) is { } s) { Error = $"Only {s.Available:0.###} {s.Unit} of '{s.DrugName}' in stock."; return; }
        var req = new PharmacySaleRequest
        {
            PatientId = Patient.Id, StoreId = Store.Id, OpVisitId = ChargeToIp ? null : Visit?.OpVisitId, PrescriberName = PrescriberName,
            AdmissionId = ChargeToIp ? Admission?.Id : null,
            PrescriptionRef = PrescriptionRef, DiscountReason = DiscountReason,
            Items = Lines.Select(l => new PharmacySaleItemInput { DrugId = l.DrugId, Quantity = l.Quantity, DiscountPercent = l.DiscountPercent }).ToList(),
            Payments = ChargeToIp ? new() : Payments.Where(p => p.Amount > 0).Select(p => new PaymentInput { Mode = p.Mode, Amount = p.Amount, Reference = p.Reference }).ToList()
        };
        var saved = false;
        try
        {
            IsBusy = true; Error = null; Info = null;
            Result = await Api.PostAsync<BillDto>("api/pharmacy/sales", req);
            saved = true;
        }
        catch (ApiException ex) when (ex.Message.Contains("ALLERGY WARNING"))
        {
            IsBusy = false;
            if (!await Dialogs.ConfirmAsync("Allergy warning", ex.Message.Replace("ALLERGY WARNING: ", "") +
                    "\n\nGive the medicine anyway (doctor confirmed)? This is recorded in the audit log.", "Give anyway")) return;
            req.AllergyOverride = true;
            saved = await RunAsync(async () => Result = await Api.PostAsync<BillDto>("api/pharmacy/sales", req));
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
        if (saved)
        {
            Info = $"Bill {Result!.BillNo} saved. Net ₹ {Result.NetAmount:0.00}" + (req.AdmissionId != null ? $", charged to IP account {Admission?.IpNo}." : Result.Balance > 0 ? $", due ₹ {Result.Balance:0.00} (on the patient's account)." : ", fully paid.");
            OnPropertyChanged(nameof(HasResult));
            Lines.Clear(); Payments.Clear();
            DiscountReason = null; PrescriberName = null; PrescriptionRef = null;
            Recalc();
            await SearchStock();
            if (Patient != null) await LoadPatient(Patient.Id);
        }
    }

    [RelayCommand]
    private Task PrintReturnBill() => ReturnBill == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{ReturnBill.Id}", "Bill" + ReturnBill.BillNo));

    [RelayCommand]
    private Task PrintBill() => Result == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{Result.Id}", "Bill" + Result.BillNo));

    [RelayCommand]
    private void NewSale()
    {
        Lines.Clear(); Payments.Clear(); Patient = null; Visits.Clear(); Visit = null; Result = null; Admission = null;
        PatientResults.Clear(); PatientQuery = ""; PrescriberName = null; PrescriptionRef = null; DiscountReason = null;
        OnPropertyChanged(nameof(HasPatient)); OnPropertyChanged(nameof(HasVisits)); OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(AllergyText)); OnPropertyChanged(nameof(HasAllergy));
        Recalc();
    }

    // ---------------- returns

    [RelayCommand]
    private Task FindReturnBill() => RunAsync(async () =>
    {
        var no = ReturnBillNo.Trim().ToUpperInvariant();
        if (no.Length == 0) { Error = "Enter the bill number."; return; }
        ShowReturnBill(await Api.GetAsync<BillDto>($"api/pharmacy/sales/find?billNo={Uri.EscapeDataString(no)}"));
    });

    [RelayCommand]
    private Task ReturnLastBill() => Result == null ? Task.CompletedTask : RunAsync(async () =>
    {
        ReturnBillNo = Result.BillNo;
        ShowReturnBill(await Api.GetAsync<BillDto>($"api/pharmacy/sales/find?billNo={Uri.EscapeDataString(Result.BillNo)}"));
    });

    private void ShowReturnBill(BillDto bill)
    {
        ReturnBill = bill;
        ReturnLines.Clear();
        foreach (var i in ReturnBill.Items.Where(i => i.DrugBatchId != null))
            ReturnLines.Add(new ReturnLine
            {
                BillItemId = i.Id, Description = i.Description, BatchNo = i.BatchNo ?? "", Sold = i.Quantity,
                Returnable = i.ReturnableQuantity, Rate = i.Quantity == 0 ? 0 : Math.Round(i.Amount / i.Quantity, 2)
            });
        OnPropertyChanged(nameof(HasReturnBill));
        if (ReturnLines.Count == 0) Info = "This bill has no medicines to return.";
    }

    [RelayCommand]
    private async Task SubmitReturn()
    {
        if (ReturnBill == null) return;
        var lines = ReturnLines.Where(l => l.ReturnQuantity > 0).ToList();
        if (lines.Count == 0) { Error = "Enter the quantity being returned."; return; }
        if (string.IsNullOrWhiteSpace(ReturnReason)) { Error = "Enter the reason for the return."; return; }
        var value = lines.Sum(l => l.ReturnQuantity * l.Rate);
        if (!await Dialogs.ConfirmAsync("Medicine return", $"Take back {lines.Count} item(s) worth about ₹ {value:0.00} on bill {ReturnBill.BillNo}?", "Take back")) return;
        var req = new PharmacyReturnRequest
        {
            Reason = ReturnReason!, RefundMode = RefundMode,
            Items = lines.Select(l => new PharmacyReturnLine { BillItemId = l.BillItemId, Quantity = l.ReturnQuantity }).ToList()
        };
        BillDto? after = null;
        if (await RunAsync(async () => after = await Api.PostAsync<BillDto>($"api/pharmacy/sales/{ReturnBill.Id}/return", req)))
        {
            var refunded = after!.RefundedAmount - ReturnBill.RefundedAmount;
            Info = $"Return saved on {after.BillNo}." + (refunded > 0 ? $" Pay back ₹ {refunded:0.00} ({RefundMode})." : " Adjusted against the amount due.");
            ReturnReason = null;
            ShowReturnBill(after);
            await SearchStock();
        }
    }
}
