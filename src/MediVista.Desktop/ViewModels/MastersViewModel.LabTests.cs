using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>One normal-range row being edited (numbers kept as text until save).</summary>
public partial class RangeRow : ObservableObject
{
    public int Id { get; init; }
    [ObservableProperty] private string _gender = "All";
    [ObservableProperty] private string _ageFrom = "0";
    [ObservableProperty] private string _ageTo = "200";
    [ObservableProperty] private string? _low;
    [ObservableProperty] private string? _high;
    [ObservableProperty] private string? _criticalLow;
    [ObservableProperty] private string? _criticalHigh;
    [ObservableProperty] private string? _normalText;
    public static string[] Genders { get; } = { "All", "Male", "Female" };

    public static RangeRow From(LabReferenceRangeDto r) => new()
    {
        Id = r.Id, Gender = r.Gender?.ToString() ?? "All", AgeFrom = N(r.AgeFromYears), AgeTo = N(r.AgeToYears),
        Low = N(r.Low), High = N(r.High), CriticalLow = N(r.CriticalLow), CriticalHigh = N(r.CriticalHigh), NormalText = r.NormalText
    };

    public LabReferenceRangeDto ToDto(string param) => new()
    {
        Id = Id, Gender = Gender == "All" ? null : Enum.Parse<Gender>(Gender),
        AgeFromYears = D(AgeFrom, param, "age from") ?? 0, AgeToYears = D(AgeTo, param, "age to") ?? 200,
        Low = D(Low, param, "low"), High = D(High, param, "high"), CriticalLow = D(CriticalLow, param, "critical low"),
        CriticalHigh = D(CriticalHigh, param, "critical high"), NormalText = string.IsNullOrWhiteSpace(NormalText) ? null : NormalText.Trim()
    };

    private static string? N(decimal? d) => d?.ToString("0.####", CultureInfo.InvariantCulture);

    private static decimal? D(string? s, string param, string what)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (decimal.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return d;
        throw new InvalidOperationException($"'{s}' is not a number ({param}: {what}).");
    }
}

public partial class ParamRow : ObservableObject
{
    public int Id { get; init; }
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string? _unit;
    [ObservableProperty] private string? _section;
    [ObservableProperty] private LabResultType _resultType;
    [ObservableProperty] private string? _options;
    [ObservableProperty] private string? _normalValues;
    [ObservableProperty] private int _decimalPlaces = 1;
    [ObservableProperty] private bool _isActive = true;
    public ObservableCollection<RangeRow> Ranges { get; } = new();
    public bool IsNumeric => ResultType == LabResultType.Numeric;
    public bool IsOption => ResultType == LabResultType.Option;
    public string Display => (IsActive ? "" : "(off) ") + Name + (string.IsNullOrEmpty(Unit) ? "" : $"  [{Unit}]");
    partial void OnResultTypeChanged(LabResultType value) { OnPropertyChanged(nameof(IsNumeric)); OnPropertyChanged(nameof(IsOption)); }
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(Display));
    partial void OnUnitChanged(string? value) => OnPropertyChanged(nameof(Display));
    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(Display));
}

/// <summary>Masters → Lab tests: parameters, units and normal ranges by gender and age.</summary>
public partial class MastersViewModel
{
    public ObservableCollection<LabTestDto> LabTests { get; } = new();
    public ObservableCollection<ParamRow> LabParams { get; } = new();
    public LabResultType[] ResultTypes { get; } = Enum.GetValues<LabResultType>();
    [ObservableProperty] private LabTestDto? _selectedLabTest;
    [ObservableProperty] private ParamRow? _selectedParam;
    [ObservableProperty] private string? _labSampleType;
    [ObservableProperty] private int? _labTurnaround;
    public bool HasLabTest => SelectedLabTest != null;
    public bool HasParam => SelectedParam != null;

