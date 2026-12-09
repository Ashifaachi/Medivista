using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class BillLine : ObservableObject
{
    public int? ServiceItemId { get; init; }
    /// <summary>Set when this line bills a test the doctor ordered.</summary>
    public int? OrderItemId { get; init; }
    public string Code { get; init; } = "";
    public ServiceCategory Category { get; init; }
    public decimal TaxPercent { get; init; }
    public bool DiscountAllowed { get; init; } = true;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _rate;
    [ObservableProperty] private decimal _discountPercent;

    public decimal Gross => Math.Round(Quantity * Rate, 2);
    public decimal Amount
    {
        get
        {
            var taxable = Gross - Math.Round(Gross * DiscountPercent / 100m, 2);
            return taxable + Math.Round(taxable * TaxPercent / 100m, 2);
        }
    }
    public event Action? Changed;
    partial void OnQuantityChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
    partial void OnRateChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
    partial void OnDiscountPercentChanged(decimal value) { OnPropertyChanged(nameof(Amount)); Changed?.Invoke(); }
}

public partial class PaymentLine : ObservableObject
{
    [ObservableProperty] private PaymentMode _mode = PaymentMode.Cash;
    [ObservableProperty] private decimal _amount;
    [ObservableProperty] private string? _reference;
}

public partial class BillingViewModel : ViewModelBase
{
    private readonly int? _initialPatientId;
    private List<ServiceItemDto> _services = new();

    public ObservableCollection<PatientListItem> PatientResults { get; } = new();
    public ObservableCollection<ServiceItemDto> ServiceResults { get; } = new();
    public ObservableCollection<BillLine> Lines { get; } = new();
    public ObservableCollection<PaymentLine> Payments { get; } = new();
    /// <summary>Lab / radiology tests the doctor ordered that are not billed yet.</summary>
    public ObservableCollection<OrderItemDto> PendingOrders { get; } = new();
    public bool HasPendingOrders => PendingOrders.Count > 0;
    public string PendingOrdersText => $"Doctor's orders not billed: {string.Join(", ", PendingOrders.Select(o => o.TestName))}";

    [ObservableProperty] private string _patientQuery = "";
    [ObservableProperty] private PatientListItem? _selectedPatientResult;
    [ObservableProperty] private PatientDto? _patient;
    [ObservableProperty] private PatientAccountDto? _account;
    [ObservableProperty] private string _serviceQuery = "";
    [ObservableProperty] private ServiceItemDto? _selectedService;
    [ObservableProperty] private string? _discountReason;
    [ObservableProperty] private BillDto? _result;
    [ObservableProperty] private decimal _advanceAmount;
    [ObservableProperty] private PaymentMode _advanceMode = PaymentMode.Cash;
    [ObservableProperty] private string? _advanceReference;

    public bool HasPatient => Patient != null;
    public bool HasResult => Result != null;
    public decimal Total => Lines.Sum(l => l.Amount);
    public decimal PaidNow => Payments.Sum(p => p.Amount);
    public string TotalText => $"Estimated total: ₹ {Total:#,##0.00}   ·   Paying now: ₹ {PaidNow:#,##0.00}   ·   Balance: ₹ {Total - PaidNow:#,##0.00}";

