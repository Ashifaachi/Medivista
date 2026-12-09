using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class RadiologyViewModel : ViewModelBase
{
    public ObservableCollection<OrderItemDto> Items { get; } = new();
    public ObservableCollection<RadiologyTemplateDto> Templates { get; } = new();
    public string[] StatusFilters { get; } = { "All", "Awaiting scan", "Scan done", "Report draft", "Report final" };

    [ObservableProperty] private bool _pendingOnly = true;
    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private string _statusFilter = "All";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private OrderItemDto? _selected;
    [ObservableProperty] private RadiologyTemplateDto? _template;
    [ObservableProperty] private string? _technique;
    [ObservableProperty] private string? _findings;
    [ObservableProperty] private string? _impression;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private DateTime? _bookDate = DateTime.Today;
    [ObservableProperty] private TimeSpan? _bookTime = new(10, 0, 0);

    public bool CanWork => Session.Can(Policies.Radiology);
    public bool CanFinalize => Session.Can(Policies.RadiologyReport);
    public bool HasSelection => Selected != null;
    public bool ShowDate => !PendingOnly;
    public bool CanMarkDone => CanWork && Selected?.Status == OrderItemStatus.Billed;
    public bool CanEditReport => CanWork && Selected?.Status is OrderItemStatus.Performed or OrderItemStatus.ResultEntered;
    public bool CanFinalizeNow => CanFinalize && CanEditReport;
    public bool CanAmend => CanFinalize && Selected?.Status == OrderItemStatus.Validated;
    public bool CanPrint => Selected?.Status == OrderItemStatus.Validated;
    public bool ShowReport => Selected?.Status is OrderItemStatus.Performed or OrderItemStatus.ResultEntered or OrderItemStatus.Validated;

    public override Task LoadAsync() => Refresh();

    partial void OnPendingOnlyChanged(bool value) { OnPropertyChanged(nameof(ShowDate)); _ = Refresh(); }
    partial void OnDateChanged(DateTime? value) { if (!PendingOnly) _ = Refresh(); }
    partial void OnStatusFilterChanged(string value) => _ = Refresh();

    [RelayCommand]
    private Task Refresh() => RunAsync(async () =>
    {
        var url = $"api/radiology/worklist?pendingOnly={PendingOnly}";
        if (!PendingOnly) url += $"&from={(Date ?? DateTime.Today):yyyy-MM-dd}";
        var status = StatusFilter switch
        {
            "Awaiting scan" => "Billed", "Scan done" => "Performed", "Report draft" => "ResultEntered", "Report final" => "Validated", _ => null
        };
        if (status != null) url += $"&status={status}";
        if (!string.IsNullOrWhiteSpace(Query)) url += $"&q={Uri.EscapeDataString(Query.Trim())}";
        var list = await Api.GetAsync<List<OrderItemDto>>(url);
        var keep = Selected?.Id;
        Items.Clear();
        foreach (var i in list) Items.Add(i);
        Summary = $"{list.Count} study(ies)  ·  awaiting scan {list.Count(i => i.Status == OrderItemStatus.Billed)}  ·  " +
                  $"to report {list.Count(i => i.Status is OrderItemStatus.Performed or OrderItemStatus.ResultEntered)}";
        if (keep != null) Selected = Items.FirstOrDefault(i => i.Id == keep);
    });

    partial void OnSelectedChanged(OrderItemDto? value)
    {
        foreach (var p in new[] { nameof(HasSelection), nameof(CanMarkDone), nameof(CanEditReport), nameof(CanFinalizeNow),
                     nameof(CanAmend), nameof(CanPrint), nameof(ShowReport) })
            OnPropertyChanged(p);
        Technique = Findings = Impression = null;
        if (value?.ScheduledAt is { } at) { BookDate = at.Date; BookTime = at.TimeOfDay; }
        Templates.Clear();
        if (value != null && ShowReport) _ = RunAsync(() => LoadReport(value));
    }

    private async Task LoadReport(OrderItemDto item)
    {
        var report = await Api.GetAsync<RadiologyReportDto>($"api/radiology/items/{item.Id}/report");
        Technique = report.Technique; Findings = report.Findings; Impression = report.Impression;
        if (CanEditReport)
        {
            var list = await Api.GetAsync<List<RadiologyTemplateDto>>($"api/radiology/templates?serviceItemId={item.ServiceItemId}");
            Templates.Clear();
            foreach (var t in list) Templates.Add(t);
        }
    }

    [RelayCommand]
    private async Task ApplyTemplate()
    {
        if (Template == null) return;
        if (!string.IsNullOrWhiteSpace(Findings) &&
            !await Dialogs.ConfirmAsync("Use template", "Replace what you have written with the template text?", "Replace")) return;
        Technique = Template.Technique; Findings = Template.Findings; Impression = Template.Impression;
    }

    private void Replace(OrderItemDto updated)
    {
        var old = Items.FirstOrDefault(i => i.Id == updated.Id);
        if (old != null) Items[Items.IndexOf(old)] = updated;
        Selected = updated;
    }

    [RelayCommand]
    private Task BookScan()
    {
        if (Selected == null) return Task.CompletedTask;
        if (BookDate == null || BookTime == null) { Error = "Choose the date and time."; return Task.CompletedTask; }
        var at = BookDate.Value.Date + BookTime.Value;
        return RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/radiology/items/{Selected.Id}/schedule", new ScheduleScanRequest { ScheduledAt = at })),
            $"Booked for {at:dd-MM-yyyy hh:mm tt}. Tell the patient the preparation (fasting, full bladder...).");
    }

    [RelayCommand]
    private Task MarkDone() => Selected == null ? Task.CompletedTask :
        RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/radiology/items/{Selected.Id}/performed")),
            "Scan marked as done. Write the report.");

    private async Task Save(bool finalize)
    {
        if (Selected == null) return;
        if (finalize && !await Dialogs.ConfirmAsync("Finalize report", "Sign and finalize this report? After this it can only be changed with 'Amend'.", "Finalize")) return;
        var req = new SaveRadiologyReportRequest { Technique = Technique, Findings = Findings, Impression = Impression, Finalize = finalize };
        var (t, f, i) = (Technique, Findings, Impression);
        await RunAsync(async () =>
        {
            var r = await Api.PutAsync<RadiologyReportDto>($"api/radiology/items/{Selected.Id}/report", req);
            Replace(r.Item);
            (Technique, Findings, Impression) = (t, f, i);
        }, finalize ? "Report finalized. It can be printed." : "Draft saved.");
    }

    [RelayCommand] private Task SaveDraft() => Save(false);
    [RelayCommand] private Task FinalizeReport() => Save(true);

    [RelayCommand]
    private async Task Amend()
    {
        if (Selected == null) return;
        var reason = await Dialogs.PromptAsync("Amend final report", $"Reopen the report for {Selected.TestName}?\n\nReason:");
        if (reason == null) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/radiology/items/{Selected.Id}/amend", new ReasonRequest { Reason = reason })),
            "Reopened. Correct the report and finalize again.");
    }

    [RelayCommand]
    private Task PrintReport() => Selected == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/radiology-report/{Selected.Id}", "Rad" + Selected.OrderNo));
}
