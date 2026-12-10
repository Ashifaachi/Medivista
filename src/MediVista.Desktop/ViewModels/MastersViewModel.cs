using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class ScheduleRow : ObservableObject
{
    [ObservableProperty] private DayOfWeek _day = DayOfWeek.Monday;
    [ObservableProperty] private TimeSpan? _start = new(9, 0, 0);
    [ObservableProperty] private TimeSpan? _end = new(13, 0, 0);
    [ObservableProperty] private int _slotMinutes = 10;
    [ObservableProperty] private int _maxPatients = 24;
    [ObservableProperty] private string? _room;
}

public partial class TariffRow : ObservableObject
{
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = "";
    [ObservableProperty] private string? _rate;
}

public partial class MastersViewModel : ViewModelBase
{
    public static DayOfWeek[] Days { get; } = Enum.GetValues<DayOfWeek>();

    // settings
    [ObservableProperty] private HospitalSettingDto _settings = new();
    // departments
    public ObservableCollection<DepartmentDto> Departments { get; } = new();
    [ObservableProperty] private DepartmentDto? _selectedDepartment;
    [ObservableProperty] private DepartmentDto _department = new();
    // doctors
    public ObservableCollection<DoctorDto> Doctors { get; } = new();
    public ObservableCollection<ScheduleRow> Schedules { get; } = new();
    public ObservableCollection<DoctorLeaveDto> Leaves { get; } = new();
    public ObservableCollection<UserDto> DoctorLogins { get; } = new();
    [ObservableProperty] private DoctorDto? _selectedDoctor;
    [ObservableProperty] private DoctorDto _doctor = new();
    [ObservableProperty] private DepartmentDto? _doctorDepartment;
    [ObservableProperty] private UserDto? _doctorLogin;
    [ObservableProperty] private DateTime? _leaveFrom;
    [ObservableProperty] private DateTime? _leaveTo;
    [ObservableProperty] private string? _leaveReason;
    // services
    public ObservableCollection<ServiceItemDto> Services { get; } = new();
    public ObservableCollection<TariffRow> Tariffs { get; } = new();
    [ObservableProperty] private ServiceItemDto? _selectedService;
    [ObservableProperty] private ServiceItemDto _service = new();
    [ObservableProperty] private DepartmentDto? _serviceDepartment;
    [ObservableProperty] private string _serviceFilter = "";
    // categories
    public ObservableCollection<PatientCategoryDto> Categories { get; } = new();
    [ObservableProperty] private PatientCategoryDto? _selectedCategory;
    [ObservableProperty] private PatientCategoryDto _category = new();

