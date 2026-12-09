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

    public OpQueueViewModel()
    {
        _timer.Tick += async (_, _) => { if (!IsBusy) await Refresh(); };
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
    }

    partial void OnDateChanged(DateTime? value) => _ = Refresh();
    partial void OnDoctorChanged(DoctorDto? value) => _ = Refresh();
    partial void OnStatusFilterChanged(string value) => _ = Refresh();

    [RelayCommand]
    private Task Refresh() => RunAsync(async () =>
    {
        var url = $"api/op-visits?date={(Date ?? DateTime.Today):yyyy-MM-dd}";
        if (Doctor is { Id: > 0 } d) url += $"&doctorId={d.Id}";
        if (StatusFilter is not ("Active" or "All")) url += $"&status={StatusFilter}";
        var list = await Api.GetAsync<List<OpVisitDto>>(url);
        if (StatusFilter == "Active") list = list.Where(v => v.Status is not (VisitStatus.Completed or VisitStatus.Cancelled)).ToList();
        var keep = Selected?.Id;
        Visits.Clear();
        foreach (var v in list) Visits.Add(v);
        Summary = $"{list.Count} patient(s)  ·  waiting {list.Count(v => v.Status == VisitStatus.Waiting)}  ·  vitals done {list.Count(v => v.Status == VisitStatus.VitalsDone)}  ·  with doctor {list.Count(v => v.Status == VisitStatus.InConsultation)}";
        if (keep != null) Selected = Visits.FirstOrDefault(v => v.Id == keep);
    });

    partial void OnSelectedChanged(OpVisitDto? value)
    {
        OnPropertyChanged(nameof(HasSelection));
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
        await RunAsync(async () => Replace(await Api.PutAsync<OpVisitDto>($"api/op-visits/{Selected.Id}/consultation", Consult)),
            complete ? "Consultation completed." : "Notes saved.");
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
