using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>One editable medicine line in the consultation.</summary>
public partial class RxLine : ObservableObject
{
    public int? DrugId { get; init; }
    [ObservableProperty] private string _drugName = "";
    [ObservableProperty] private string? _dose;
    [ObservableProperty] private string? _frequency;
    [ObservableProperty] private string? _duration;
    [ObservableProperty] private string? _instructions;
    public string? Route { get; init; }

    public PrescriptionItemDto ToDto() => new()
    {
        DrugId = DrugId, DrugName = DrugName, Dose = Dose, Frequency = Frequency, Duration = Duration, Route = Route, Instructions = Instructions
    };

    public static RxLine From(PrescriptionItemDto d) => new()
    {
        DrugId = d.DrugId, DrugName = d.DrugName, Dose = d.Dose, Frequency = d.Frequency, Duration = d.Duration, Route = d.Route, Instructions = d.Instructions
    };
}

public partial class OpQueueViewModel
{
    // ---- patient record (allergies, problems, past visits)
    public ObservableCollection<AllergyDto> Allergies { get; } = new();
    public ObservableCollection<ProblemDto> Problems { get; } = new();
    public ObservableCollection<PastVisitDto> PastVisits { get; } = new();
    public AllergyType[] AllergyTypes { get; } = Enum.GetValues<AllergyType>();
    public AllergySeverity[] Severities { get; } = Enum.GetValues<AllergySeverity>();
    [ObservableProperty] private string _allergyText = "";
    [ObservableProperty] private bool _hasAllergy;
    [ObservableProperty] private string _newAllergen = "";
    [ObservableProperty] private string? _newReaction;
    [ObservableProperty] private AllergyType _newAllergyType = AllergyType.Drug;
    [ObservableProperty] private AllergySeverity _newSeverity = AllergySeverity.Moderate;
    [ObservableProperty] private string _newProblem = "";
    [ObservableProperty] private string? _newIcd;
    public bool CanEditRecord => Session.Can(Policies.ClinicalRecord);
    public bool ShowRecord => HasSelection && Session.Can(Policies.PatientRead);
    public bool HasPastVisits => PastVisits.Count > 0;

    // ---- prescription
    public ObservableCollection<RxLine> Rx { get; } = new();
    public bool HasRx => Rx.Count > 0;
    public ObservableCollection<DrugDto> DrugChoices { get; } = new();
    [ObservableProperty] private string _drugQuery = "";
    [ObservableProperty] private DrugDto? _selectedDrug;
    private CancellationTokenSource? _drugSearch;

    private void LoadPrescription(OpVisitDto? v)
    {
        Rx.Clear();
        if (v != null) foreach (var p in v.Prescription) Rx.Add(RxLine.From(p));
        OnPropertyChanged(nameof(ShowRecord));
        if (v != null && CanConsult && DrugChoices.Count == 0) OnDrugQueryChanged(DrugQuery);
        if (v != null && CanConsult && !_templatesLoaded) _ = RunAsync(LoadTemplates);
    }

    private async Task LoadEmr()
    {
        Allergies.Clear(); Problems.Clear(); PastVisits.Clear();
        AllergyText = ""; HasAllergy = false;
        OnPropertyChanged(nameof(HasPastVisits));
        var v = Selected;
        if (v == null || !Session.Can(Policies.PatientRead)) return;
        try
        {
            var emr = await Api.GetAsync<PatientEmrDto>($"api/patients/{v.PatientId}/emr?excludeVisitId={v.Id}");
            if (Selected?.Id != v.Id) return;
            foreach (var a in emr.Allergies) Allergies.Add(a);
            foreach (var p in emr.Problems) Problems.Add(p);
            foreach (var p in emr.PastVisits) PastVisits.Add(p);
            var names = emr.Allergies.Select(a => a.Allergen).ToList();
            if (emr.AllergyNote != null) names.Add(emr.AllergyNote);
            HasAllergy = names.Count > 0;
            AllergyText = HasAllergy ? "⚠ ALLERGY: " + string.Join(", ", names) : "No known allergies";
            OnPropertyChanged(nameof(HasPastVisits));
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddAllergy()
    {
        if (Selected == null) return;
        var pid = Selected.PatientId;
        var dto = new AllergyDto { Allergen = NewAllergen, Reaction = NewReaction, Type = NewAllergyType, Severity = NewSeverity };
        if (await RunAsync(() => Api.PostAsync<AllergyDto>($"api/patients/{pid}/allergies", dto), "Allergy recorded."))
        {
            NewAllergen = ""; NewReaction = null;
            await LoadEmr();
        }
    }

    [RelayCommand]
    private async Task RemoveAllergy(AllergyDto? a)
    {
        if (a == null || Selected == null) return;
        if (!await Dialogs.ConfirmAsync("Remove allergy", $"Remove '{a.Allergen}' from the allergy list?\n(Only if it was entered by mistake or the allergy is disproved.)", "Remove")) return;
        a.IsActive = false;
        var pid = Selected.PatientId;
        if (await RunAsync(() => Api.PutAsync<AllergyDto>($"api/patients/{pid}/allergies/{a.Id}", a), "Allergy removed."))
            await LoadEmr();
    }

    [RelayCommand]
    private async Task AddProblem()
    {
        if (Selected == null) return;
        var pid = Selected.PatientId;
        var dto = new ProblemDto { Problem = NewProblem, IcdCode = NewIcd };
        if (await RunAsync(() => Api.PostAsync<ProblemDto>($"api/patients/{pid}/problems", dto), "Added to the problem list."))
        {
            NewProblem = ""; NewIcd = null;
            await LoadEmr();
        }
    }

    [RelayCommand]
    private async Task ToggleProblem(ProblemDto? p)
    {
        if (p == null || Selected == null) return;
        p.IsResolved = !p.IsResolved;
        var pid = Selected.PatientId;
        if (await RunAsync(() => Api.PutAsync<ProblemDto>($"api/patients/{pid}/problems/{p.Id}", p)))
            await LoadEmr();
    }

    partial void OnDrugQueryChanged(string value)
    {
        _drugSearch?.Cancel();
        var cts = _drugSearch = new CancellationTokenSource();
        _ = Task.Delay(250, cts.Token).ContinueWith(async t =>
        {
            if (t.IsCanceled) return;
            try
            {
                var list = await Api.GetAsync<List<DrugDto>>($"api/drugs?q={Uri.EscapeDataString(value.Trim())}&take=30");
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    DrugChoices.Clear();
                    foreach (var d in list) DrugChoices.Add(d);
                });
            }
            catch { /* search box: ignore network blips */ }
        }, TaskScheduler.Default);
    }

