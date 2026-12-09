using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class BillsViewModel : ViewModelBase
{
    public ObservableCollection<BillListItem> Bills { get; } = new();
    public string[] StatusFilters { get; } = { "All", "Draft", "Finalized", "Cancelled" };

    [ObservableProperty] private DateTime? _from = DateTime.Today;
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    [ObservableProperty] private string _statusFilter = "All";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private bool _dueOnly;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private BillListItem? _selected;
    [ObservableProperty] private BillDto? _bill;
    [ObservableProperty] private PaymentMode _payMode = PaymentMode.Cash;
    [ObservableProperty] private decimal _payAmount;
    [ObservableProperty] private string? _payReference;

    public bool HasBill => Bill != null;
    public bool CanPay => Bill is { Status: BillStatus.Finalized, Balance: > 0 } && Session.Can(Policies.Billing);
    public bool CanFinalize => Bill is { Status: BillStatus.Draft } && Session.Can(Policies.Billing);
    public bool CanApprove => Bill is { Status: not BillStatus.Cancelled } && Session.Can(Policies.BillApproval);

    public override Task LoadAsync() => Search();

    [RelayCommand]
    private Task Search() => RunAsync(async () =>
    {
        var url = $"api/bills?pageSize=500&dueOnly={DueOnly}&q={Uri.EscapeDataString(Query)}";
        if (!DueOnly)
        {
            if (From is { } f) url += $"&from={f:yyyy-MM-dd}";
            if (To is { } t) url += $"&to={t:yyyy-MM-dd}";
        }
        if (StatusFilter != "All") url += $"&status={StatusFilter}";
        var r = await Api.GetAsync<PagedResult<BillListItem>>(url);
        Bills.Clear();
        foreach (var b in r.Items) Bills.Add(b);
        var live = r.Items.Where(b => b.Status != BillStatus.Cancelled).ToList();
        Summary = $"{r.Total} bill(s)  ·  Net ₹ {live.Sum(b => b.NetAmount):#,##0.00}  ·  Received ₹ {live.Sum(b => b.PaidAmount):#,##0.00}  ·  Due ₹ {live.Sum(b => b.Balance):#,##0.00}";
    });

    partial void OnSelectedChanged(BillListItem? value)
    {
        if (value != null) _ = RunAsync(() => Open(value.Id));
    }

    private async Task Open(int id)
    {
        Bill = await Api.GetAsync<BillDto>($"api/bills/{id}");
        PayAmount = Bill.Balance > 0 ? Bill.Balance : 0;
        PayReference = null;
        OnPropertyChanged(nameof(HasBill));
        OnPropertyChanged(nameof(CanPay));
        OnPropertyChanged(nameof(CanFinalize));
        OnPropertyChanged(nameof(CanApprove));
    }

    private async Task AfterChange(BillDto b)
    {
        await Open(b.Id);
        var i = Bills.ToList().FindIndex(x => x.Id == b.Id);
        if (i >= 0)
            Bills[i] = new BillListItem
            {
                Id = b.Id, BillNo = b.BillNo, BillType = b.BillType, Status = b.Status, Uhid = b.Uhid, PatientName = b.PatientName,
                BillDate = b.BillDate, NetAmount = b.NetAmount, PaidAmount = b.PaidAmount - b.RefundedAmount, Balance = b.Balance, CreatedBy = b.CreatedBy
            };
    }

    [RelayCommand]
    private async Task Pay()
    {
        if (Bill == null) return;
        BillDto? b = null;
        if (await RunAsync(async () => b = await Api.PostAsync<BillDto>($"api/bills/{Bill.Id}/payments",
                new PaymentInput { Mode = PayMode, Amount = PayAmount, Reference = PayReference }), "Payment received."))
        {
            await AfterChange(b!);
            var last = b!.Payments.LastOrDefault();
            if (last != null) await RunAsync(() => Api.OpenPrintAsync($"api/print/receipt/{last.Id}", "Receipt" + last.ReceiptNo));
        }
    }

    [RelayCommand]
    private async Task FinalizeBill()
    {
        if (Bill == null) return;
        BillDto? b = null;
        if (await RunAsync(async () => b = await Api.PostAsync<BillDto>($"api/bills/{Bill.Id}/finalize"), "Bill finalized.")) await AfterChange(b!);
    }

    [RelayCommand]
    private async Task Refund()
    {
        if (Bill == null) return;
        var refundable = Bill.PaidAmount - Bill.RefundedAmount;
        var amountText = await Dialogs.PromptAsync("Refund", $"Refundable: ₹ {refundable:0.00}\nAmount to refund (paid back in cash):", refundable.ToString("0.00"));
        if (amountText == null) return;
        if (!decimal.TryParse(amountText, out var amount)) { Error = "Enter a valid amount."; return; }
        var reason = await Dialogs.PromptAsync("Refund", "Reason for refund:");
        if (reason == null) return;
        BillDto? b = null;
        if (await RunAsync(async () => b = await Api.PostAsync<BillDto>($"api/bills/{Bill.Id}/refund",
                new RefundRequest { Amount = amount, Mode = PaymentMode.Cash, Reason = reason }), "Refund recorded."))
            await AfterChange(b!);
    }

    [RelayCommand]
    private async Task Cancel()
    {
        if (Bill == null) return;
        var reason = await Dialogs.PromptAsync("Cancel bill", $"Cancel bill {Bill.BillNo}? This cannot be undone.\nRefund any amount paid first.\n\nReason:");
        if (reason == null) return;
        BillDto? b = null;
        if (await RunAsync(async () => b = await Api.PostAsync<BillDto>($"api/bills/{Bill.Id}/cancel", new StatusChangeRequest { Reason = reason }), "Bill cancelled."))
            await AfterChange(b!);
    }

    [RelayCommand]
    private Task PrintBill() => Bill == null ? Task.CompletedTask : RunAsync(() => Api.OpenPrintAsync($"api/print/bill/{Bill.Id}", "Bill" + Bill.BillNo));

    [RelayCommand]
    private Task PrintReceipt(PaymentDto p) => RunAsync(() => Api.OpenPrintAsync($"api/print/receipt/{p.Id}", "Receipt" + p.ReceiptNo));
}
