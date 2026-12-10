using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Operation theatre list for a day: book, start (consent + checklist), complete with notes and implants.</summary>
public partial class OtViewModel : ViewModelBase
{
    public bool CanSchedule => Session.Can(Policies.OtSchedule);
    public bool CanStartRole => Session.Can(Policies.ClinicalRecord);
    public bool CanCompleteRole => Session.Can(Policies.DischargeAdvice);
    public AnaesthesiaType[] AnaesthesiaTypes { get; } = Enum.GetValues<AnaesthesiaType>();

    [ObservableProperty] private DateTime? _date = DateTime.Today;
    public ObservableCollection<SurgeryDto> Surgeries { get; } = new();
    [ObservableProperty] private SurgeryDto? _selected;

    public ObservableCollection<TheatreDto> Theatres { get; } = new();
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    public ObservableCollection<ServiceItemDto> Procedures { get; } = new();
    public ObservableCollection<AdmissionDto> Patients { get; } = new();

    // booking form
    [ObservableProperty] private AdmissionDto? _fPatient;
    [ObservableProperty] private TheatreDto? _fTheatre;
    [ObservableProperty] private ServiceItemDto? _fProcedure;
    [ObservableProperty] private string? _fProcedureName;
    [ObservableProperty] private DoctorDto? _fSurgeon;
    [ObservableProperty] private DoctorDto? _fAnaesthetist;
    [ObservableProperty] private AnaesthesiaType _fType = AnaesthesiaType.General;
    [ObservableProperty] private TimeSpan? _fTime = new TimeSpan(9, 0, 0);
    [ObservableProperty] private decimal? _fMinutes = 60;
    [ObservableProperty] private string? _fAssistant;
    [ObservableProperty] private string? _fDiagnosis;

    // conduct
    [ObservableProperty] private bool _consent;
    [ObservableProperty] private bool _checklist;
    [ObservableProperty] private string? _opNotes;
    [ObservableProperty] private string? _anaesNotes;
    [ObservableProperty] private string? _complications;
    public ObservableCollection<ImplantDto> Implants { get; } = new();

