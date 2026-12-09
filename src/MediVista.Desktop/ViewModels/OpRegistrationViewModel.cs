using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class OpRegistrationViewModel : ViewModelBase
{
    private readonly int? _initialPatientId;
    private List<DoctorDto> _allDoctors = new();
    private List<AppointmentDto> _todayAppointments = new();

    public ObservableCollection<PatientListItem> Results { get; } = new();
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    public List<DepartmentDto> Departments { get; private set; } = new();

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private PatientListItem? _selectedResult;
    [ObservableProperty] private PatientDto? _patient;
    [ObservableProperty] private DepartmentDto? _department;
    [ObservableProperty] private DoctorDto? _doctor;
    [ObservableProperty] private VisitTypePreview? _preview;
    [ObservableProperty] private bool _isEmergency;
    [ObservableProperty] private string? _chiefComplaint;
    [ObservableProperty] private string? _referredBy;
    [ObservableProperty] private AppointmentDto? _appointment;
    [ObservableProperty] private bool _collectPayment = true;
    [ObservableProperty] private PaymentMode _payMode = PaymentMode.Cash;
    [ObservableProperty] private decimal _payAmount;
    [ObservableProperty] private string? _payReference;
    [ObservableProperty] private OpVisitCreatedResponse? _created;

    public bool HasPatient => Patient != null;
    public bool HasCreated => Created != null;
    public bool HasAllergy => !string.IsNullOrWhiteSpace(Patient?.Allergies);
    public string Fee => Preview == null ? "-" : IsEmergency ? $"₹ {Doctor?.ConsultationFee:0.00}" : $"₹ {Preview.Fee:0.00}";

    public OpRegistrationViewModel() { }
    public OpRegistrationViewModel(int patientId) => _initialPatientId = patientId;

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Departments = (await Lookups.Departments()).Where(d => d.Type == DepartmentType.Clinical).ToList();
            Departments.Insert(0, new DepartmentDto { Id = 0, Name = "All departments" });
            OnPropertyChanged(nameof(Departments));
            _allDoctors = await Lookups.Doctors();
            Department = Departments[0];
            _todayAppointments = await Api.GetAsync<List<AppointmentDto>>($"api/appointments?date={DateTime.Today:yyyy-MM-dd}&status=Booked");
            if (_initialPatientId is { } id) await LoadPatient(id);
        });
    }

    partial void OnDepartmentChanged(DepartmentDto? value)
    {
        Doctors.Clear();
        foreach (var d in _allDoctors.Where(d => value == null || value.Id == 0 || d.DepartmentId == value.Id)) Doctors.Add(d);
    }

    [RelayCommand]
    private Task Search() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(Query)}&pageSize=30");
        Results.Clear();
        foreach (var p in r.Items) Results.Add(p);
        if (r.Items.Count == 0) Error = "No patient found. Register the patient first (Patients → + New).";
        else if (r.Items.Count == 1) SelectedResult = r.Items[0];
    });

    partial void OnSelectedResultChanged(PatientListItem? value)
    {
        if (value != null) _ = RunAsync(() => LoadPatient(value.Id));
    }

    private async Task LoadPatient(int id)
    {
        Patient = await Api.GetAsync<PatientDto>($"api/patients/{id}");
        Created = null;
        OnPropertyChanged(nameof(HasPatient));
        OnPropertyChanged(nameof(HasAllergy));
        // If this patient booked an appointment for today, pick it (and its doctor) automatically.
        var appt = _todayAppointments.FirstOrDefault(a => a.PatientId == id)
                   ?? _todayAppointments.FirstOrDefault(a => a.PatientId == null && a.Phone == Patient.Phone);
        if (appt != null)
        {
            Department = Departments[0];
            Doctor = Doctors.FirstOrDefault(d => d.Id == appt.DoctorId);
        }
        Appointment = appt;
        await RefreshPreview();
    }

    partial void OnDoctorChanged(DoctorDto? value)
    {
        if (Appointment != null && value?.Id != Appointment.DoctorId) Appointment = null;
        _ = RunAsync(RefreshPreview);
    }

    partial void OnIsEmergencyChanged(bool value) => UpdateAmount();

    private async Task RefreshPreview()
    {
        Preview = Patient != null && Doctor != null
            ? await Api.GetAsync<VisitTypePreview>($"api/op-visits/preview?patientId={Patient.Id}&doctorId={Doctor.Id}")
            : null;
        UpdateAmount();
    }

    private void UpdateAmount()
    {
        PayAmount = Preview == null ? 0 : IsEmergency ? Doctor?.ConsultationFee ?? 0 : Preview.Fee;
        OnPropertyChanged(nameof(Fee));
    }

    [RelayCommand]
    private async Task Create()
    {
        if (Patient == null) { Error = "Select a patient."; return; }
        if (Doctor == null) { Error = "Select a doctor."; return; }
        var req = new CreateOpVisitRequest
        {
            PatientId = Patient.Id, DoctorId = Doctor.Id, IsEmergency = IsEmergency, ChiefComplaint = ChiefComplaint,
            ReferredBy = ReferredBy, AppointmentId = Appointment?.Id, CreateBill = true,
            Payment = CollectPayment && PayAmount > 0 ? new PaymentInput { Mode = PayMode, Amount = PayAmount, Reference = PayReference } : null
        };
        await RunAsync(async () =>
        {
            Created = await Api.PostAsync<OpVisitCreatedResponse>("api/op-visits", req);
            OnPropertyChanged(nameof(HasCreated));
            if (Appointment != null) _todayAppointments.RemoveAll(a => a.Id == Appointment.Id);
        });
    }

    [RelayCommand]
    private Task PrintToken() => Created == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/token/{Created.Visit.Id}", "Token" + Created.Visit.TokenNo));

    [RelayCommand]
    private Task PrintSheet() => Created == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/prescription/{Created.Visit.Id}", "OPSheet" + Created.Visit.VisitNo));

    [RelayCommand]
    private Task PrintBill() => Created?.Bill == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{Created.Bill.Id}", "Bill" + Created.Bill.BillNo));

    [RelayCommand]
    private void Next()
    {
        Created = null; Patient = null; Preview = null; Appointment = null; SelectedResult = null;
        ChiefComplaint = null; ReferredBy = null; IsEmergency = false; PayReference = null; Query = "";
        Results.Clear();
        OnPropertyChanged(nameof(HasCreated));
        OnPropertyChanged(nameof(HasPatient));
        OnPropertyChanged(nameof(HasAllergy));
    }
}
