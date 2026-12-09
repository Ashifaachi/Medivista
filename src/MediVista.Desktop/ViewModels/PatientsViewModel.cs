using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class PatientsViewModel : ViewModelBase
{
    public ObservableCollection<PatientListItem> Results { get; } = new();
    public ObservableCollection<OpVisitDto> History { get; } = new();
    public List<PatientCategoryDto> Categories { get; private set; } = new();

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private int _total;
    [ObservableProperty] private PatientListItem? _selected;
    [ObservableProperty] private PatientDto _form = NewForm();
    [ObservableProperty] private DateTime? _dob;
    [ObservableProperty] private string _age = "";
    [ObservableProperty] private PatientCategoryDto? _category;
    [ObservableProperty] private bool _isEditing;

    public bool CanEdit => Session.Can(Policies.FrontOffice);
    public bool CanBill => Session.Can(Policies.Billing);
    public bool HasPatient => Form.Id > 0;
    public string FormTitle => Form.Id == 0 ? "New patient registration" : $"{Form.Uhid} · {Form.FullName}";

    private static PatientDto NewForm() => new() { Gender = Gender.Male, Nationality = "Indian", State = "Kerala" };

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            Categories = await Lookups.Categories();
            OnPropertyChanged(nameof(Categories));
            Category = Categories.FirstOrDefault();
        });
        await Search();
    }

    [RelayCommand]
    private Task Search() => RunAsync(async () =>
    {
        var r = await Api.GetAsync<PagedResult<PatientListItem>>($"api/patients?q={Uri.EscapeDataString(Query)}&pageSize=100");
        Results.Clear();
        foreach (var p in r.Items) Results.Add(p);
        Total = r.Total;
    });

    partial void OnSelectedChanged(PatientListItem? value)
    {
        if (value != null) _ = Open(value.Id);
    }

    public Task Open(int id) => RunAsync(async () =>
    {
        var p = await Api.GetAsync<PatientDto>($"api/patients/{id}");
        SetForm(p);
        var visits = await Api.GetAsync<List<OpVisitDto>>($"api/patients/{id}/visits");
        History.Clear();
        foreach (var v in visits) History.Add(v);
    });

    private bool _settingForm;

    partial void OnDobChanged(DateTime? value)
    {
        if (!_settingForm) Form.IsDobEstimated = false;   // a date picked by the user is exact
    }

    private void SetForm(PatientDto p)
    {
        _settingForm = true;
        Form = p;
        Dob = p.DateOfBirth is { } d ? d.ToDateTime(TimeOnly.MinValue) : null;
        Age = "";
        Category = Categories.FirstOrDefault(c => c.Id == p.PatientCategoryId) ?? Categories.FirstOrDefault();
        IsEditing = true;
        _settingForm = false;
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(HasPatient));
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        SetForm(NewForm());
        History.Clear();
    }

    [RelayCommand]
    private async Task Save()
    {
        Form.PatientCategoryId = Category?.Id ?? 0;
        if (!string.IsNullOrWhiteSpace(Age))
        {
            if (!int.TryParse(Age, out var a)) { Error = "Age must be a number (years)."; return; }
            Form.AgeYears = a;
            Form.DateOfBirth = null;
        }
        else
        {
            Form.AgeYears = null;
            Form.DateOfBirth = Dob is { } d ? DateOnly.FromDateTime(d.Date) : null;
        }

        var isNew = Form.Id == 0;
        if (isNew)
        {
            // Warn about a likely duplicate before creating a second UHID for the same person.
            var dups = await Api.GetAsync<List<PatientListItem>>($"api/patients/duplicates?phone={Uri.EscapeDataString(Form.Phone ?? "")}&firstName={Uri.EscapeDataString(Form.FirstName ?? "")}");
            if (dups.Count > 0 && !await Dialogs.ConfirmAsync("Possible duplicate",
                    $"Already registered with the same phone and name:\n{string.Join("\n", dups.Select(x => $"{x.Uhid}  {x.FullName}  {x.AgeText}"))}\n\nRegister as a NEW patient anyway?", "Register new"))
                return;
        }
        PatientDto? saved = null;
        if (await RunAsync(async () =>
            {
                saved = isNew ? await Api.PostAsync<PatientDto>("api/patients", Form)
                              : await Api.PutAsync<PatientDto>($"api/patients/{Form.Id}", Form);
            }, isNew ? "Patient registered." : "Patient details saved."))
        {
            SetForm(saved!);
            if (isNew) Info = $"Patient registered. UHID: {saved!.Uhid}";
            await Search();
        }
    }

    [RelayCommand]
    private void StartVisit()
    {
        if (Form.Id == 0) return;
        MainViewModel.Current?.GoTo("New OP Visit", new OpRegistrationViewModel(Form.Id));
    }

    [RelayCommand]
    private void CreateBill()
    {
        if (Form.Id == 0) return;
        MainViewModel.Current?.GoTo("New Bill", new BillingViewModel(Form.Id));
    }

    [RelayCommand]
    private async Task PrintSheet(OpVisitDto v)
    {
        await RunAsync(() => Api.OpenPrintAsync($"api/print/prescription/{v.Id}", "OPSheet" + v.VisitNo));
    }
}
