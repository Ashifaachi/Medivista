using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>In-Patients → Nursing: vitals, notes, the doctor's drug chart and the doses given.</summary>
public partial class InpatientViewModel
{
    public const int NursingTab = 3;

    public ObservableCollection<IpVitalDto> ChartVitals { get; } = new();
    public ObservableCollection<IpNoteDto> ChartNotes { get; } = new();
    public ObservableCollection<MedOrderDto> ChartOrders { get; } = new();
    public ObservableCollection<DoseDto> ChartDoses { get; } = new();
    [ObservableProperty] private NursingChartDto? _chart;
    private int? _chartFor;

    public bool CanChart => Session.Can(Policies.ClinicalRecord) && IsOpen;
    public bool CanOrder => CanAdvise && IsOpen;
    private IpNoteType[]? _noteTypes;
    public IpNoteType[] NoteTypes => _noteTypes ??= CanAdvise ? Enum.GetValues<IpNoteType>() : new[] { IpNoteType.Nursing, IpNoteType.Handover };
    public string ChartHeader => SelectedAdmission == null ? "Select an in-patient on the In-patients tab." :
        $"{SelectedAdmission.PatientName} · {SelectedAdmission.IpNo} · {SelectedAdmission.BedText}";
    public string IoText => Chart == null ? "" : $"Intake {Chart.IntakeToday} ml · Output {Chart.OutputToday} ml · Balance {Chart.IntakeToday - Chart.OutputToday:+#;-#;0} ml (since 8 AM)";

    // vitals entry
    [ObservableProperty] private decimal? _vTemp;
    [ObservableProperty] private decimal? _vPulse;
    [ObservableProperty] private decimal? _vRr;
    [ObservableProperty] private decimal? _vSys;
    [ObservableProperty] private decimal? _vDia;
    [ObservableProperty] private decimal? _vSpo2;
    [ObservableProperty] private decimal? _vSugar;
    [ObservableProperty] private decimal? _vPain;
    [ObservableProperty] private decimal? _vIn;
    [ObservableProperty] private decimal? _vOut;
    [ObservableProperty] private string? _vNote;

    // note entry
    [ObservableProperty] private IpNoteType _noteType = IpNoteType.Nursing;
    [ObservableProperty] private string? _noteText;

    // order entry
    [ObservableProperty] private string? _orderDrug;
    [ObservableProperty] private string? _orderDose;
    [ObservableProperty] private string? _orderRoute = "Oral";
    [ObservableProperty] private string? _orderFreq;
    [ObservableProperty] private bool _orderPrn;
    [ObservableProperty] private bool _orderStat;
    [ObservableProperty] private string? _orderInstr;
    public string[] Routes { get; } = { "Oral", "IV", "IM", "SC", "Inhalation", "Topical", "Rectal", "Sublingual", "Nasal", "Eye", "Ear" };
    public string[] Frequencies { get; } = { "1-0-0", "0-0-1", "1-0-1", "1-1-1", "1-1-1-1", "6th hourly", "8th hourly", "12th hourly", "Once daily", "At bedtime", "SOS" };

    private void NursingTabOpened(int value)
    {
        if (value != NursingTab) return;
        OnPropertyChanged(nameof(ChartHeader)); OnPropertyChanged(nameof(CanChart)); OnPropertyChanged(nameof(CanOrder));
        if (SelectedAdmission is { } a && _chartFor != a.Id) _ = RunAsync(() => LoadChart(a.Id));
        if (SelectedAdmission == null) ShowChart(null);
    }

    private async Task LoadChart(int id)
    {
        ShowChart(await Api.GetAsync<NursingChartDto>($"api/admissions/{id}/nursing"));
        _chartFor = id;
    }

    private void ShowChart(NursingChartDto? c)
    {
        Chart = c;
        ChartVitals.Clear(); ChartNotes.Clear(); ChartOrders.Clear(); ChartDoses.Clear();
        if (c != null)
        {
            foreach (var v in c.Vitals) ChartVitals.Add(v);
            foreach (var n in c.Notes)
            {
                n.CanStrike = !n.IsStruck && n.Author == Session.User?.Username && n.NotedAt > DateTime.Now.AddHours(-24);
                ChartNotes.Add(n);
            }
            foreach (var o in c.Orders) ChartOrders.Add(o);
            foreach (var d in c.Doses) ChartDoses.Add(d);
        }
        OnPropertyChanged(nameof(IoText)); OnPropertyChanged(nameof(ChartHeader));
    }

    private static int? I(decimal? d) => d == null ? null : (int)Math.Round(d.Value);

