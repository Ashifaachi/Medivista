using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Masters → Drugs: the medicine list doctors pick from when prescribing.</summary>
public partial class MastersViewModel
{
    public ObservableCollection<DrugDto> Drugs { get; } = new();
    public string[] DrugForms { get; } = { "Tablet", "Capsule", "Syrup", "Suspension", "Injection", "Drops", "Eye drops", "Ear drops", "Ointment", "Cream", "Gel", "Inhaler", "Sachet", "Powder", "Spray", "Suppository" };
    [ObservableProperty] private string _drugFilter = "";
    [ObservableProperty] private DrugDto? _selectedDrug;
    [ObservableProperty] private DrugDto _drug = new();

    private async Task LoadDrugs()
    {
        var list = await Api.GetAsync<List<DrugDto>>($"api/drugs?includeInactive=true&take=500&q={Uri.EscapeDataString(DrugFilter)}");
        Drugs.Clear();
        foreach (var d in list) Drugs.Add(d);
    }

    partial void OnDrugFilterChanged(string value) => _ = RunAsync(LoadDrugs);

    partial void OnSelectedDrugChanged(DrugDto? value)
    {
        if (value == null) return;
        Drug = new DrugDto
        {
            Id = value.Id, Name = value.Name, GenericName = value.GenericName, Form = value.Form, Strength = value.Strength,
            DefaultDose = value.DefaultDose, DefaultFrequency = value.DefaultFrequency, DefaultDuration = value.DefaultDuration,
            Route = value.Route, IsActive = value.IsActive
        };
    }

    [RelayCommand]
    private void NewDrug()
    {
        SelectedDrug = null;
        Drug = new DrugDto { Form = "Tablet", Route = "Oral" };
    }

    [RelayCommand]
    private Task SaveDrug() => RunAsync(async () =>
    {
        var saved = Drug.Id == 0 ? await Api.PostAsync<DrugDto>("api/drugs", Drug) : await Api.PutAsync<DrugDto>($"api/drugs/{Drug.Id}", Drug);
        await LoadDrugs();
        SelectedDrug = Drugs.FirstOrDefault(d => d.Id == saved.Id);
    }, "Drug saved.");
}