    private async Task LoadLabTests()
    {
        var keep = SelectedLabTest?.ServiceItemId;
        var list = await Api.GetAsync<List<LabTestDto>>("api/lab/tests");
        LabTests.Clear();
        foreach (var t in list) LabTests.Add(t);
        if (keep != null) SelectedLabTest = LabTests.FirstOrDefault(t => t.ServiceItemId == keep);
    }

    partial void OnSelectedLabTestChanged(LabTestDto? value)
    {
        OnPropertyChanged(nameof(HasLabTest));
        LabParams.Clear();
        SelectedParam = null;
        if (value == null) return;
        _ = RunAsync(async () =>
        {
            var t = await Api.GetAsync<LabTestDto>($"api/lab/tests/{value.ServiceItemId}");
            LabSampleType = t.SampleType; LabTurnaround = t.TurnaroundHours;
            LabParams.Clear();
            foreach (var p in t.Parameters.OrderBy(p => p.SortOrder))
            {
                var row = new ParamRow
                {
                    Id = p.Id, Name = p.Name, Unit = p.Unit, Section = p.Section, ResultType = p.ResultType, Options = p.Options,
                    NormalValues = p.NormalValues, DecimalPlaces = p.DecimalPlaces, IsActive = p.IsActive
                };
                foreach (var r in p.Ranges) row.Ranges.Add(RangeRow.From(r));
                LabParams.Add(row);
            }
            SelectedParam = LabParams.FirstOrDefault();
        });
    }

    partial void OnSelectedParamChanged(ParamRow? value) => OnPropertyChanged(nameof(HasParam));

    [RelayCommand]
    private void AddParam()
    {
        if (SelectedLabTest == null) return;
        var p = new ParamRow { Name = "New parameter", Section = SelectedParam?.Section };
        p.Ranges.Add(new RangeRow());
        LabParams.Add(p);
        SelectedParam = p;
    }

    [RelayCommand]
    private void MoveParam(string? direction)
    {
        if (SelectedParam == null) return;
        var i = LabParams.IndexOf(SelectedParam);
        var j = direction == "up" ? i - 1 : i + 1;
        if (j < 0 || j >= LabParams.Count) return;
        var keep = SelectedParam;
        LabParams.Move(i, j);
        SelectedParam = keep;
    }

    [RelayCommand]
    private void AddRange() => SelectedParam?.Ranges.Add(new RangeRow());

    [RelayCommand]
    private void RemoveRange(RangeRow? r) { if (r != null) SelectedParam?.Ranges.Remove(r); }

    [RelayCommand]
    private Task SaveLabTest()
    {
        if (SelectedLabTest == null) return Task.CompletedTask;
        LabTestDto dto;
        try
        {
            var order = 0;
            dto = new LabTestDto
            {
                ServiceItemId = SelectedLabTest.ServiceItemId, Code = SelectedLabTest.Code, Name = SelectedLabTest.Name,
                SampleType = LabSampleType, TurnaroundHours = LabTurnaround,
                Parameters = LabParams.Select(p => new LabParameterDto
                {
                    Id = p.Id, ServiceItemId = SelectedLabTest.ServiceItemId, Name = p.Name, Unit = p.Unit, Section = p.Section,
                    ResultType = p.ResultType, Options = p.Options, NormalValues = p.NormalValues, DecimalPlaces = p.DecimalPlaces,
                    IsActive = p.IsActive, SortOrder = ++order, Ranges = p.Ranges.Select(r => r.ToDto(p.Name)).ToList()
                }).ToList()
            };
        }
        catch (InvalidOperationException ex) { Error = ex.Message; return Task.CompletedTask; }
        var id = SelectedLabTest.ServiceItemId;
        return RunAsync(async () =>
        {
            await Api.PutAsync<LabTestDto>($"api/lab/tests/{id}", dto);
            await LoadLabTests();
        }, "Lab test saved. New results use these ranges; old reports are not changed.");
    }
}