    [RelayCommand]
    private void AddDrug(DrugDto? d)
    {
        d ??= SelectedDrug;
        if (d == null)
        {
            // a medicine that is not in the master: add it as typed
            if (string.IsNullOrWhiteSpace(DrugQuery)) return;
            Rx.Add(new RxLine { DrugName = DrugQuery.Trim() });
        }
        else
        {
            var name = string.IsNullOrWhiteSpace(d.Strength) || d.Name.Contains(d.Strength.Split(' ')[0]) ? d.Name : $"{d.Name} {d.Strength}";
            Rx.Add(new RxLine
            {
                DrugId = d.Id, DrugName = name, Dose = d.DefaultDose, Frequency = d.DefaultFrequency, Duration = d.DefaultDuration, Route = d.Route
            });
        }
        DrugQuery = "";
    }

    [RelayCommand]
    private void RemoveRx(RxLine? line) { if (line != null) Rx.Remove(line); }

    // ---- prescription templates
    public ObservableCollection<PrescriptionTemplateDto> RxTemplates { get; } = new();
    [ObservableProperty] private PrescriptionTemplateDto? _rxTemplate;
    private bool _templatesLoaded;

    private async Task LoadTemplates()
    {
        if (!CanConsult) return;
        var list = await Api.GetAsync<List<PrescriptionTemplateDto>>("api/prescription-templates");
        RxTemplates.Clear();
        foreach (var t in list) RxTemplates.Add(t);
        _templatesLoaded = true;
    }

    [RelayCommand]
    private void ApplyTemplate()
    {
        if (RxTemplate == null) { Info = "Choose a template first."; return; }
        foreach (var i in RxTemplate.Items) Rx.Add(RxLine.From(i));
        if (!string.IsNullOrWhiteSpace(RxTemplate.Advice))
            Consult = new ConsultationRequest
            {
                Diagnosis = Consult.Diagnosis, ClinicalNotes = Consult.ClinicalNotes, FollowUpDate = Consult.FollowUpDate,
                Advice = string.IsNullOrWhiteSpace(Consult.Advice) ? RxTemplate.Advice : Consult.Advice + "\n" + RxTemplate.Advice
            };
        Info = $"Added '{RxTemplate.Name}'. Adjust doses for this patient, then save.";
    }

    [RelayCommand]
    private async Task SaveAsTemplate()
    {
        if (!HasRx) { Info = "Add medicines first, then save them as a template."; return; }
        var name = await Dialogs.PromptAsync("Save as template", "Template name (e.g. 'Viral fever - adult'):");
        if (string.IsNullOrWhiteSpace(name)) return;
        var dto = new PrescriptionTemplateDto { Name = name, Advice = Consult.Advice, Items = Rx.Select(r => r.ToDto()).ToList() };
        if (await RunAsync(() => Api.PostAsync<PrescriptionTemplateDto>("api/prescription-templates", dto), $"Template '{name}' saved."))
            await RunAsync(LoadTemplates);
    }

    [RelayCommand]
    private async Task DeleteTemplate()
    {
        if (RxTemplate == null) return;
        if (!await Dialogs.ConfirmAsync("Delete template", $"Delete the template '{RxTemplate.Name}'?", "Delete")) return;
        var t = RxTemplate;
        t.IsActive = false;
        if (await RunAsync(() => Api.PutAsync<PrescriptionTemplateDto>($"api/prescription-templates/{t.Id}", t), "Template deleted."))
            await RunAsync(LoadTemplates);
    }

    [RelayCommand]
    private void CopyLastPrescription()
    {
        var last = PastVisits.FirstOrDefault(v => v.Prescription.Count > 0);
        if (last == null) { Info = "No earlier prescription for this patient."; return; }
        foreach (var p in last.Prescription) Rx.Add(RxLine.From(p));
        Info = $"Copied {last.Prescription.Count} medicine(s) from {last.VisitDate:dd-MM-yyyy}. Check doses, then save.";
    }
}
