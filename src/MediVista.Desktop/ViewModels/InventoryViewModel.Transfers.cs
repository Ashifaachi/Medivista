using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class QtyLine : ObservableObject
{
    public int DrugId { get; init; }
    public string DrugName { get; init; } = "";
    public string Unit { get; init; } = "";
    public decimal Pending { get; init; }
    [ObservableProperty] private decimal _quantity = 1;
}

public partial class InventoryViewModel
{
    public DrugFinder TransferFinder { get; }
    public ObservableCollection<IndentDto> Indents { get; } = new();
    public ObservableCollection<QtyLine> TransferLines { get; } = new();
    public ObservableCollection<StockTransferDto> Transfers { get; } = new();
    [ObservableProperty] private IndentDto? _selectedIndent;
    [ObservableProperty] private StockTransferDto? _selectedTransfer;

    [RelayCommand]
    private Task PrintTransfer() => SelectedTransfer == null ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/transfer/{SelectedTransfer.Id}", "STN" + SelectedTransfer.TransferNo));
    [ObservableProperty] private IndentDto? _transferIndent;
    [ObservableProperty] private StoreDto? _transferFrom;
    [ObservableProperty] private StoreDto? _transferTo;
    [ObservableProperty] private string? _transferRemarks;

    public bool HasTransferIndent => TransferIndent != null;
    public string TransferIndentText => TransferIndent == null ? "" : $"Issuing against indent {TransferIndent.IndentNo} from {TransferIndent.FromStoreName}";

    private async Task LoadIndents()
    {
        Indents.Clear();
        foreach (var i in await Api.GetAsync<List<IndentDto>>("api/indents?openOnly=true")) Indents.Add(i);
        Transfers.Clear();
        foreach (var t in await Api.GetAsync<List<StockTransferDto>>($"api/transfers?from={DateTime.Today.AddDays(-30):yyyy-MM-dd}")) Transfers.Add(t);
    }

    [RelayCommand]
    private Task RefreshIndents() => RunAsync(LoadIndents);

    [RelayCommand]
    private void IssueIndent()
    {
        var i = SelectedIndent;
        if (i == null) { Error = "Select an indent."; return; }
        TransferIndent = i;
        TransferFrom = Stores.FirstOrDefault(s => s.Id == i.ToStoreId);
        TransferTo = Stores.FirstOrDefault(s => s.Id == i.FromStoreId);
        TransferLines.Clear();
        foreach (var x in i.Items.Where(x => x.PendingQuantity > 0))
            TransferLines.Add(new QtyLine { DrugId = x.DrugId, DrugName = x.DrugName, Pending = x.PendingQuantity, Quantity = x.PendingQuantity });
        OnPropertyChanged(nameof(HasTransferIndent));
        OnPropertyChanged(nameof(TransferIndentText));
    }

    [RelayCommand]
    private async Task RejectIndent()
    {
        var i = SelectedIndent;
        if (i == null) { Error = "Select an indent."; return; }
        var reason = await Dialogs.PromptAsync("Reject indent", $"Why is indent {i.IndentNo} being rejected / closed?");
        if (reason == null) return;
        await RunAsync(async () =>
        {
            await Api.PostAsync<IndentDto>($"api/indents/{i.Id}/reject", new ReasonRequest { Reason = reason });
            await LoadIndents();
        }, "Indent closed.");
    }

    [RelayCommand]
    private void AddTransferDrug()
    {
        var d = TransferFinder.Selected;
        if (d == null) return;
        if (TransferLines.Any(l => l.DrugId == d.Id)) return;
        TransferLines.Add(new QtyLine { DrugId = d.Id, DrugName = d.Name, Unit = d.Unit });
    }

    [RelayCommand]
    private void RemoveTransferLine(QtyLine l) => TransferLines.Remove(l);

    [RelayCommand]
    private void ClearTransfer()
    {
        TransferIndent = null; TransferLines.Clear(); TransferRemarks = null;
        OnPropertyChanged(nameof(HasTransferIndent)); OnPropertyChanged(nameof(TransferIndentText));
    }

    [RelayCommand]
    private async Task SaveTransfer()
    {
        if (TransferFrom == null || TransferTo == null) { Error = "Choose both stores."; return; }
        var lines = TransferLines.Where(l => l.Quantity > 0).ToList();
        if (lines.Count == 0) { Error = "Add the items to send."; return; }
        var req = new CreateTransferRequest
        {
            FromStoreId = TransferFrom.Id, ToStoreId = TransferTo.Id, IndentId = TransferIndent?.Id, Remarks = TransferRemarks,
            Items = lines.Select(l => new StockQtyInput { DrugId = l.DrugId, Quantity = l.Quantity }).ToList()
        };
        StockTransferDto? t = null;
        if (await RunAsync(async () => t = await Api.PostAsync<StockTransferDto>("api/transfers", req)))
        {
            Info = $"{t!.TransferNo}: {t.Items.Count} batch line(s) sent from {t.FromStoreName} to {t.ToStoreName} (value ₹ {t.TotalValue:#,##0.00}).";
            ClearTransfer();
            await RunAsync(LoadIndents);
        }
    }
}