    public bool IsNew => Selected == null;
    public bool HasSelected => Selected != null;
    public bool ShowStart => CanStartRole && Selected?.Status == SurgeryStatus.Scheduled;
    public bool ShowCancel => CanSchedule && Selected?.Status == SurgeryStatus.Scheduled;
    public bool ShowCancelOnly => ShowCancel && !ShowStart;
    public bool ShowComplete => CanCompleteRole && Selected?.Status == SurgeryStatus.InProgress;
    public bool ShowNotes => Selected?.Status == SurgeryStatus.Completed;
    public string SelectedTitle => Selected == null ? "" : $"{Selected.SurgeryNo} · {Selected.ProcedureName}";
    public string SelectedInfo => Selected == null ? "" :
        $"{Selected.PatientName} ({Selected.Uhid}) · {Selected.IpNo} · {Selected.BedText}\n" +
        $"{Selected.TheatreName} · {Selected.ScheduledAt:dd-MM-yyyy} {Selected.TimeText}\n" +
        $"Surgeon: Dr. {Selected.SurgeonName}" + (Selected.AssistantName is { } asst ? $" · Assistant: {asst}" : "") + "\n" +
        $"Anaesthesia: {Selected.AnaesthesiaType}" + (Selected.AnaesthetistName is { } an ? $" by Dr. {an}" : "") + "\n" +
        $"Pre-op diagnosis: {Selected.PreOpDiagnosis}\n" +
        Selected.Status switch
        {
            SurgeryStatus.InProgress => $"In progress since {Selected.StartedAt:hh:mm tt} · consent ✓ · checklist ✓",
            SurgeryStatus.Completed => $"Done {Selected.StartedAt:hh:mm tt}–{Selected.EndedAt:hh:mm tt} ({Selected.ActualMinutes} min) · charges posted to the IP account",
            SurgeryStatus.Cancelled => $"Cancelled: {Selected.CancelReason}",
            _ => "Scheduled"
        };
    public string CompletedNotes => Selected == null ? "" :
        $"Operative notes:\n{Selected.OperativeNotes}" +
        (string.IsNullOrWhiteSpace(Selected.AnaesthesiaNotes) ? "" : $"\n\nAnaesthesia notes:\n{Selected.AnaesthesiaNotes}") +
        (string.IsNullOrWhiteSpace(Selected.Complications) ? "" : $"\n\nComplications: {Selected.Complications}") +
        (Selected.Implants.Count == 0 ? "" : "\n\nImplants:\n" + string.Join("\n", Selected.Implants.Select(i => $"• {i.Name} {i.Manufacturer} S/N {i.SerialNo} × {i.Quantity:0.##}")));

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Theatres.Clear();
        foreach (var t in await Api.GetAsync<List<TheatreDto>>("api/ot/theatres")) Theatres.Add(t);
        Doctors.Clear();
        foreach (var d in await Api.GetAsync<List<DoctorDto>>("api/doctors")) Doctors.Add(d);
        Procedures.Clear();
        foreach (var s in (await Api.GetAsync<List<ServiceItemDto>>("api/services")).Where(s => s.Category == ServiceCategory.Procedure && s.Code.StartsWith("SX")))
            Procedures.Add(s);
        Patients.Clear();
        foreach (var a in (await Api.GetAsync<List<AdmissionDto>>("api/admissions?current=true")).Where(a => a.Status == AdmissionStatus.Admitted))
            Patients.Add(a);
        FTheatre ??= Theatres.FirstOrDefault();
        await LoadDay();
    });

    private async Task LoadDay()
    {
        var keep = Selected?.Id;
        Surgeries.Clear();
        var d = (Date ?? DateTime.Today).ToString("yyyy-MM-dd");
        foreach (var s in await Api.GetAsync<List<SurgeryDto>>($"api/ot/surgeries?date={d}")) Surgeries.Add(s);
        Selected = Surgeries.FirstOrDefault(s => s.Id == keep);
    }

    partial void OnDateChanged(DateTime? value) => _ = RunAsync(LoadDay);

    partial void OnSelectedChanged(SurgeryDto? value)
    {
        Consent = Checklist = false; OpNotes = AnaesNotes = Complications = null; Implants.Clear();
        foreach (var n in new[] { nameof(IsNew), nameof(HasSelected), nameof(ShowStart), nameof(ShowCancel), nameof(ShowCancelOnly), nameof(ShowComplete), nameof(ShowNotes),
                     nameof(SelectedTitle), nameof(SelectedInfo), nameof(CompletedNotes) })
            OnPropertyChanged(n);
    }

    partial void OnFProcedureChanged(ServiceItemDto? value) { if (value != null) FProcedureName = value.Name; }
    partial void OnFPatientChanged(AdmissionDto? value) { if (value != null) FDiagnosis = value.ProvisionalDiagnosis; }

    [RelayCommand] private void NewBooking() => Selected = null;
    [RelayCommand] private Task Refresh() => RunAsync(LoadDay);

    [RelayCommand]
    private Task Book()
    {
        if (FPatient == null) { Error = "Choose the in-patient."; return Task.CompletedTask; }
        if (FTheatre == null || FSurgeon == null) { Error = "Choose the theatre and the surgeon."; return Task.CompletedTask; }
        var at = (Date ?? DateTime.Today).Date + (FTime ?? TimeSpan.FromHours(9));
        return RunAsync(async () =>
        {
            var s = await Api.PostAsync<SurgeryDto>("api/ot/surgeries", new ScheduleSurgeryRequest
            {
                AdmissionId = FPatient.Id, TheatreId = FTheatre.Id, ProcedureServiceId = FProcedure?.Id, ProcedureName = FProcedureName,
                SurgeonId = FSurgeon.Id, AnaesthetistId = FAnaesthetist?.Id, AnaesthesiaType = FType, ScheduledAt = at,
                ExpectedMinutes = (int)(FMinutes ?? 60), AssistantName = FAssistant, PreOpDiagnosis = FDiagnosis
            });
            FPatient = null; FProcedure = null; FProcedureName = null; FAssistant = null; FDiagnosis = null;
            await LoadDay();
            Selected = Surgeries.FirstOrDefault(x => x.Id == s.Id);
            Info = $"{s.SurgeryNo} booked: {s.TheatreName} at {s.ScheduledAt:hh:mm tt}.";
        });
    }

    [RelayCommand]
    private async Task CancelSurgery()
    {
        if (Selected is not { } s) return;
        var reason = await Dialogs.PromptAsync("Cancel surgery", $"Why is {s.SurgeryNo} cancelled?");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<SurgeryDto>($"api/ot/surgeries/{s.Id}/cancel", new ReasonRequest { Reason = reason });
            await LoadDay();
        }, "Surgery cancelled.");
    }

    [RelayCommand]
    private Task StartSurgery() => Selected is not { } s ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PostAsync<SurgeryDto>($"api/ot/surgeries/{s.Id}/start", new StartSurgeryRequest { ConsentTaken = Consent, ChecklistDone = Checklist });
        await LoadDay();
    }, "Surgery started.");

    [RelayCommand] private void AddImplant() => Implants.Add(new ImplantDto());
    [RelayCommand] private void RemoveImplant(ImplantDto i) => Implants.Remove(i);

    [RelayCommand]
    private async Task CompleteSurgery()
    {
        if (Selected is not { } s) return;
        if (!await Dialogs.ConfirmAsync("Complete surgery", "Complete the surgery? Surgery, anaesthesia, OT time and implants go on the patient's IP account.", "Complete")) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<SurgeryDto>($"api/ot/surgeries/{s.Id}/complete", new CompleteSurgeryRequest
            {
                OperativeNotes = OpNotes, AnaesthesiaNotes = AnaesNotes, Complications = Complications,
                Implants = Implants.Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList()
            });
            await LoadDay();
        }, "Surgery completed; charges posted to the IP account.");
    }
}
