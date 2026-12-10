using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Casualty: triage board, quick registration, doctor's notes, MLC, outcome; MLC register.</summary>
public partial class EmergencyViewModel : ViewModelBase
{
    public TriageLevel[] TriageLevels { get; } = Enum.GetValues<TriageLevel>();
    public TriageLevel[] OpenTriageLevels { get; } = Enum.GetValues<TriageLevel>().Where(t => t != TriageLevel.Black).ToArray();
    public ArrivalMode[] ArrivalModes { get; } = Enum.GetValues<ArrivalMode>();
    public Gender[] Genders { get; } = Enum.GetValues<Gender>();
    public ErDisposition[] Dispositions { get; } = Enum.GetValues<ErDisposition>().Where(d => d != ErDisposition.None).ToArray();
    public bool CanMlcRegister => Session.User?.Role is Roles.Admin or Roles.Manager or Roles.Doctor;

    [ObservableProperty] private int _tab;
    [ObservableProperty] private bool _openOnly = true;
    [ObservableProperty] private DateTime? _boardDate = DateTime.Today;
    public ObservableCollection<ErVisitDto> Board { get; } = new();
    [ObservableProperty] private ErVisitDto? _selected;
    public ObservableCollection<DoctorDto> Doctors { get; } = new();

    // registration
    [ObservableProperty] private string _patientQuery = "";
    public ObservableCollection<PatientListItem> PatientResults { get; } = new();
    [ObservableProperty] private PatientListItem? _rPatient;
    [ObservableProperty] private bool _unknownPatient;
    [ObservableProperty] private string? _qName;
    [ObservableProperty] private Gender _qGender = Gender.Male;
    [ObservableProperty] private decimal? _qAge;
    [ObservableProperty] private ArrivalMode _rArrival = ArrivalMode.WalkIn;
    [ObservableProperty] private TriageLevel _rTriage = TriageLevel.Green;
    [ObservableProperty] private string? _rComplaint;
    [ObservableProperty] private decimal? _rPulse;
    [ObservableProperty] private decimal? _rSys;
    [ObservableProperty] private decimal? _rDia;
    [ObservableProperty] private decimal? _rSpo2;
    [ObservableProperty] private decimal? _rRr;
    [ObservableProperty] private decimal? _rGcs;
    [ObservableProperty] private string? _rBroughtBy;
    [ObservableProperty] private string? _rBroughtPhone;
    [ObservableProperty] private bool _rMlc;
    [ObservableProperty] private string? _rPolice;
    [ObservableProperty] private string? _rInjury;

    // selected case
    [ObservableProperty] private TriageLevel _uTriage;
    [ObservableProperty] private DoctorDto? _uDoctor;
    [ObservableProperty] private string? _uNotes;
    [ObservableProperty] private bool _uPolice;
    [ObservableProperty] private ErDisposition _cDisposition = ErDisposition.Discharged;
    [ObservableProperty] private string? _cNote;

    // MLC register
    [ObservableProperty] private DateTime? _mlcFrom = DateTime.Today.AddDays(-30);
    [ObservableProperty] private DateTime? _mlcTo = DateTime.Today;
    public ObservableCollection<MlcRegisterRow> MlcRows { get; } = new();

