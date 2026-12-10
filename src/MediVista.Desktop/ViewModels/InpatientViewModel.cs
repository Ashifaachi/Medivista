using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Bed board, admission, and the in-patient's account up to discharge.</summary>
public partial class InpatientViewModel : ViewModelBase
{
    private static readonly WardDto AllWards = new() { Id = 0, Name = "All wards" };

    public bool CanAdmit => Session.Can(Policies.Admission);
    public bool CanCharge => Session.Can(Policies.IpCharges);
    public bool CanAdvise => Session.Can(Policies.DischargeAdvice);
    public bool CanBill => Session.Can(Policies.Billing);
    public bool CanApprove => Session.Can(Policies.BillApproval);
    public bool CanBedStatus => Session.User?.Role is Roles.Admin or Roles.Manager or Roles.Receptionist or Roles.Nurse;

    public AdmissionType[] AdmissionTypes { get; } = Enum.GetValues<AdmissionType>();
    public DischargeType[] DischargeTypes { get; } = Enum.GetValues<DischargeType>();
    public PaymentMode[] AdvanceModes { get; } = { PaymentMode.Cash, PaymentMode.Card, PaymentMode.UPI, PaymentMode.BankTransfer, PaymentMode.Cheque };

    [ObservableProperty] private int _tab;

    // ---------------- bed board
    public ObservableCollection<WardDto> Wards { get; } = new();
    public ObservableCollection<BedDto> Beds { get; } = new();
    [ObservableProperty] private WardDto? _ward;
    [ObservableProperty] private BedDto? _selectedBed;
    [ObservableProperty] private string? _boardSummary;
    public bool BedFree => SelectedBed?.Status == BedStatus.Available;
    public bool BedOccupied => SelectedBed?.AdmissionId != null;
    public bool BedCleaning => SelectedBed?.Status == BedStatus.Cleaning;
    public bool BedBlocked => SelectedBed?.Status == BedStatus.Blocked;

    // ---------------- admit
    [ObservableProperty] private string _patientQuery = "";
    public ObservableCollection<PatientListItem> PatientResults { get; } = new();
    [ObservableProperty] private PatientListItem? _admitPatient;
    public ObservableCollection<BedDto> FreeBeds { get; } = new();
    [ObservableProperty] private BedDto? _admitBed;
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    [ObservableProperty] private DoctorDto? _admitDoctor;
    [ObservableProperty] private AdmissionType _admitType = AdmissionType.Planned;
    [ObservableProperty] private string? _diagnosis;
    [ObservableProperty] private string? _attendantName;
    [ObservableProperty] private string? _attendantPhone;
    [ObservableProperty] private string? _attendantRelation;
    [ObservableProperty] private bool _isMlc;
    [ObservableProperty] private string? _mlcNo;
    [ObservableProperty] private decimal _advanceAmount;
    [ObservableProperty] private PaymentMode _advanceMode = PaymentMode.Cash;
    [ObservableProperty] private string? _advanceReference;

    // ---------------- in-patients
    public ObservableCollection<AdmissionDto> Admissions { get; } = new();
    [ObservableProperty] private string _admissionQuery = "";
    [ObservableProperty] private bool _currentOnly = true;
    [ObservableProperty] private AdmissionDto? _selectedAdmission;
    [ObservableProperty] private IpAccountDto? _account;
    public ObservableCollection<IpChargeDto> Charges { get; } = new();
    public ObservableCollection<ServiceItemDto> Services { get; } = new();
    [ObservableProperty] private ServiceItemDto? _chargeService;
    [ObservableProperty] private decimal _chargeQuantity = 1;
    [ObservableProperty] private DoctorDto? _chargeDoctor;
    [ObservableProperty] private BedDto? _transferBed;
    [ObservableProperty] private DischargeType _dischargeType = DischargeType.Normal;

