using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly InvestigationService _inv;
    public OrdersController(InvestigationService inv) => _inv = inv;

    /// <summary>Doctor orders lab / radiology tests (one order per type is created).</summary>
    [HttpPost, Authorize(Policy = Policies.OrderTests)]
    public Task<List<OrderDto>> Create(CreateOrderRequest r) => _inv.CreateOrderAsync(r);

    [HttpGet, Authorize(Policy = Policies.Investigations)]
    public Task<List<OrderDto>> List(int? patientId, int? opVisitId) => _inv.ListOrdersAsync(patientId, opVisitId);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.Investigations)]
    public Task<OrderDto> Get(int id) => _inv.GetOrderAsync(id);

    /// <summary>Ordered tests not billed yet (for the billing counter).</summary>
    [HttpGet("pending-billing"), Authorize(Policy = Policies.Billing)]
    public Task<List<OrderItemDto>> PendingBilling(int patientId) => _inv.PendingBillingAsync(patientId);

    [HttpPost("bill"), Authorize(Policy = Policies.Billing)]
    public Task<BillDto> Bill(BillOrdersRequest r) => _inv.BillOrderItemsAsync(r);

    [HttpPost("items/{itemId:int}/cancel"), Authorize(Policy = Policies.OrderTests)]
    public Task<OrderItemDto> CancelItem(int itemId, ReasonRequest r) => _inv.CancelOrderItemAsync(itemId, r.Reason);
}

[ApiController, Route("api/lab")]
public class LabController : ControllerBase
{
    private readonly InvestigationService _inv;
    public LabController(InvestigationService inv) => _inv = inv;

    [HttpGet("worklist"), Authorize(Policy = Policies.Investigations)]
    public Task<List<OrderItemDto>> Worklist(DateOnly? from, DateOnly? to, OrderItemStatus? status, string? q, bool pendingOnly = false) =>
        _inv.WorklistAsync(InvestigationType.Laboratory, from, to, status, q, pendingOnly);

    [HttpPost("orders/{orderId:int}/collect"), Authorize(Policy = Policies.Lab)]
    public Task<OrderDto> Collect(int orderId, CollectSampleRequest r) => _inv.CollectSamplesAsync(orderId, r);

    [HttpPost("items/{itemId:int}/reject"), Authorize(Policy = Policies.Lab)]
    public Task<OrderItemDto> Reject(int itemId, ReasonRequest r) => _inv.RejectSampleAsync(itemId, r.Reason);

    [HttpGet("items/{itemId:int}/results"), Authorize(Policy = Policies.Investigations)]
    public Task<LabItemResultsDto> Results(int itemId) => _inv.GetLabResultsAsync(itemId);

    [HttpPut("items/{itemId:int}/results"), Authorize(Policy = Policies.Lab)]
    public Task<LabItemResultsDto> SaveResults(int itemId, SaveLabResultsRequest r) => _inv.SaveLabResultsAsync(itemId, r);

    [HttpPost("items/{itemId:int}/validate"), Authorize(Policy = Policies.LabValidate)]
    public Task<OrderItemDto> Validate(int itemId) => _inv.ValidateAsync(itemId);

    [HttpPost("items/{itemId:int}/amend"), Authorize(Policy = Policies.LabValidate)]
    public Task<OrderItemDto> Amend(int itemId, ReasonRequest r) => _inv.AmendAsync(itemId, r.Reason);

    [HttpGet("tests"), Authorize(Policy = Policies.Investigations)]
    public Task<List<LabTestDto>> Tests() => _inv.ListLabTestsAsync();

    [HttpGet("tests/{serviceItemId:int}"), Authorize(Policy = Policies.Investigations)]
    public Task<LabTestDto> Test(int serviceItemId) => _inv.GetLabTestAsync(serviceItemId);

    [HttpPut("tests/{serviceItemId:int}"), Authorize(Policy = Policies.Masters)]
    public Task<LabTestDto> SaveTest(int serviceItemId, LabTestDto d) => _inv.SaveLabTestAsync(serviceItemId, d);
}

[ApiController, Route("api/radiology")]
public class RadiologyController : ControllerBase
{
    private readonly InvestigationService _inv;
    public RadiologyController(InvestigationService inv) => _inv = inv;

    [HttpGet("worklist"), Authorize(Policy = Policies.Investigations)]
    public Task<List<OrderItemDto>> Worklist(DateOnly? from, DateOnly? to, OrderItemStatus? status, string? q, bool pendingOnly = false) =>
        _inv.WorklistAsync(InvestigationType.Radiology, from, to, status, q, pendingOnly);

    [HttpPost("items/{itemId:int}/performed"), Authorize(Policy = Policies.Radiology)]
    public Task<OrderItemDto> Performed(int itemId) => _inv.MarkPerformedAsync(itemId);

    [HttpPost("items/{itemId:int}/schedule"), Authorize(Policy = Policies.Radiology)]
    public Task<OrderItemDto> Schedule(int itemId, ScheduleScanRequest r) => _inv.ScheduleScanAsync(itemId, r.ScheduledAt);

    [HttpGet("items/{itemId:int}/report"), Authorize(Policy = Policies.Investigations)]
    public Task<RadiologyReportDto> Report(int itemId) => _inv.GetRadiologyReportAsync(itemId);

    [HttpPut("items/{itemId:int}/report"), Authorize(Policy = Policies.Radiology)]
    public Task<RadiologyReportDto> SaveReport(int itemId, SaveRadiologyReportRequest r) => _inv.SaveRadiologyReportAsync(itemId, r);

    [HttpPost("items/{itemId:int}/amend"), Authorize(Policy = Policies.RadiologyReport)]
    public Task<OrderItemDto> Amend(int itemId, ReasonRequest r) => _inv.AmendAsync(itemId, r.Reason);

    [HttpGet("templates"), Authorize(Policy = Policies.Investigations)]
    public Task<List<RadiologyTemplateDto>> Templates(int? serviceItemId) => _inv.ListTemplatesAsync(serviceItemId);

    [HttpPost("templates"), Authorize(Policy = Policies.Masters)]
    public Task<RadiologyTemplateDto> SaveTemplate(RadiologyTemplateDto d) => _inv.SaveTemplateAsync(d);
}
