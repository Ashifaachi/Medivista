using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class OpQueueViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };

    public ObservableCollection<OpVisitDto> Visits { get; } = new();
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    public string[] StatusFilters { get; } = { "Active", "All", "Waiting", "VitalsDone", "InConsultation", "Completed", "Cancelled" };

    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private DoctorDto? _doctor;
    [ObservableProperty] private string _statusFilter = "Active";
    [ObservableProperty] private OpVisitDto? _selected;
    [ObservableProperty] private VitalsDto _vitals = new();
    [ObservableProperty] private ConsultationRequest _consult = new();
    [ObservableProperty] private DateTime? _followUp;
    [ObservableProperty] private string _summary = "";

    public bool IsDoctor => Session.IsDoctor;
    public bool ShowDoctorFilter => !Session.IsDoctor;
    public bool CanVitals => Session.User?.Role is Roles.Nurse or Roles.Admin or Roles.Manager or Roles.Receptionist or Roles.Doctor;
    public bool CanConsult => Session.Can(Policies.Consultation);
    public bool CanCancel => Session.Can(Policies.FrontOffice);
    public bool HasSelection => Selected != null;

    // ---- Investigations (doctor orders lab / radiology tests)
    private List<ServiceItemDto> _tests = new();
    public ObservableCollection<ServiceItemDto> TestChoices { get; } = new();
    public ObservableCollection<ServiceItemDto> TestsToOrder { get; } = new();
    public ObservableCollection<OrderItemDto> VisitTests { get; } = new();
    public OrderPriority[] Priorities { get; } = Enum.GetValues<OrderPriority>();
    [ObservableProperty] private string _testQuery = "";
    [ObservableProperty] private ServiceItemDto? _selectedTestChoice;
    [ObservableProperty] private OrderPriority _orderPriority = OrderPriority.Routine;
    public bool CanOrder => Session.Can(Policies.OrderTests);
    public bool CanSeeTests => Session.Can(Policies.Investigations);
    public bool ShowTests => HasSelection && CanSeeTests;
    public bool ShowConsult => HasSelection && CanConsult;
    public bool HasVisitTests => VisitTests.Count > 0;

    public OpQueueViewModel()
    {
        // quiet background refresh: no busy flag, and messages on the screen stay
        _timer.Tick += async (_, _) =>
        {
            if (IsBusy) return;
            try { await LoadVisits(); } catch { /* try again on the next tick */ }
        };
        Rx.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRx));
    }

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Doctors.Clear();
            Doctors.Add(new DoctorDto { Id = 0, FullName = "All doctors" });
            foreach (var d in await Lookups.Doctors()) Doctors.Add(d);