    public bool IsNew => Selected == null;
    public bool HasSelected => Selected != null;
    public bool IsOpenCase => Selected is { Status: not ErStatus.Closed };
    public bool CanMarkMlc => IsOpenCase && Selected is { IsMlc: false };
    public string SelectedText => Selected == null ? "" :
        $"{Selected.CasualtyNo} · {Selected.PatientName} ({Selected.Uhid}) · {Selected.AgeSex}\n" +
        $"Arrived {Selected.ArrivedAt:dd-MM hh:mm tt} by {Selected.ArrivalMode} · {Selected.TriageText} · waiting {Selected.WaitText}\n" +
        $"Complaint: {Selected.ChiefComplaint}" + (string.IsNullOrEmpty(Selected.VitalsText) ? "" : $"\nVitals: {Selected.VitalsText}") +
        (Selected.BroughtBy is { } b ? $"\nBrought by: {b} {Selected.BroughtByPhone}" : "") +
        (Selected.IsMlc ? $"\nMLC {Selected.MlcNo} · {Selected.PoliceStation} PS · {Selected.InjuryDetails}" +
                          (Selected.PoliceInformedAt is { } pi ? $" · police informed {pi:dd-MM hh:mm tt}" : " · police NOT yet informed") : "") +
        (Selected.DoctorName is { } d ? $"\nSeen by Dr. {d} at {Selected.SeenAt:hh:mm tt}" : "") +
        (Selected.Status == ErStatus.Closed ? $"\nOutcome: {Selected.Disposition} {Selected.DispositionNote} ({Selected.ClosedAt:dd-MM hh:mm tt})" : "");

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Doctors.Clear();
        foreach (var d in await Api.GetAsync<List<DoctorDto>>("api/doctors")) Doctors.Add(d);
        await LoadBoard();
    });

    private async Task LoadBoard()
    {
        var keep = Selected?.Id;
        Board.Clear();
        var url = OpenOnly ? "api/emergency?open=true" : $"api/emergency?open=false&date={(BoardDate ?? DateTime.Today):yyyy-MM-dd}";
        foreach (var v in await Api.GetAsync<List<ErVisitDto>>(url)) Board.Add(v);
        Selected = Board.FirstOrDefault(v => v.Id == keep);
    }

    partial void OnOpenOnlyChanged(bool value) => _ = RunAsync(LoadBoard);
    partial void OnBoardDateChanged(DateTime? value) { if (!OpenOnly) _ = RunAsync(LoadBoard); }
    partial void OnTabChanged(int value) { if (value == 1 && MlcRows.Count == 0 && CanMlcRegister) _ = RunAsync(LoadMlc); }

    partial void OnSelectedChanged(ErVisitDto? v)
    {
        if (v != null)
        {
            UTriage = v.Triage; UDoctor = Doctors.FirstOrDefault(d => d.Id == v.DoctorId); UNotes = v.Notes; UPolice = v.PoliceInformedAt != null;
            CDisposition = ErDisposition.Discharged; CNote = null;
        }
        foreach (var n in new[] { nameof(IsNew), nameof(HasSelected), nameof(IsOpenCase), nameof(CanMarkMlc), nameof(SelectedText) }) OnPropertyChanged(n);
    }

    [RelayCommand] private Task Refresh() => RunAsync(LoadBoard);
    [RelayCommand] private void NewCase() => Selected = null;

    [RelayCommand]
    private Task SearchPatient() => RunAsync(async () =>
    {
        PatientResults.Clear();
        if (string.IsNullOrWhiteSpace(PatientQuery)) return;
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery)}&pageSize=20");
        foreach (var p in r.Items) PatientResults.Add(p);
        RPatient = PatientResults.FirstOrDefault();
        if (r.Items.Count == 0) Info = "Not found. Tick 'New / unknown patient' to register quickly.";
    });

    private static int? I(decimal? d) => d == null ? null : (int)Math.Round(d.Value);

    [RelayCommand]
    private Task Register()
    {
        if (!UnknownPatient && RPatient == null) { Error = "Search the patient, or tick 'New / unknown patient'."; return Task.CompletedTask; }
        return RunAsync(async () =>
        {
            var v = await Api.PostAsync<ErVisitDto>("api/emergency", new ErRegisterRequest
            {
                PatientId = UnknownPatient ? null : RPatient!.Id, QuickName = QName, QuickGender = QGender, QuickAge = I(QAge),
                ArrivalMode = RArrival, Triage = RTriage, ChiefComplaint = RComplaint ?? "", Pulse = I(RPulse), BpSystolic = I(RSys), BpDiastolic = I(RDia),
                SpO2 = I(RSpo2), RespiratoryRate = I(RRr), Gcs = I(RGcs), BroughtBy = RBroughtBy, BroughtByPhone = RBroughtPhone,
                IsMlc = RMlc, PoliceStation = RPolice, InjuryDetails = RInjury
            });
            RPatient = null; PatientResults.Clear(); PatientQuery = ""; UnknownPatient = false; QName = null; QAge = null; RComplaint = null;
            RPulse = RSys = RDia = RSpo2 = RRr = RGcs = null; RBroughtBy = RBroughtPhone = RPolice = RInjury = null; RMlc = false;
            RTriage = TriageLevel.Green; RArrival = ArrivalMode.WalkIn;
            OpenOnly = true;
            await LoadBoard();
            Selected = Board.FirstOrDefault(x => x.Id == v.Id);
            Info = $"{v.CasualtyNo} registered: {v.PatientName}, {v.TriageText}" + (v.IsMlc ? $" · {v.MlcNo}" : "");
        });
    }

    [RelayCommand]
    private Task SaveCase() => Selected is not { } v ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PutAsync<ErVisitDto>($"api/emergency/{v.Id}", new ErUpdateRequest { Triage = UTriage, DoctorId = UDoctor?.Id, Notes = UNotes, PoliceInformed = UPolice });
        await LoadBoard();
    }, "Saved.");

    [RelayCommand]
    private async Task MarkMlc()
    {
        if (Selected is not { } v) return;
        var ps = await Dialogs.PromptAsync("Medico-legal case", "Police station:");
        if (string.IsNullOrWhiteSpace(ps)) return;
        var inj = await Dialogs.PromptAsync("Medico-legal case", "Injury / alleged cause (assault, RTA, poisoning, burns…):", required: false);
        await RunAsync(async () =>
        {
            var r = await Api.PostAsync<ErVisitDto>($"api/emergency/{v.Id}/mlc", new ErMlcRequest { PoliceStation = ps, InjuryDetails = inj });
            await LoadBoard();
            Info = $"MLC number {r.MlcNo}. Inform the police and tick 'Police informed'.";
        });
    }

    [RelayCommand]
    private async Task CloseCase()
    {
        if (Selected is not { } v) return;
        if (!await Dialogs.ConfirmAsync("Close casualty visit", $"Close {v.CasualtyNo} as {CDisposition}?", "Close")) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<ErVisitDto>($"api/emergency/{v.Id}/close", new ErCloseRequest { Disposition = CDisposition, Note = CNote });
            await LoadBoard();
        }, "Casualty visit closed.");
    }

    private async Task LoadMlc()
    {
        MlcRows.Clear();
        foreach (var r in await Api.GetAsync<List<MlcRegisterRow>>($"api/emergency/mlc-register?from={(MlcFrom ?? DateTime.Today):yyyy-MM-dd}&to={(MlcTo ?? DateTime.Today):yyyy-MM-dd}"))
            MlcRows.Add(r);
    }

    [RelayCommand] private Task ShowMlc() => RunAsync(LoadMlc);

    [RelayCommand]
    private Task PrintMlc() => RunAsync(() => Api.OpenPrintAsync(
        $"api/print/mlc-register?from={(MlcFrom ?? DateTime.Today):yyyy-MM-dd}&to={(MlcTo ?? DateTime.Today):yyyy-MM-dd}", "MLC-register"));
}
