using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>One parameter row in the result entry sheet.</summary>
public partial class LabResultRow : ObservableObject
{
    public int ParameterId { get; init; }
    public string Name { get; init; } = "";
    public string? Section { get; init; }
    public string? Unit { get; init; }
    public string? ReferenceText { get; init; }
    public bool IsOption { get; init; }
    public bool IsFree => !IsOption;
    public string[] Choices { get; init; } = Array.Empty<string>();
    public ResultFlag Flag { get; init; }
    public bool ShowSection { get; init; }
    [ObservableProperty] private string? _value;

    public string FlagText => Flag switch
    {
        ResultFlag.Low => "L", ResultFlag.High => "H", ResultFlag.Abnormal => "*",
        ResultFlag.CriticalLow => "CRITICAL L", ResultFlag.CriticalHigh => "CRITICAL H", _ => ""
    };
    public bool IsCritical => Flag is ResultFlag.CriticalLow or ResultFlag.CriticalHigh;
}

public partial class LabViewModel : ViewModelBase
{
    public ObservableCollection<OrderItemDto> Items { get; } = new();
    public ObservableCollection<LabResultRow> Results { get; } = new();
    public string[] StatusFilters { get; } = { "All", "Awaiting sample", "Sample collected", "Result entered", "Validated" };

    [ObservableProperty] private bool _pendingOnly = true;
    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private string _statusFilter = "All";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private OrderItemDto? _selected;
    [ObservableProperty] private string? _remarks;
    [ObservableProperty] private string _summary = "";

    public bool CanEnter => Session.Can(Policies.Lab);
    public bool CanValidate => Session.Can(Policies.LabValidate);
    public bool HasSelection => Selected != null;
    public bool ShowDate => !PendingOnly;
    public bool CanCollect => CanEnter && Selected?.Status == OrderItemStatus.Billed;
    public bool CanReject => CanEnter && Selected?.Status == OrderItemStatus.SampleCollected;
    public bool CanEditResults => CanEnter && Selected?.Status is OrderItemStatus.SampleCollected or OrderItemStatus.ResultEntered;
    public bool CanValidateNow => CanValidate && Selected?.Status == OrderItemStatus.ResultEntered;
    public bool CanAmend => CanValidate && Selected?.Status == OrderItemStatus.Validated;
    public bool CanPrint => Selected?.Status == OrderItemStatus.Validated;
    public bool CanPrintLabels => CanEnter && Selected?.Status is OrderItemStatus.SampleCollected or OrderItemStatus.ResultEntered or OrderItemStatus.Validated;
    public bool ShowResults => Selected?.Status is OrderItemStatus.SampleCollected or OrderItemStatus.ResultEntered or OrderItemStatus.Validated;

    public override Task LoadAsync() => Refresh();

    partial void OnPendingOnlyChanged(bool value) { OnPropertyChanged(nameof(ShowDate)); _ = Refresh(); }
    partial void OnDateChanged(DateTime? value) { if (!PendingOnly) _ = Refresh(); }
    partial void OnStatusFilterChanged(string value) => _ = Refresh();

    [RelayCommand]
    private Task Refresh() => RunAsync(async () =>
    {
        var url = $"api/lab/worklist?pendingOnly={PendingOnly}";
        if (!PendingOnly) url += $"&from={(Date ?? DateTime.Today):yyyy-MM-dd}";
        var status = StatusFilter switch
        {
            "Awaiting sample" => "Billed", "Sample collected" => "SampleCollected",
            "Result entered" => "ResultEntered", "Validated" => "Validated", _ => null
        };
        if (status != null) url += $"&status={status}";
        if (!string.IsNullOrWhiteSpace(Query)) url += $"&q={Uri.EscapeDataString(Query.Trim())}";
        var list = await Api.GetAsync<List<OrderItemDto>>(url);
        var keep = Selected?.Id;
        Items.Clear();
        foreach (var i in list) Items.Add(i);
        Summary = $"{list.Count} test(s)  ·  awaiting sample {list.Count(i => i.Status == OrderItemStatus.Billed)}  ·  " +
                  $"to enter {list.Count(i => i.Status == OrderItemStatus.SampleCollected)}  ·  to validate {list.Count(i => i.Status == OrderItemStatus.ResultEntered)}";
        if (keep != null) Selected = Items.FirstOrDefault(i => i.Id == keep);
    });