#pragma warning disable MVVMTK0034 // set without triggering a second refresh
            _doctor = Doctors[0];
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Doctor));
        });
        await Refresh();
        _timer.Start();
        if (CanOrder)
            await RunAsync(async () =>
            {
                _tests = (await Lookups.Services())
                    .Where(x => x.IsActive && x.Category is ServiceCategory.Laboratory or ServiceCategory.Radiology).ToList();
                FilterTests();
            });
    }

    partial void OnTestQueryChanged(string value) => FilterTests();

    private void FilterTests()
    {
        TestChoices.Clear();
        var q = TestQuery.Trim();
        foreach (var t in _tests.Where(t => q.Length == 0 || t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                            t.Code.StartsWith(q, StringComparison.OrdinalIgnoreCase)).Take(40))
            TestChoices.Add(t);
    }

    private async Task LoadVisitTests()
    {
        VisitTests.Clear();
        if (Selected != null && CanSeeTests)
            await RunAsync(async () =>
            {
                foreach (var o in await Api.GetAsync<List<OrderDto>>($"api/orders?opVisitId={Selected.Id}"))
                    foreach (var i in o.Items) VisitTests.Add(i);
            });
        OnPropertyChanged(nameof(HasVisitTests));
    }

    [RelayCommand]
    private void AddTest(ServiceItemDto? t)
    {
        t ??= SelectedTestChoice;
        if (t != null && TestsToOrder.All(x => x.Id != t.Id)) TestsToOrder.Add(t);
    }

    [RelayCommand]
    private void RemoveTest(ServiceItemDto t) => TestsToOrder.Remove(t);

    [RelayCommand]
    private async Task OrderTests()
    {
        if (Selected == null || TestsToOrder.Count == 0) { Error = "Choose the tests to order."; return; }
        var req = new CreateOrderRequest
        {
            PatientId = Selected.PatientId, OpVisitId = Selected.Id, Priority = OrderPriority,
            ServiceItemIds = TestsToOrder.Select(t => t.Id).ToList(), ClinicalNotes = Consult.Diagnosis
        };
        if (await RunAsync(() => Api.PostAsync<List<OrderDto>>("api/orders", req), $"{TestsToOrder.Count} test(s) ordered. The patient can pay at the billing counter."))
        {
            TestsToOrder.Clear();
            await LoadVisitTests();
        }
    }

    [RelayCommand]
    private async Task OpenTestReport(OrderItemDto t)
    {
        if (t.Status != OrderItemStatus.Validated) { Info = $"{t.TestName}: result not ready yet ({t.Status})."; return; }
        await RunAsync(() => t.Type == InvestigationType.Laboratory
            ? Api.OpenPrintAsync($"api/print/lab-report/{t.OrderId}", "Lab" + t.OrderNo)
            : Api.OpenPrintAsync($"api/print/radiology-report/{t.Id}", "Rad" + t.OrderNo));
    }

    partial void OnDateChanged(DateTime? value) => _ = Refresh();
    partial void OnDoctorChanged(DoctorDto? value) => _ = Refresh();
    partial void OnStatusFilterChanged(string value) => _ = Refresh();

    public override void OnLeave() => _timer.Stop();

    [RelayCommand]
    private Task Refresh() => RunAsync(LoadVisits);

    private async Task LoadVisits()
    {
        var url = $"api/op-visits?date={(Date ?? DateTime.Today):yyyy-MM-dd}";
        if (Doctor is { Id: > 0 } d) url += $"&doctorId={d.Id}";
        if (StatusFilter is not ("Active" or "All")) url += $"&status={StatusFilter}";
        var list = await Api.GetAsync<List<OpVisitDto>>(url);
        if (StatusFilter == "Active") list = list.Where(v => v.Status is not (VisitStatus.Completed or VisitStatus.Cancelled)).ToList();
        Summary = $"{list.Count} patient(s)  ·  waiting {list.Count(v => v.Status == VisitStatus.Waiting)}  ·  vitals done {list.Count(v => v.Status == VisitStatus.VitalsDone)}  ·  with doctor {list.Count(v => v.Status == VisitStatus.InConsultation)}";
        // Keep what the user is typing for the selected patient. Clearing the list makes the grid drop its
        // selection for a moment; that must not reset the vitals / consultation / prescription being typed.
        var keep = Selected;
        _keepEdits = true;
        try
        {
            Visits.Clear();
            foreach (var v in list) Visits.Add(v);
            if (keep != null)
            {
                var row = Visits.FirstOrDefault(v => v.Id == keep.Id);
                if (row == null) { row = keep; Visits.Insert(0, row); }   // e.g. filtered out meanwhile: stay on it until the user moves on
                Selected = row;
            }
        }
        finally { _keepEdits = false; }
    }

    private bool _keepEdits;
    private int? _shownVisitId;

    partial void OnSelectedChanged(OpVisitDto? value)
    {
        if (_keepEdits)
        {
            if (value != null && value.Id == _shownVisitId) _ = LoadVisitTests();
            return;
        }
        _shownVisitId = value?.Id;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(ShowTests));
        OnPropertyChanged(nameof(ShowConsult));
        OnPropertyChanged(nameof(ShowRecord));
        TestsToOrder.Clear();
        _ = LoadVisitTests();
        LoadPrescription(value);
        _ = LoadEmr();
        if (value == null) return;
        Vitals = value.Vitals ?? new VitalsDto();
        Consult = new ConsultationRequest { Diagnosis = value.Diagnosis, ClinicalNotes = value.ClinicalNotes, Advice = value.Advice };
        FollowUp = value.FollowUpDate is { } f ? f.ToDateTime(TimeOnly.MinValue) : null;
    }

    [RelayCommand]
    private async Task SaveVitals()
    {
        if (Selected == null) return;
        await RunAsync(async () =>
        {
            var v = await Api.PutAsync<OpVisitDto>($"api/op-visits/{Selected.Id}/vitals", Vitals);
            Replace(v);
        }, "Vitals saved.");
    }

    [RelayCommand]
    private async Task StartConsult()
    {
        if (Selected == null) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OpVisitDto>($"api/op-visits/{Selected.Id}/start")));
    }

    [RelayCommand]
    private Task SaveConsult() => SaveConsultation(false);

    [RelayCommand]
    private async Task CompleteConsult()
    {
        if (string.IsNullOrWhiteSpace(Consult.Diagnosis) &&
            !await Dialogs.ConfirmAsync("No diagnosis", "Complete the consultation without a diagnosis?", "Complete")) return;
        await SaveConsultation(true);
    }

    private async Task SaveConsultation(bool complete)
    {
        if (Selected == null) return;
        Consult.Complete = complete;
        Consult.FollowUpDate = FollowUp is { } f ? DateOnly.FromDateTime(f.Date) : null;
        Consult.Prescription = Rx.Where(r => !string.IsNullOrWhiteSpace(r.DrugName)).Select(r => r.ToDto()).ToList();
        Consult.AllergyOverride = false;
        var id = Selected.Id;
        var message = complete ? "Consultation completed." : "Notes saved.";
        try
        {
            IsBusy = true; Error = null; Info = null;
            Replace(await Api.PutAsync<OpVisitDto>($"api/op-visits/{id}/consultation", Consult));
            Info = message;
        }
        catch (ApiException ex) when (ex.Message.Contains("ALLERGY WARNING"))
        {
            IsBusy = false;
            if (!await Dialogs.ConfirmAsync("Allergy warning", ex.Message.Replace("ALLERGY WARNING: ", "") + "\n\nPrescribe anyway? This is recorded in the audit log.", "Prescribe anyway")) return;
            Consult.AllergyOverride = true;
            await RunAsync(async () => Replace(await Api.PutAsync<OpVisitDto>($"api/op-visits/{id}/consultation", Consult)), message);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CancelVisit()
    {
        if (Selected == null) return;
        var reason = await Dialogs.PromptAsync("Cancel OP visit", $"Cancel visit {Selected.VisitNo} for {Selected.PatientName}?\nIf the fee was paid, refund it first (Bills).\n\nReason:");
        if (reason == null) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OpVisitDto>($"api/op-visits/{Selected.Id}/cancel", new StatusChangeRequest { Reason = reason })),
            "Visit cancelled.");
    }

    [RelayCommand]
    private Task PrintSheet() => Selected == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/prescription/{Selected.Id}", "OPSheet" + Selected.VisitNo));

    [RelayCommand]
    private Task PrintToken() => Selected == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/token/{Selected.Id}", "Token" + Selected.TokenNo));

    private void Replace(OpVisitDto v)
    {
        var i = Visits.IndexOf(Visits.First(x => x.Id == v.Id));
        Visits[i] = v;
        Selected = v;
    }
}