    public bool CanEditUsers => Session.Can(Policies.Users);

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Settings = await Api.GetAsync<HospitalSettingDto>("api/settings");
        await ReloadAll();
    });

    private async Task ReloadAll()
    {
        Lookups.Clear();
        Departments.Clear();
        foreach (var d in await Api.GetAsync<List<DepartmentDto>>("api/departments?includeInactive=true")) Departments.Add(d);
        Doctors.Clear();
        foreach (var d in await Api.GetAsync<List<DoctorDto>>("api/doctors?includeInactive=true")) Doctors.Add(d);
        Categories.Clear();
        foreach (var c in await Api.GetAsync<List<PatientCategoryDto>>("api/patient-categories")) Categories.Add(c);
        await LoadServices();
        await LoadDrugs();
        await LoadStores();
        await LoadWards();
        await LoadLabTests();
        if (CanEditUsers)
        {
            DoctorLogins.Clear();
            DoctorLogins.Add(new UserDto { Id = 0, FullName = "(no login)" });
            foreach (var u in (await Api.GetAsync<List<UserDto>>("api/users")).Where(u => u.Role == Roles.Doctor)) DoctorLogins.Add(u);
        }
    }

    private async Task LoadServices()
    {
        Services.Clear();
        foreach (var s in await Api.GetAsync<List<ServiceItemDto>>($"api/services?includeInactive=true&q={Uri.EscapeDataString(ServiceFilter)}")) Services.Add(s);
    }

    // ---------------- settings
    [RelayCommand]
    private Task SaveSettings() => RunAsync(async () =>
    {
        Settings = await Api.PutAsync<HospitalSettingDto>("api/settings", Settings);
        Session.Hospital = Settings;
    }, "Hospital details saved.");

    // ---------------- departments
    partial void OnSelectedDepartmentChanged(DepartmentDto? value)
    {
        if (value != null) Department = new DepartmentDto { Id = value.Id, Code = value.Code, Name = value.Name, Type = value.Type, Description = value.Description, Location = value.Location, Phone = value.Phone, IsActive = value.IsActive };
    }

    [RelayCommand] private void NewDepartment() { SelectedDepartment = null; Department = new DepartmentDto(); }

    [RelayCommand]
    private Task SaveDepartment() => RunAsync(async () =>
    {
        _ = Department.Id == 0 ? await Api.PostAsync<DepartmentDto>("api/departments", Department)
                               : await Api.PutAsync<DepartmentDto>($"api/departments/{Department.Id}", Department);
        await ReloadAll();
    }, "Department saved.");

    // ---------------- doctors
    partial void OnSelectedDoctorChanged(DoctorDto? value)
    {
        if (value == null) return;
        Doctor = new DoctorDto
        {
            Id = value.Id, Code = value.Code, FullName = value.FullName, Qualification = value.Qualification, Specialization = value.Specialization,
            RegistrationNo = value.RegistrationNo, DepartmentId = value.DepartmentId, ConsultationFee = value.ConsultationFee, FollowUpFee = value.FollowUpFee,
            FreeFollowUpDays = value.FreeFollowUpDays, FollowUpValidDays = value.FollowUpValidDays, Phone = value.Phone, Email = value.Email,
            UserId = value.UserId, IsActive = value.IsActive
        };
        DoctorDepartment = Departments.FirstOrDefault(d => d.Id == value.DepartmentId);
        DoctorLogin = DoctorLogins.FirstOrDefault(u => u.Id == (value.UserId ?? 0));
        Schedules.Clear();
        foreach (var s in value.Schedules)
            Schedules.Add(new ScheduleRow { Day = s.DayOfWeek, Start = s.StartTime.ToTimeSpan(), End = s.EndTime.ToTimeSpan(), SlotMinutes = s.SlotMinutes, MaxPatients = s.MaxPatients, Room = s.Room });
        _ = RunAsync(async () =>
        {
            Leaves.Clear();
            foreach (var l in await Api.GetAsync<List<DoctorLeaveDto>>($"api/doctors/{value.Id}/leaves")) Leaves.Add(l);
        });
    }

    [RelayCommand]
    private void NewDoctor()
    {
        SelectedDoctor = null;
        Doctor = new DoctorDto { Code = $"D{Doctors.Count + 1:000}" };
        DoctorDepartment = null; DoctorLogin = DoctorLogins.FirstOrDefault();
        Schedules.Clear(); Leaves.Clear();
    }

    [RelayCommand] private void AddSchedule() => Schedules.Add(new ScheduleRow { Day = Schedules.Count == 0 ? DayOfWeek.Monday : (DayOfWeek)(((int)Schedules[^1].Day + 1) % 7), Room = Schedules.LastOrDefault()?.Room });
    [RelayCommand] private void RemoveSchedule(ScheduleRow r) => Schedules.Remove(r);

    [RelayCommand]
    private void MonToSat()
    {
        var template = Schedules.FirstOrDefault() ?? new ScheduleRow();
        Schedules.Clear();
        foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
            Schedules.Add(new ScheduleRow { Day = d, Start = template.Start, End = template.End, SlotMinutes = template.SlotMinutes, MaxPatients = template.MaxPatients, Room = template.Room });
    }

    [RelayCommand]
    private Task SaveDoctor() => RunAsync(async () =>
    {
        Doctor.DepartmentId = DoctorDepartment?.Id ?? 0;
        Doctor.UserId = DoctorLogin is { Id: > 0 } u ? u.Id : CanEditUsers ? null : Doctor.UserId;
        Doctor.Schedules = Schedules.Select(s => new DoctorScheduleDto
        {
            DayOfWeek = s.Day, StartTime = TimeOnly.FromTimeSpan(s.Start ?? TimeSpan.Zero), EndTime = TimeOnly.FromTimeSpan(s.End ?? TimeSpan.Zero),
            SlotMinutes = s.SlotMinutes, MaxPatients = s.MaxPatients, Room = s.Room
        }).ToList();
        var saved = Doctor.Id == 0 ? await Api.PostAsync<DoctorDto>("api/doctors", Doctor)
                                   : await Api.PutAsync<DoctorDto>($"api/doctors/{Doctor.Id}", Doctor);
        await ReloadAll();
        SelectedDoctor = Doctors.FirstOrDefault(d => d.Id == saved.Id);
    }, "Doctor saved.");

    [RelayCommand]
    private async Task AddLeave()
    {
        if (Doctor.Id == 0 || LeaveFrom == null) { Error = "Select a doctor and the leave dates."; return; }
        await RunAsync(async () =>
        {
            await Api.PostAsync<DoctorLeaveDto>($"api/doctors/{Doctor.Id}/leaves", new DoctorLeaveDto
            {
                FromDate = DateOnly.FromDateTime(LeaveFrom.Value.Date), ToDate = DateOnly.FromDateTime((LeaveTo ?? LeaveFrom).Value.Date), Reason = LeaveReason
            });
            Leaves.Clear();
            foreach (var l in await Api.GetAsync<List<DoctorLeaveDto>>($"api/doctors/{Doctor.Id}/leaves")) Leaves.Add(l);
        }, "Leave added. Inform patients who have appointments in this period.");
    }

    [RelayCommand]
    private Task DeleteLeave(DoctorLeaveDto l) => RunAsync(async () =>
    {
        await Api.DeleteAsync($"api/doctors/{l.DoctorId}/leaves/{l.Id}");
        Leaves.Remove(l);
    });

    // ---------------- services
    partial void OnServiceFilterChanged(string value) => _ = RunAsync(LoadServices);

    partial void OnSelectedServiceChanged(ServiceItemDto? value)
    {
        if (value == null) return;
        Service = new ServiceItemDto
        {
            Id = value.Id, Code = value.Code, Name = value.Name, Category = value.Category, DepartmentId = value.DepartmentId, Rate = value.Rate,
            TaxPercent = value.TaxPercent, HsnSac = value.HsnSac, DiscountAllowed = value.DiscountAllowed, IsActive = value.IsActive
        };
        ServiceDepartment = Departments.FirstOrDefault(d => d.Id == value.DepartmentId);
        FillTariffs(value.Tariffs);
    }

    private void FillTariffs(List<ServiceTariffDto> existing)
    {
        Tariffs.Clear();
        foreach (var c in Categories)
            Tariffs.Add(new TariffRow { CategoryId = c.Id, CategoryName = c.Name, Rate = existing.FirstOrDefault(t => t.PatientCategoryId == c.Id)?.Rate.ToString("0.00") });
    }

    [RelayCommand]
    private void NewService()
    {
        SelectedService = null;
        Service = new ServiceItemDto { Category = ServiceCategory.Procedure };
        ServiceDepartment = null;
        FillTariffs(new());
    }

    [RelayCommand]
    private async Task SaveService()
    {
        var tariffs = new List<ServiceTariffDto>();
        foreach (var t in Tariffs.Where(t => !string.IsNullOrWhiteSpace(t.Rate)))
        {
            if (!decimal.TryParse(t.Rate, out var r)) { Error = $"Tariff for {t.CategoryName} is not a number."; return; }
            tariffs.Add(new ServiceTariffDto { PatientCategoryId = t.CategoryId, Rate = r });
        }
        Service.Tariffs = tariffs;
        Service.DepartmentId = ServiceDepartment?.Id;
        await RunAsync(async () =>
        {
            _ = Service.Id == 0 ? await Api.PostAsync<ServiceItemDto>("api/services", Service)
                                : await Api.PutAsync<ServiceItemDto>($"api/services/{Service.Id}", Service);
            Lookups.Clear();
            await LoadServices();
        }, "Service saved.");
    }

    // ---------------- categories
    partial void OnSelectedCategoryChanged(PatientCategoryDto? value)
    {
        if (value != null) Category = new PatientCategoryDto { Id = value.Id, Code = value.Code, Name = value.Name, DefaultDiscountPercent = value.DefaultDiscountPercent, IsActive = value.IsActive };
    }

    [RelayCommand] private void NewCategory() { SelectedCategory = null; Category = new PatientCategoryDto(); }

    [RelayCommand]
    private Task SaveCategory() => RunAsync(async () =>
    {
        _ = Category.Id == 0 ? await Api.PostAsync<PatientCategoryDto>("api/patient-categories", Category)
                             : await Api.PutAsync<PatientCategoryDto>($"api/patient-categories/{Category.Id}", Category);
        await ReloadAll();
    }, "Category saved.");
}