    [RelayCommand]
    private Task SaveVitals() => SelectedAdmission is not { } a ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PostAsync<IpVitalDto>($"api/admissions/{a.Id}/nursing/vitals", new IpVitalDto
        {
            TemperatureF = VTemp, Pulse = I(VPulse), RespiratoryRate = I(VRr), BpSystolic = I(VSys), BpDiastolic = I(VDia), SpO2 = I(VSpo2),
            BloodSugar = VSugar, PainScore = I(VPain), IntakeMl = I(VIn), OutputMl = I(VOut), Note = VNote
        });
        VTemp = VPulse = VRr = VSys = VDia = VSpo2 = VSugar = VPain = VIn = VOut = null; VNote = null;
        await LoadChart(a.Id);
    }, "Vitals charted.");

    [RelayCommand]
    private Task AddNote() => SelectedAdmission is not { } a ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PostAsync<IpNoteDto>($"api/admissions/{a.Id}/nursing/notes", new IpNoteInput { Type = NoteType, Text = NoteText ?? "" });
        NoteText = null;
        await LoadChart(a.Id);
    }, "Note saved.");

    [RelayCommand]
    private async Task StrikeNote(IpNoteDto n)
    {
        if (SelectedAdmission is not { } a) return;
        var reason = await Dialogs.PromptAsync("Strike out note", "Why is this note struck out? (it stays on the record)");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<object>($"api/admissions/{a.Id}/nursing/notes/{n.Id}/strike", new ReasonRequest { Reason = reason });
            await LoadChart(a.Id);
        }, "Note struck out.");
    }

    [RelayCommand]
    private async Task AddOrder()
    {
        if (SelectedAdmission is not { } a) return;
        var req = new MedOrderInput
        {
            DrugName = OrderDrug ?? "", Dose = OrderDose, Route = OrderRoute, Frequency = OrderStat ? "STAT" : OrderPrn && string.IsNullOrWhiteSpace(OrderFreq) ? "SOS" : OrderFreq ?? "",
            IsPrn = OrderPrn, IsStat = OrderStat, Instructions = OrderInstr
        };
        try
        {
            IsBusy = true; Error = null; Info = null;
            await Api.PostAsync<MedOrderDto>($"api/admissions/{a.Id}/nursing/orders", req);
        }
        catch (ApiException ex) when (ex.Message.Contains("ALLERGY WARNING"))
        {
            IsBusy = false;
            if (!await Dialogs.ConfirmAsync("Allergy warning", ex.Message.Replace("ALLERGY WARNING: ", "") +
                    "\n\nOrder anyway? This is recorded in the audit log.", "Order anyway")) return;
            req.AllergyOverride = true;
            if (!await RunAsync(() => Api.PostAsync<MedOrderDto>($"api/admissions/{a.Id}/nursing/orders", req))) return;
        }
        catch (Exception ex) { Error = ex.Message; return; }
        finally { IsBusy = false; }
        Info = $"{req.DrugName} added to the drug chart.";
        var msg = Info;
        OrderDrug = OrderDose = OrderFreq = OrderInstr = null; OrderPrn = OrderStat = false;
        await RunAsync(() => LoadChart(a.Id));
        Info = msg;
    }

    [RelayCommand]
    private async Task StopOrder(MedOrderDto o)
    {
        if (SelectedAdmission is not { } a) return;
        var reason = await Dialogs.PromptAsync("Stop medicine", $"Why is {o.DrugName} stopped?");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<MedOrderDto>($"api/admissions/{a.Id}/nursing/orders/{o.Id}/stop", new ReasonRequest { Reason = reason });
            await LoadChart(a.Id);
        }, $"{o.DrugName} stopped.");
    }

    [RelayCommand]
    private Task GiveDose(MedOrderDto o) => SelectedAdmission is not { } a ? Task.CompletedTask : RunAsync(async () =>
    {
        await Api.PostAsync<DoseDto>($"api/admissions/{a.Id}/nursing/orders/{o.Id}/doses", new DoseInput { Status = DoseStatus.Given });
        await LoadChart(a.Id);
    }, $"{o.DrugName} {o.Dose} given.");

    [RelayCommand]
    private async Task HoldDose(MedOrderDto o)
    {
        if (SelectedAdmission is not { } a) return;
        var reason = await Dialogs.PromptAsync("Dose not given", $"Why was {o.DrugName} not given? (held / refused / not available)");
        if (string.IsNullOrWhiteSpace(reason)) return;
        var status = reason.Contains("refus", StringComparison.OrdinalIgnoreCase) ? DoseStatus.Refused
            : reason.Contains("not available", StringComparison.OrdinalIgnoreCase) || reason.Contains("stock", StringComparison.OrdinalIgnoreCase) ? DoseStatus.NotAvailable
            : DoseStatus.Held;
        await RunAsync(async () =>
        {
            await Api.PostAsync<DoseDto>($"api/admissions/{a.Id}/nursing/orders/{o.Id}/doses", new DoseInput { Status = status, Note = reason });
            await LoadChart(a.Id);
        }, $"{o.DrugName}: {status} recorded.");
    }
}