    public BillingViewModel() { }
    public BillingViewModel(int patientId) => _initialPatientId = patientId;

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            _services = await Lookups.Services();
            FilterServices();
            if (_initialPatientId is { } id) await LoadPatient(id);
        });
    }

    partial void OnServiceQueryChanged(string value) => FilterServices();

    private void FilterServices()
    {
        ServiceResults.Clear();
        var q = ServiceQuery.Trim();
        foreach (var s in _services.Where(s => q.Length == 0 || s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Code.StartsWith(q, StringComparison.OrdinalIgnoreCase)).Take(60))
            ServiceResults.Add(s);
    }

    [RelayCommand]
    private Task SearchPatient() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery)}&pageSize=20");
        PatientResults.Clear();
        foreach (var p in r.Items) PatientResults.Add(p);
        if (r.Items.Count == 1) SelectedPatientResult = r.Items[0];
    });

    partial void OnSelectedPatientResultChanged(PatientListItem? value)
    {
        if (value != null) _ = RunAsync(() => LoadPatient(value.Id));
    }

    private async Task LoadPatient(int id)
    {
        Patient = await Api.GetAsync<PatientDto>($"api/patients/{id}");
        Account = await Api.GetAsync<PatientAccountDto>($"api/patients/{id}/account");
        OnPropertyChanged(nameof(HasPatient));
        await LoadPendingOrders();
        // Re-price lines already added for the new patient's category.
        foreach (var l in Lines.Where(l => l.ServiceItemId != null))
            if (_services.FirstOrDefault(s => s.Id == l.ServiceItemId) is { } s) l.Rate = RateFor(s);
    }

    private async Task LoadPendingOrders()
    {
        PendingOrders.Clear();
        if (Patient != null)
            foreach (var o in await Api.GetAsync<List<OrderItemDto>>($"api/orders/pending-billing?patientId={Patient.Id}"))
                PendingOrders.Add(o);
        OnPropertyChanged(nameof(HasPendingOrders));
        OnPropertyChanged(nameof(PendingOrdersText));
    }

    [RelayCommand]
    private void AddOrderedTests()
    {
        foreach (var o in PendingOrders)
        {
            if (Lines.Any(l => l.OrderItemId == o.Id)) continue;
            var s = _services.FirstOrDefault(x => x.Id == o.ServiceItemId);
            if (s == null) continue;
            var line = new BillLine
            {
                ServiceItemId = s.Id, OrderItemId = o.Id, Code = s.Code, Category = s.Category, TaxPercent = s.TaxPercent,
                DiscountAllowed = s.DiscountAllowed, Description = s.Name, Rate = RateFor(s)
            };
            Watch(line);
            Lines.Add(line);
        }
        Recalc();
    }

    private decimal RateFor(ServiceItemDto s) =>
        s.Tariffs.FirstOrDefault(t => t.PatientCategoryId == Patient?.PatientCategoryId)?.Rate ?? s.Rate;

    [RelayCommand]
    private void AddService(ServiceItemDto? s)
    {
        s ??= SelectedService;
        if (s == null) return;
        var existing = Lines.FirstOrDefault(l => l.ServiceItemId == s.Id && l.OrderItemId == null);
        if (existing != null) { existing.Quantity += 1; return; }
        var line = new BillLine
        {
            ServiceItemId = s.Id, Code = s.Code, Category = s.Category, TaxPercent = s.TaxPercent,
            DiscountAllowed = s.DiscountAllowed, Description = s.Name, Rate = RateFor(s)
        };
        Watch(line);
        Lines.Add(line);
        Recalc();
    }

    [RelayCommand]
    private void AddManual()
    {
        var line = new BillLine { Description = "Other charges", Category = ServiceCategory.Miscellaneous };
        Watch(line);
        Lines.Add(line);
        Recalc();
    }

    private void Watch(BillLine l) => l.Changed += Recalc;

    [RelayCommand]
    private void RemoveLine(BillLine l) { Lines.Remove(l); Recalc(); }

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
    }

    [RelayCommand]
    private Task SaveDraft() => Submit(false);

    [RelayCommand]
    private Task FinalizeBill() => Submit(true);

    private async Task Submit(bool finalize)
    {
        if (Patient == null) { Error = "Select the patient."; return; }
        if (Lines.Count == 0) { Error = "Add at least one service."; return; }
        if (!finalize && Payments.Any(p => p.Amount > 0)) { Error = "Payments can be taken only when the bill is finalized."; return; }
        var req = new CreateBillRequest
        {
            PatientId = Patient.Id, BillType = BillType.OP, Finalize = finalize, DiscountReason = DiscountReason,
            Items = Lines.Select(l => new BillItemInput
            {
                ServiceItemId = l.ServiceItemId, Description = l.Description, Category = l.Category,
                Quantity = l.Quantity, Rate = l.Rate, DiscountPercent = l.DiscountPercent, OrderItemId = l.OrderItemId
            }).ToList(),
            Payments = Payments.Where(p => p.Amount > 0).Select(p => new PaymentInput { Mode = p.Mode, Amount = p.Amount, Reference = p.Reference }).ToList()
        };
        if (await RunAsync(async () => Result = await Api.PostAsync<BillDto>("api/bills", req)))
        {
            Info = $"Bill {Result!.BillNo} saved. Net ₹ {Result.NetAmount:0.00}, balance ₹ {Result.Balance:0.00}.";
            OnPropertyChanged(nameof(HasResult));
            Lines.Clear(); Payments.Clear(); DiscountReason = null;
            Recalc();
            Account = await Api.GetAsync<PatientAccountDto>($"api/patients/{Patient.Id}/account");
            await LoadPendingOrders();
        }
    }

    [RelayCommand]
    private Task PrintBill() => Result == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{Result.Id}", "Bill" + Result.BillNo));

    [RelayCommand]
    private async Task DepositAdvance()
    {
        if (Patient == null) return;
        PaymentDto? p = null;
        if (await RunAsync(async () => p = await Api.PostAsync<PaymentDto>("api/advances", new AdvanceDepositRequest
            {
                PatientId = Patient.Id, Amount = AdvanceAmount, Mode = AdvanceMode, Reference = AdvanceReference
            })))
        {
            Info = $"Advance {p!.ReceiptNo} of ₹ {p.Amount:0.00} received.";
            AdvanceAmount = 0; AdvanceReference = null;
            Account = await Api.GetAsync<PatientAccountDto>($"api/patients/{Patient.Id}/account");
            await RunAsync(() => Api.OpenPrintAsync($"api/print/receipt/{p.Id}", "Advance" + p.ReceiptNo));
        }
    }
}
