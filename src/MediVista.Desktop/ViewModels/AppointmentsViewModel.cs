using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class AppointmentsViewModel : ViewModelBase
{
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    public ObservableCollection<SlotDto> Slots { get; } = new();
    public ObservableCollection<AppointmentDto> Appointments { get; } = new();
    public AppointmentSource[] Sources { get; } = Enum.GetValues<AppointmentSource>();

    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private DoctorDto? _doctor;
    [ObservableProperty] private SlotDto? _slot;
    [ObservableProperty] private string _patientQuery = "";
    [ObservableProperty] private PatientListItem? _patient;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _remarks;
    [ObservableProperty] private AppointmentSource _source = AppointmentSource.Phone;
    [ObservableProperty] private AppointmentDto? _selected;
    [ObservableProperty] private string _slotInfo = "";

    public bool HasSlot => Slot != null;
    public bool HasPatient => Patient != null;

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            foreach (var d in await Lookups.Doctors()) Doctors.Add(d);
        });
        await LoadList();
    }

    partial void OnDateChanged(DateTime? value) { _ = LoadSlots(); _ = LoadList(); }
    partial void OnDoctorChanged(DoctorDto? value) { _ = LoadSlots(); _ = LoadList(); }
    partial void OnSlotChanged(SlotDto? value) => OnPropertyChanged(nameof(HasSlot));
    partial void OnPatientChanged(PatientListItem? value) => OnPropertyChanged(nameof(HasPatient));

    private DateOnly Day => DateOnly.FromDateTime((Date ?? DateTime.Today).Date);

    private Task LoadSlots() => RunAsync(async () =>
    {
        Slots.Clear();
        Slot = null;
        if (Doctor == null) { SlotInfo = "Choose a doctor to see free time slots."; return; }
        var list = await Api.GetAsync<List<SlotDto>>($"api/doctors/{Doctor.Id}/slots?date={Day:yyyy-MM-dd}");
        foreach (var s in list) Slots.Add(s);
        SlotInfo = list.Count == 0 ? "Doctor is not available on this day (no OP schedule or on leave)."
                                   : $"{list.Count(s => s.IsAvailable)} of {list.Count} slots free. Click a free slot.";
    });

    [RelayCommand]
    private Task LoadList() => RunAsync(async () =>
    {
        var url = $"api/appointments?date={Day:yyyy-MM-dd}" + (Doctor != null ? $"&doctorId={Doctor.Id}" : "");
        Appointments.Clear();
        foreach (var a in await Api.GetAsync<List<AppointmentDto>>(url)) Appointments.Add(a);
    });

    [RelayCommand]
    private void PickSlot(SlotDto s)
    {
        if (s.IsAvailable) Slot = s;
    }

    [RelayCommand]
    private Task FindPatient() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(PatientQuery)}&pageSize=5");
        Patient = r.Items.FirstOrDefault();
        if (Patient == null) Error = "Not registered — enter name and phone below to book for a new patient.";
        else { Name = Patient.FullName; Phone = Patient.Phone; }
    });

    [RelayCommand]
    private async Task Book()
    {
        if (Doctor == null || Slot == null) { Error = "Choose a doctor and a free slot."; return; }
        var req = new CreateAppointmentRequest
        {
            PatientId = Patient?.Id, PatientName = Name, Phone = Phone, DoctorId = Doctor.Id, Date = Day,
            SlotTime = Slot.Time, Source = Source, Remarks = Remarks
        };
        AppointmentDto? a = null;
        if (await RunAsync(async () => a = await Api.PostAsync<AppointmentDto>("api/appointments", req)))
        {
            Info = $"Booked {a!.AppointmentNo} at {a.SlotTime:hh\\:mm} with {a.DoctorName}.";
            Patient = null; Name = null; Phone = null; Remarks = null; PatientQuery = "";
            await LoadSlots();
            await LoadList();
        }
    }

    [RelayCommand]
    private async Task Cancel(AppointmentDto a)
    {
        var reason = await Dialogs.PromptAsync("Cancel appointment", $"Cancel {a.AppointmentNo} for {a.PatientName}?\nReason:");
        if (reason == null) return;
        if (await RunAsync(() => Api.PostAsync<AppointmentDto>($"api/appointments/{a.Id}/cancel", new StatusChangeRequest { Reason = reason }), "Appointment cancelled."))
        {
            await LoadSlots();
            await LoadList();
        }
    }

    [RelayCommand]
    private async Task NoShow(AppointmentDto a)
    {
        if (await RunAsync(() => Api.PostAsync<AppointmentDto>($"api/appointments/{a.Id}/no-show"), "Marked as no-show.")) await LoadList();
    }

    [RelayCommand]
    private void CheckIn(AppointmentDto a)
    {
        if (a.PatientId is { } pid) MainViewModel.Current?.GoTo("New OP Visit", new OpRegistrationViewModel(pid));
        else MainViewModel.Current?.GoTo("Patients", new PatientsViewModel());
    }
}
