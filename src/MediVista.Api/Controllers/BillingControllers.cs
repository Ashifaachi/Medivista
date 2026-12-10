using MediVista.Api.Infrastructure;
using MediVista.Core.Infrastructure;
using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/bills")]
public class BillsController : ControllerBase
{
    private readonly BillingService _svc;
    public BillsController(BillingService svc) => _svc = svc;

    [HttpGet, Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Cashier},{Roles.Receptionist},{Roles.Accountant}")]
    public Task<PagedResult<BillListItem>> List(DateOnly? from, DateOnly? to, BillStatus? status, BillType? type,
        int? patientId, string? q, bool dueOnly = false, int page = 1, int pageSize = 50) =>
        _svc.ListAsync(from, to, status, type, patientId, q, dueOnly, page, pageSize);

    [HttpGet("{id:int}"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Cashier},{Roles.Receptionist},{Roles.Accountant}")]
    public Task<BillDto> Get(int id) => _svc.GetAsync(id);

    [HttpPost, Authorize(Policy = Policies.Billing)]
    public Task<BillDto> Create(CreateBillRequest r) => _svc.CreateAsync(r);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Billing)]
    public Task<BillDto> UpdateDraft(int id, CreateBillRequest r) => _svc.UpdateDraftAsync(id, r);

    [HttpPost("{id:int}/finalize"), Authorize(Policy = Policies.Billing)]
    public Task<BillDto> Finalize(int id) => _svc.FinalizeAsync(id);

    [HttpPost("{id:int}/payments"), Authorize(Policy = Policies.Billing)]
    public Task<BillDto> Pay(int id, PaymentInput p) => _svc.AddPaymentAsync(id, p);

    [HttpPost("{id:int}/refund"), Authorize(Policy = Policies.BillApproval)]
    public Task<BillDto> Refund(int id, RefundRequest r) => _svc.RefundAsync(id, r);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.BillApproval)]
    public Task<BillDto> Cancel(int id, StatusChangeRequest r) => _svc.CancelAsync(id, r.Reason);
}

[ApiController, Route("api/advances")]
public class AdvancesController : ControllerBase
{
    private readonly BillingService _svc;
    public AdvancesController(BillingService svc) => _svc = svc;

    [HttpPost, Authorize(Policy = Policies.Billing)]
    public Task<PaymentDto> Deposit(AdvanceDepositRequest r) => _svc.DepositAdvanceAsync(r);

    [HttpPost("{patientId:int}/refund"), Authorize(Policy = Policies.BillApproval)]
    public Task<PaymentDto> Refund(int patientId, RefundRequest r) => _svc.RefundAdvanceAsync(patientId, r);

    [HttpGet("payments/{id:int}"), Authorize(Policy = Policies.Billing)]
    public Task<PaymentDto> Payment(int id) => _svc.GetPaymentAsync(id);
}

[ApiController, Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly ReportService _svc;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    public ReportsController(ReportService svc, ICurrentUser user, IClock clock) { _svc = svc; _user = user; _clock = clock; }

    [HttpGet("dashboard")]
    public Task<DashboardDto> Dashboard() => _svc.DashboardAsync();

    [HttpGet("collection"), Authorize(Policy = Policies.Reports)]
    public Task<CollectionReport> Collection(DateOnly? from, DateOnly? to, string? user) =>
        _svc.CollectionAsync(from ?? _clock.Today, to ?? from ?? _clock.Today, user);

    /// <summary>Cash counter closing for the logged-in cashier.</summary>
    [HttpGet("my-collection"), Authorize(Policy = Policies.Billing)]
    public Task<CollectionReport> MyCollection(DateOnly? date) =>
        _svc.CollectionAsync(date ?? _clock.Today, date ?? _clock.Today, _user.Username);

    [HttpGet("op-census"), Authorize(Policy = Policies.Reports)]
    public Task<List<OpCensusRow>> OpCensus(DateOnly? from, DateOnly? to) =>
        _svc.OpCensusAsync(from ?? _clock.Today, to ?? from ?? _clock.Today);

    [HttpGet("revenue"), Authorize(Policy = Policies.Reports)]
    public Task<List<RevenueRow>> Revenue(DateOnly? from, DateOnly? to, string groupBy = "category") =>
        _svc.RevenueAsync(from ?? _clock.Today, to ?? from ?? _clock.Today, groupBy);
}