    partial void OnSelectedChanged(OrderItemDto? value)
    {
        foreach (var p in new[] { nameof(HasSelection), nameof(CanCollect), nameof(CanReject), nameof(CanEditResults),
                     nameof(CanValidateNow), nameof(CanAmend), nameof(CanPrint), nameof(CanPrintLabels), nameof(ShowResults) })
            OnPropertyChanged(p);
        Results.Clear();
        Remarks = value?.Remarks;
        if (value != null && ShowResults) _ = RunAsync(() => LoadResults(value.Id));
    }

    private async Task LoadResults(int itemId)
    {
        var sheet = await Api.GetAsync<LabItemResultsDto>($"api/lab/items/{itemId}/results");
        Results.Clear();
        string? section = null;
        foreach (var r in sheet.Results)
        {
            Results.Add(new LabResultRow
            {
                ParameterId = r.ParameterId, Name = r.Name, Section = r.Section, Unit = r.Unit, ReferenceText = r.ReferenceText,
                IsOption = r.ResultType == LabResultType.Option && !string.IsNullOrWhiteSpace(r.Options),
                Choices = (r.Options ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                Flag = r.Flag, Value = r.Value, ShowSection = !string.IsNullOrEmpty(r.Section) && r.Section != section
            });
            section = r.Section;
        }
    }

    private void Replace(OrderItemDto updated)
    {
        var old = Items.FirstOrDefault(i => i.Id == updated.Id);
        if (old != null) Items[Items.IndexOf(old)] = updated;
        Selected = updated;
    }

    [RelayCommand]
    private async Task CollectSample()
    {
        if (Selected == null) return;
        var orderId = Selected.OrderId;
        var keep = Selected.Id;
        if (await RunAsync(async () =>
            {
                var order = await Api.PostAsync<OrderDto>($"api/lab/orders/{orderId}/collect", new CollectSampleRequest());
                Info = $"Sample {order.Items.FirstOrDefault()?.SampleNo} collected for {order.Items.Count(i => i.Status == OrderItemStatus.SampleCollected)} test(s). Label the tube with this number.";
            }))
        {
            await Refresh();
            Selected = Items.FirstOrDefault(i => i.Id == keep);
            await RunAsync(() => Api.OpenPrintAsync($"api/print/sample-labels/{orderId}", "Labels" + orderId));
        }
    }

    [RelayCommand]
    private Task PrintLabels() => Selected == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/sample-labels/{Selected.OrderId}", "Labels" + Selected.OrderId));

    [RelayCommand]
    private async Task RejectSample()
    {
        if (Selected == null) return;
        var reason = await Dialogs.PromptAsync("Reject sample", $"Reject the sample for {Selected.TestName}?\nThe test goes back for a new sample.\n\nReason (haemolysed, clotted, too little...):");
        if (reason == null) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/lab/items/{Selected.Id}/reject", new ReasonRequest { Reason = reason })),
            "Sample rejected. Collect a new sample.");
    }

    [RelayCommand]
    private async Task SaveResults()
    {
        if (Selected == null) return;
        var req = new SaveLabResultsRequest
        {
            Remarks = Remarks,
            Results = Results.Select(r => new LabResultInput { ParameterId = r.ParameterId, Value = r.Value }).ToList()
        };
        var id = Selected.Id;
        if (await RunAsync(async () =>
            {
                var sheet = await Api.PutAsync<LabItemResultsDto>($"api/lab/items/{id}/results", req);
                Replace(sheet.Item);
            }, "Results saved. Another person must validate them."))
            await RunAsync(() => LoadResults(id));
    }

    [RelayCommand]
    private async Task Validate()
    {
        if (Selected == null) return;
        if (Results.Any(r => r.IsCritical) &&
            !await Dialogs.ConfirmAsync("Critical value", "This report has a CRITICAL value. Inform the doctor / ward by phone, then validate.", "Validate")) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/lab/items/{Selected.Id}/validate")), "Validated. The report can be printed.");
    }

    [RelayCommand]
    private async Task Amend()
    {
        if (Selected == null) return;
        var reason = await Dialogs.PromptAsync("Amend validated result", $"Reopen {Selected.TestName} for correction?\n\nReason:");
        if (reason == null) return;
        await RunAsync(async () => Replace(await Api.PostAsync<OrderItemDto>($"api/lab/items/{Selected.Id}/amend", new ReasonRequest { Reason = reason })),
            "Reopened. Correct the results, save and validate again.");
    }

    [RelayCommand]
    private Task PrintReport() => Selected == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/lab-report/{Selected.OrderId}", "Lab" + Selected.OrderNo));
}