    public bool HasAdmission => SelectedAdmission != null;
    private bool IsOpen => SelectedAdmission?.Status is AdmissionStatus.Admitted or AdmissionStatus.DischargeAdvised;
    private bool Billed => SelectedAdmission?.FinalBillId != null;
    public bool ShowCharging => CanCharge && IsOpen && !Billed;
    public bool ShowTransfer => CanAdmit && IsOpen && !Billed;
    public bool ShowAdvise => CanAdvise && SelectedAdmission?.Status == AdmissionStatus.Admitted;
    public bool ShowRevoke => CanAdvise && SelectedAdmission?.Status == AdmissionStatus.DischargeAdvised && !Billed;
    public bool ShowFinalBill => CanBill && SelectedAdmission?.Status == AdmissionStatus.DischargeAdvised && !Billed;
    public bool ShowDischarge => CanAdmit && SelectedAdmission?.Status == AdmissionStatus.DischargeAdvised && Billed;
    public bool ShowCancel => CanAdmit && IsOpen && !Billed;
    public bool ShowPrintBill => Billed;
    public bool ShowInterim => IsOpen && !Billed;
    public string AccountText => Account == null ? "" :
        $"Charges so far ₹ {Account.ChargesTotal:#,##0.00}   ·   " +
        (Account.PharmacyBills.Count > 0 ? $"Pharmacy due ₹ {Account.PharmacyDue:#,##0.00} ({Account.PharmacyBills.Count} bills)   ·   " : "") +
        $"Advance ₹ {Account.AdvanceBalance:#,##0.00}   ·   " +
        (Account.EstimatedDue >= 0 ? $"Estimated due ₹ {Account.EstimatedDue:#,##0.00}" : $"Advance left ₹ {-Account.EstimatedDue:#,##0.00}") +
        "   (category discount on the final bill)";
    public string StatusText => SelectedAdmission == null ? "" : SelectedAdmission.Status switch
    {
        AdmissionStatus.DischargeAdvised when Billed => $"Discharge advised · final bill {SelectedAdmission.FinalBillNo} ready — take the payment, then discharge",
        AdmissionStatus.DischargeAdvised => $"Discharge advised by {SelectedAdmission.DischargeAdvisedBy} at {SelectedAdmission.DischargeAdvisedAt:dd-MM hh:mm tt} — make the final bill",
        AdmissionStatus.Discharged => $"Discharged {SelectedAdmission.DischargedAt:dd-MM-yyyy hh:mm tt} ({SelectedAdmission.DischargeType})",
        AdmissionStatus.Cancelled => $"Cancelled: {SelectedAdmission.CancelReason}",
        _ => $"Admitted · day {SelectedAdmission.DaysAdmitted}"
    };

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Wards.Clear(); Wards.Add(AllWards);
            foreach (var w in await Api.GetAsync<List<WardDto>>("api/wards")) Wards.Add(w);
            Doctors.Clear();
            foreach (var d in (await Api.GetAsync<List<DoctorDto>>("api/doctors")).OrderBy(d => d.FullName)) Doctors.Add(d);
            Services.Clear();
            foreach (var s in (await Api.GetAsync<List<ServiceItemDto>>("api/services")).Where(s => s.Category != ServiceCategory.Room).OrderBy(s => s.Name)) Services.Add(s);
            TestServices.Clear();
            foreach (var s in Services.Where(s => s.Category is ServiceCategory.Laboratory or ServiceCategory.Radiology)) TestServices.Add(s);
            Packages.Clear();
            foreach (var p in await Api.GetAsync<List<IpPackageDto>>("api/ip-packages")) Packages.Add(p);
        });
        _ward = AllWards; OnPropertyChanged(nameof(Ward));
        await RunAsync(async () => { await LoadBoard(); await LoadAdmissions(); });
    }

    partial void OnWardChanged(WardDto? value) => _ = RunAsync(LoadBoard);
    partial void OnTabChanged(int value) { if (value == 2) _ = RunAsync(LoadAdmissions); SummaryTabOpened(value); NursingTabOpened(value); }
    partial void OnSelectedBedChanged(BedDto? value)
    {
        OnPropertyChanged(nameof(BedFree)); OnPropertyChanged(nameof(BedOccupied));
        OnPropertyChanged(nameof(BedCleaning)); OnPropertyChanged(nameof(BedBlocked));
    }
    partial void OnSelectedAdmissionChanged(AdmissionDto? value)
    {
        Account = null; Charges.Clear();
        if (value != null) _ = RunAsync(() => LoadAccount(value.Id));
        _summaryFor = null; _chartFor = null;
        if (Tab == SummaryTab) SummaryTabOpened(Tab); else RefreshSummaryFlags();
        if (Tab == NursingTab) NursingTabOpened(Tab);
        Notify();
    }

    private void Notify()
    {
        foreach (var n in new[] { nameof(HasAdmission), nameof(ShowCharging), nameof(ShowTransfer), nameof(ShowAdvise), nameof(ShowRevoke),
                     nameof(ShowFinalBill), nameof(ShowDischarge), nameof(ShowCancel), nameof(ShowPrintBill), nameof(ShowInterim), nameof(AccountText), nameof(StatusText), nameof(PackageText), nameof(ShowRemovePackage), nameof(ShowOrdering) })
            OnPropertyChanged(n);
    }

    private async Task LoadBoard()
    {
        var all = await Api.GetAsync<List<BedDto>>("api/beds");
        var keep = SelectedBed?.Id;
        Beds.Clear();
        foreach (var b in all.Where(b => Ward is not { Id: > 0 } w || b.WardId == w.Id)) Beds.Add(b);
        SelectedBed = Beds.FirstOrDefault(b => b.Id == keep);
        FreeBeds.Clear();
        foreach (var b in all.Where(b => b.Status == BedStatus.Available)) FreeBeds.Add(b);
        BoardSummary = $"{Beds.Count} beds  ·  {Beds.Count(b => b.AdmissionId != null)} occupied  ·  {Beds.Count(b => b.Status == BedStatus.Available)} free  ·  " +
                       $"{Beds.Count(b => b.Status == BedStatus.Cleaning)} cleaning  ·  {Beds.Count(b => b.Status == BedStatus.Blocked)} blocked  ·  " +
                       $"{Beds.Count(b => b.DischargeAdvised)} discharge advised";
    }

    private async Task LoadAdmissions()
    {
        var keep = SelectedAdmission?.Id;
        var q = Uri.EscapeDataString(AdmissionQuery.Trim());
        var list = await Api.GetAsync<List<AdmissionDto>>($"api/admissions?current={CurrentOnly}&q={q}");
        Admissions.Clear();
        foreach (var a in list) Admissions.Add(a);
        if (keep != null) SelectedAdmission = Admissions.FirstOrDefault(a => a.Id == keep);
    }

    private async Task LoadAccount(int id)
    {
        Account = await Api.GetAsync<IpAccountDto>($"api/admissions/{id}/account");
        Charges.Clear();
        foreach (var c in Account.Charges) Charges.Add(c);
        Notify();
    }

    private async Task Reload(AdmissionDto a)
    {
        await LoadBoard();
        await LoadAdmissions();
        var row = Admissions.FirstOrDefault(x => x.Id == a.Id);
        if (row == null) { Admissions.Insert(0, a); row = a; }
        if (SelectedAdmission?.Id == row.Id) { _selectedAdmission = row; OnPropertyChanged(nameof(SelectedAdmission)); await LoadAccount(row.Id); }
        else SelectedAdmission = row;
    }

    [RelayCommand] private Task Refresh() => RunAsync(async () => { await LoadBoard(); await LoadAdmissions(); });
    [RelayCommand] private void SelectBed(BedDto b) => SelectedBed = b;
    [RelayCommand] private Task SearchAdmissions() => RunAsync(LoadAdmissions);
    partial void OnCurrentOnlyChanged(bool value) => _ = RunAsync(LoadAdmissions);

    // ---------------- bed actions

    [RelayCommand]
    private void AdmitHere()
    {
        if (SelectedBed is not { Status: BedStatus.Available } b) return;
        AdmitBed = FreeBeds.FirstOrDefault(x => x.Id == b.Id);
        Tab = 1;
    }

    [RelayCommand]
    private void OpenPatient()
    {
        if (SelectedBed?.AdmissionId is not { } id) return;
        CurrentOnly = true;
        Tab = 2;
        _ = RunAsync(async () => { await LoadAdmissions(); SelectedAdmission = Admissions.FirstOrDefault(a => a.Id == id); });
    }

    private Task SetBed(BedStatus status, string? note, string done) => SelectedBed == null ? Task.CompletedTask :
        RunAsync(async () => { await Api.PutAsync<BedDto>($"api/beds/{SelectedBed.Id}/status", new BedStatusRequest { Status = status, Note = note }); await LoadBoard(); }, done);

    [RelayCommand] private Task MarkReady() => SetBed(BedStatus.Available, null, "Bed is ready for the next patient.");

    [RelayCommand]
    private async Task BlockBed()
    {
        if (SelectedBed == null) return;
        var why = await Dialogs.PromptAsync("Block bed", $"Why is bed {SelectedBed.BedNo} not to be used (repair, isolation...)?");
        if (why != null) await SetBed(BedStatus.Blocked, why, "Bed blocked.");
    }

    // ---------------- admit

    [RelayCommand]
    private Task SearchPatient() => RunAsync(async () =>
    {
        if (PatientQuery.Trim().Length < 2) { Error = "Type the UHID, phone number or name."; return; }
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery.Trim())}&pageSize=20");
        PatientResults.Clear();
        foreach (var p in r.Items) PatientResults.Add(p);
        if (PatientResults.Count == 1) AdmitPatient = PatientResults[0];
        if (PatientResults.Count == 0) Info = "No patient found. Register the patient first (Patients or New OP Visit).";
    });

    [RelayCommand]
    private async Task Admit()
    {
        if (AdmitPatient == null) { Error = "Select the patient."; return; }
        if (AdmitBed == null) { Error = "Choose a free bed."; return; }
        if (AdmitDoctor == null) { Error = "Choose the admitting doctor."; return; }
        var req = new AdmitRequest
        {
            PatientId = AdmitPatient.Id, BedId = AdmitBed.Id, DoctorId = AdmitDoctor.Id, Type = AdmitType, ProvisionalDiagnosis = Diagnosis,
            AttendantName = AttendantName, AttendantPhone = AttendantPhone, AttendantRelation = AttendantRelation, IsMlc = IsMlc, MlcNo = MlcNo,
            Advance = AdvanceAmount > 0 ? new PaymentInput { Mode = AdvanceMode, Amount = AdvanceAmount, Reference = AdvanceReference } : null
        };
        AdmissionDto? a = null;
        if (await RunAsync(async () => a = await Api.PostAsync<AdmissionDto>("api/admissions", req)))
        {
            Info = $"{a!.PatientName} admitted: {a.IpNo}, {a.BedText}." + (AdvanceAmount > 0 ? $" Advance ₹ {AdvanceAmount:#,##0.00} received." : "");
            var msg = Info;
            AdmitPatient = null; PatientResults.Clear(); PatientQuery = ""; AdmitBed = null; Diagnosis = null; AttendantName = null;
            AttendantPhone = null; AttendantRelation = null; IsMlc = false; MlcNo = null; AdvanceAmount = 0; AdvanceReference = null;
            CurrentOnly = true;
            Tab = 2;
            await RunAsync(() => Reload(a));
            Info = msg;
        }
    }

    // ---------------- account

    [RelayCommand]
    private Task AddCharge() => SelectedAdmission == null || ChargeService == null ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PostAsync<IpChargeDto>($"api/admissions/{SelectedAdmission.Id}/charges",
            new IpChargeInput { ServiceItemId = ChargeService.Id, Quantity = ChargeQuantity, DoctorId = ChargeDoctor?.Id });
        await LoadAccount(SelectedAdmission.Id);
        ChargeQuantity = 1;
    }, $"{ChargeService.Name} added.");

    [RelayCommand]
    private async Task RemoveCharge(IpChargeDto c)
    {
        if (SelectedAdmission == null || c.IsBedCharge || c.IsCancelled) return;
        var why = await Dialogs.PromptAsync("Remove charge", $"Remove '{c.Description}' (₹ {c.Amount:0.00})?\nReason:");
        if (why == null) return;
        var id = SelectedAdmission.Id;
        await RunAsync(async () =>
        {
            await Api.PostAsync<IpChargeDto>($"api/admissions/{id}/charges/{c.Id}/cancel", new ReasonRequest { Reason = why });
            await LoadAccount(id);
        }, "Charge removed.");
    }

    [RelayCommand]
    private async Task Transfer()
    {
        if (SelectedAdmission == null) return;
        if (TransferBed == null) { Error = "Choose the new bed."; return; }
        var why = await Dialogs.PromptAsync("Transfer bed", $"Move {SelectedAdmission.PatientName} to {TransferBed.Display}?\nReason:");
        if (why == null) return;
        AdmissionDto? a = null;
        if (await RunAsync(async () => a = await Api.PostAsync<AdmissionDto>($"api/admissions/{SelectedAdmission.Id}/transfer", new TransferBedRequest { BedId = TransferBed.Id, Reason = why })))
        {
            TransferBed = null;
            await RunAsync(() => Reload(a!), $"Moved to {a!.BedText}. The old bed is marked for cleaning.");
        }
    }

    private async Task Act(string url, object body, string done)
    {
        AdmissionDto? a = null;
        if (await RunAsync(async () => a = await Api.PostAsync<AdmissionDto>(url, body))) await RunAsync(() => Reload(a!), done);
    }

    [RelayCommand]
    private async Task AdviseDischarge()
    {
        if (SelectedAdmission == null) return;
        var notes = await Dialogs.PromptAsync("Advise discharge", $"Discharge {SelectedAdmission.PatientName} ({DischargeType})?\nNotes / follow-up advice:", required: false);
        if (notes == null) return;
        await Act($"api/admissions/{SelectedAdmission.Id}/advise-discharge", new DischargeAdviceRequest { Type = DischargeType, Notes = notes },
            "Discharge advised. Billing can make the final bill now.");
    }

    [RelayCommand]
    private Task RevokeAdvice() => SelectedAdmission == null ? Task.CompletedTask :
        Act($"api/admissions/{SelectedAdmission.Id}/revoke-discharge-advice", new { }, "Discharge advice withdrawn.");

    [RelayCommand]
    private async Task FinalBill()
    {
        if (SelectedAdmission == null) return;
        if (!await Dialogs.ConfirmAsync("Final bill", $"Make the final bill for {SelectedAdmission.PatientName} ({SelectedAdmission.IpNo})?\n" +
                                                      "No more charges can be added after this.", "Make final bill")) return;
        BillDto? bill = null;
        var a = SelectedAdmission;
        if (await RunAsync(async () => bill = await Api.PostAsync<BillDto>($"api/admissions/{a.Id}/final-bill", new FinalBillRequest())))
        {
            await RunAsync(async () => await Reload(await Api.GetAsync<AdmissionDto>($"api/admissions/{a.Id}")));
            Info = $"Final bill {bill!.BillNo}: ₹ {bill.NetAmount:#,##0.00}. Take the payment in Bills & Receipts (advance can be used), then discharge.";
            await RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{bill.Id}", "Bill" + bill.BillNo));
        }
    }

    [RelayCommand]
    private Task PrintAdmissionSlip() => SelectedAdmission is not { } a ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/admission/{a.Id}", "Admission" + a.IpNo));

    [RelayCommand]
    private Task PrintInterim() => SelectedAdmission is not { } a ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/ip-interim/{a.Id}", "Interim" + a.IpNo));

    [RelayCommand]
    private Task PrintFinalBill() => SelectedAdmission?.FinalBillId is not { } id ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{id}", "Bill" + SelectedAdmission.FinalBillNo));

    [RelayCommand]
    private async Task Discharge()
    {
        if (SelectedAdmission == null) return;
        var a = SelectedAdmission;
        if (!await Dialogs.ConfirmAsync("Discharge", $"Discharge {a.PatientName} ({a.IpNo}) now? The bed goes for cleaning.", "Discharge")) return;
        try
        {
            IsBusy = true; Error = null;
            var done = await Api.PostAsync<AdmissionDto>($"api/admissions/{a.Id}/discharge", new DischargeRequest { Type = a.DischargeType ?? DischargeType.Normal });
            IsBusy = false;
            await RunAsync(() => Reload(done), $"{a.PatientName} discharged.");
        }
        catch (ApiException ex) when (ex.Message.Contains("still due") && CanApprove)
        {
            IsBusy = false;
            var why = await Dialogs.PromptAsync("Discharge with amount due", ex.Message + "\n\nAllow discharge on credit? Reason:");
            if (why == null) return;
            await Act($"api/admissions/{a.Id}/discharge", new DischargeRequest { Type = a.DischargeType ?? DischargeType.Normal, CreditReason = why },
                $"{a.PatientName} discharged on credit.");
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CancelAdmission()
    {
        if (SelectedAdmission == null) return;
        var why = await Dialogs.PromptAsync("Cancel admission", $"Cancel admission {SelectedAdmission.IpNo} of {SelectedAdmission.PatientName}?\n" +
                                                              "Only within 24 hours and with no charges. Reason:");
        if (why == null) return;
        await Act($"api/admissions/{SelectedAdmission.Id}/cancel", new ReasonRequest { Reason = why }, "Admission cancelled; the bed is free.");
    }
}