[ApiController, Route("api/print")]
public class PrintController : ControllerBase
{
    private readonly PrintService _print;
    public PrintController(PrintService print) => _print = print;

    [HttpGet("token/{visitId:int}"), Authorize(Policy = Policies.ClinicalQueue)]
    public async Task<ContentResult> Token(int visitId) => Html(await _print.TokenAsync(visitId));

    [HttpGet("bill/{billId:int}"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Cashier},{Roles.Receptionist},{Roles.Accountant},{Roles.Pharmacist},{Roles.Nurse}")]
    public async Task<ContentResult> Bill(int billId) => Html(await _print.BillAsync(billId));

    [HttpGet("receipt/{paymentId:int}"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Cashier},{Roles.Receptionist},{Roles.Pharmacist}")]
    public async Task<ContentResult> Receipt(int paymentId) => Html(await _print.ReceiptAsync(paymentId));

    [HttpGet("prescription/{visitId:int}"), Authorize(Policy = Policies.ClinicalQueue)]
    public async Task<ContentResult> Prescription(int visitId) => Html(await _print.OpSheetAsync(visitId));

    [HttpGet("sample-labels/{orderId:int}"), Authorize(Policy = Policies.Lab)]
    public async Task<ContentResult> SampleLabels(int orderId) => Html(await _print.SampleLabelsAsync(orderId));

    [HttpGet("lab-report/{orderId:int}"), Authorize(Policy = Policies.Investigations)]
    public async Task<ContentResult> LabReport(int orderId) => Html(await _print.LabReportAsync(orderId));

    [HttpGet("radiology-report/{itemId:int}"), Authorize(Policy = Policies.Investigations)]
    public async Task<ContentResult> RadiologyReport(int itemId) => Html(await _print.RadiologyReportAsync(itemId));

    [HttpGet("purchase-order/{id:int}"), Authorize(Policy = Policies.Inventory)]
    public async Task<ContentResult> PurchaseOrder(int id) => Html(await _print.PurchaseOrderAsync(id));

    [HttpGet("grn/{id:int}"), Authorize(Policy = Policies.Inventory)]
    public async Task<ContentResult> Grn(int id) => Html(await _print.GrnAsync(id));

    [HttpGet("purchase-return/{id:int}"), Authorize(Policy = Policies.Inventory)]
    public async Task<ContentResult> PurchaseReturn(int id) => Html(await _print.PurchaseReturnAsync(id));

    [HttpGet("transfer/{id:int}"), Authorize(Policy = Policies.StockView)]
    public async Task<ContentResult> Transfer(int id) => Html(await _print.TransferAsync(id));

    [HttpGet("admission/{id:int}"), Authorize(Policy = Policies.InpatientView)]
    public async Task<ContentResult> Admission(int id) => Html(await _print.AdmissionSlipAsync(id));

    [HttpGet("discharge-summary/{id:int}"), Authorize(Policy = Policies.InpatientView)]
    public async Task<ContentResult> DischargeSummary(int id) => Html(await _print.DischargeSummaryAsync(id));

    [HttpGet("mlc-register"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Doctor}")]
    public async Task<ContentResult> MlcRegister(DateOnly from, DateOnly to) => Html(await _print.MlcRegisterAsync(from, to));

    [HttpGet("ip-interim/{id:int}"), Authorize(Policy = Policies.InpatientView)]
    public async Task<ContentResult> IpInterim(int id) => Html(await _print.IpInterimBillAsync(id));

    private static ContentResult Html(string html) => new() { Content = html, ContentType = "text/html; charset=utf-8", StatusCode = 200 };
}
