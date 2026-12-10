using MediVista.Core.Infrastructure;
using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/stores")]
public class StoresController : ControllerBase
{
    private readonly InventoryService _inv;
    public StoresController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize]
    public Task<List<StoreDto>> List(bool includeInactive = false) => _inv.ListStoresAsync(includeInactive);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<StoreDto> Create(StoreDto d) => _inv.SaveStoreAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<StoreDto> Update(int id, StoreDto d) => _inv.SaveStoreAsync(id, d);
}

[ApiController, Route("api/vendors")]
public class VendorsController : ControllerBase
{
    private readonly InventoryService _inv;
    public VendorsController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize(Policy = Policies.Inventory)]
    public Task<List<VendorDto>> List(string? q, bool includeInactive = false) => _inv.ListVendorsAsync(q, includeInactive);

    [HttpPost, Authorize(Policy = Policies.PurchaseApproval)]
    public Task<VendorDto> Create(VendorDto d) => _inv.SaveVendorAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.PurchaseApproval)]
    public Task<VendorDto> Update(int id, VendorDto d) => _inv.SaveVendorAsync(id, d);
}

[ApiController, Route("api/stock")]
public class StockController : ControllerBase
{
    private readonly InventoryService _inv;
    public StockController(InventoryService inv) => _inv = inv;

    /// <summary>Stock of each drug in a store. belowReorder = the reorder list.</summary>
    [HttpGet, Authorize(Policy = Policies.StockView)]
    public Task<List<StockSummaryDto>> Summary(int storeId, string? q, bool belowReorder = false, bool includeZero = false) =>
        _inv.GetStockAsync(storeId, q, belowReorder, includeZero);

    [HttpGet("batches"), Authorize(Policy = Policies.StockView)]
    public Task<List<StockBatchDto>> Batches(int? storeId, int? drugId, bool includeEmpty = false) => _inv.GetBatchesAsync(storeId, drugId, includeEmpty);

    [HttpGet("expiry"), Authorize(Policy = Policies.StockView)]
    public Task<List<StockBatchDto>> Expiry(int days = 90, int? storeId = null) => _inv.ExpiryAlertsAsync(days, storeId);

    [HttpGet("movements"), Authorize(Policy = Policies.StockView)]
    public Task<List<StockMovementDto>> Movements(int? storeId, int? drugId, int? batchId, DateOnly? from, DateOnly? to, int take = 500) =>
        _inv.MovementsAsync(storeId, drugId, batchId, from, to, take);

    [HttpPost("adjust"), Authorize(Policy = Policies.PurchaseApproval)]
    public Task<StockBatchDto> Adjust(StockAdjustmentRequest r) => _inv.AdjustAsync(r);
}

[ApiController, Route("api/purchase-orders")]
public class PurchaseOrdersController : ControllerBase
{
    private readonly InventoryService _inv;
    public PurchaseOrdersController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize(Policy = Policies.Inventory)]
    public Task<List<PurchaseOrderDto>> List(PurchaseOrderStatus? status, int? vendorId, bool openOnly = false) => _inv.ListPosAsync(status, vendorId, openOnly);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.Inventory)]
    public Task<PurchaseOrderDto> Get(int id) => _inv.GetPoAsync(id);

    [HttpPost, Authorize(Policy = Policies.Inventory)]
    public Task<PurchaseOrderDto> Create(SavePurchaseOrderRequest r) => _inv.SavePoAsync(null, r);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Inventory)]
    public Task<PurchaseOrderDto> Update(int id, SavePurchaseOrderRequest r) => _inv.SavePoAsync(id, r);

    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.PurchaseApproval)]
    public Task<PurchaseOrderDto> Approve(int id) => _inv.ApprovePoAsync(id);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.PurchaseApproval)]
    public Task<PurchaseOrderDto> Cancel(int id, ReasonRequest b) => _inv.CancelPoAsync(id, b.Reason);
}

[ApiController, Route("api/grns")]
public class GrnsController : ControllerBase
{
    private readonly InventoryService _inv;
    public GrnsController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize(Policy = Policies.Inventory)]
    public Task<List<GrnDto>> List(DateOnly? from, DateOnly? to, int? vendorId) => _inv.ListGrnsAsync(from, to, vendorId);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.Inventory)]
    public Task<GrnDto> Get(int id) => _inv.GetGrnAsync(id);

    [HttpPost, Authorize(Policy = Policies.Inventory)]
    public Task<GrnDto> Create(CreateGrnRequest r) => _inv.CreateGrnAsync(r);
}

[ApiController, Route("api/transfers")]
public class TransfersController : ControllerBase
{
    private readonly InventoryService _inv;
    public TransfersController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize(Policy = Policies.Inventory)]
    public Task<List<StockTransferDto>> List(int? storeId, DateOnly? from, DateOnly? to) => _inv.ListTransfersAsync(storeId, from, to);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.Inventory)]
    public Task<StockTransferDto> Get(int id) => _inv.GetTransferAsync(id);

    [HttpPost, Authorize(Policy = Policies.Inventory)]
    public Task<StockTransferDto> Create(CreateTransferRequest r) => _inv.TransferAsync(r);
}

[ApiController, Route("api/indents")]
public class IndentsController : ControllerBase
{
    private readonly InventoryService _inv;
    public IndentsController(InventoryService inv) => _inv = inv;

    [HttpGet, Authorize(Policy = Policies.StockView)]
    public Task<List<IndentDto>> List(int? storeId, bool openOnly = false) => _inv.ListIndentsAsync(storeId, openOnly);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.StockView)]
    public Task<IndentDto> Get(int id) => _inv.GetIndentAsync(id);

    /// <summary>Wards (nurses) and stores raise indents.</summary>
    [HttpPost, Authorize(Policy = Policies.WardStock)]
    public Task<IndentDto> Create(CreateIndentRequest r) => _inv.CreateIndentAsync(r);

    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.Inventory)]
    public Task<IndentDto> Reject(int id, ReasonRequest b) => _inv.CloseIndentAsync(id, true, b.Reason);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.WardStock)]
    public Task<IndentDto> Cancel(int id, ReasonRequest b) => _inv.CloseIndentAsync(id, false, b.Reason);
}

[ApiController, Route("api/pharmacy")]
public class PharmacyController : ControllerBase
{
    private readonly PharmacyService _ph;
    public PharmacyController(PharmacyService ph) => _ph = ph;

    [HttpPost("sales"), Authorize(Policy = Policies.Pharmacy)]
    public Task<BillDto> Sell(PharmacySaleRequest r) => _ph.SellAsync(r);

    [HttpGet("sales/find"), Authorize(Policy = Policies.Pharmacy)]
    public Task<BillDto> FindSale(string billNo) => _ph.FindSaleAsync(billNo);

    [HttpPost("sales/{billId:int}/return"), Authorize(Policy = Policies.Pharmacy)]
    public Task<BillDto> Return(int billId, PharmacyReturnRequest r) => _ph.ReturnAsync(billId, r);

    [HttpGet("prescription-visits"), Authorize(Policy = Policies.Pharmacy)]
    public Task<List<PrescriptionVisitDto>> PrescriptionVisits(int patientId) => _ph.PrescriptionVisitsAsync(patientId);

    [HttpGet("prescription/{opVisitId:int}"), Authorize(Policy = Policies.Pharmacy)]
    public Task<List<PrescriptionFillLine>> Prescription(int opVisitId, int storeId) => _ph.PrescriptionFillAsync(opVisitId, storeId);

    /// <summary>Consumables used on a patient (nurses / wards): charged on a bill.</summary>
    [HttpPost("patient-issue"), Authorize(Policy = Policies.WardStock)]
    public Task<BillDto> IssueToPatient(PatientIssueRequest r) => _ph.IssueToPatientAsync(r);

    [HttpGet("schedule-register"), Authorize(Policy = Policies.Pharmacy)]
    public Task<List<ScheduleRegisterRow>> ScheduleRegister(DateOnly from, DateOnly to, DrugSchedule? schedule) =>
        _ph.ScheduleRegisterAsync(from, to, schedule);
}

[ApiController, Route("api/pharmacy-reports"), Authorize(Policy = Policies.PharmacyReports)]
public class PharmacyReportsController : ControllerBase
{
    private readonly PharmacyReportService _svc;
    private readonly PharmacyService _ph;
    private readonly IClock _clock;
    public PharmacyReportsController(PharmacyReportService svc, PharmacyService ph, IClock clock) { _svc = svc; _ph = ph; _clock = clock; }

    [HttpGet("sales")]
    public Task<PharmacySalesReport> Sales(DateOnly? from, DateOnly? to, int? storeId) =>
        _svc.SalesAsync(from ?? _clock.Today, to ?? from ?? _clock.Today, storeId);

    [HttpGet("purchases")]
    public Task<PurchaseRegister> Purchases(DateOnly? from, DateOnly? to, int? vendorId) =>
        _svc.PurchaseRegisterAsync(from ?? _clock.Today, to ?? from ?? _clock.Today, vendorId);

    [HttpGet("stock-value")]
    public Task<List<StockValuationRow>> StockValue(int? storeId) => _svc.StockValuationAsync(storeId);

    [HttpGet("schedule-register")]
    public Task<List<ScheduleRegisterRow>> ScheduleRegister(DateOnly? from, DateOnly? to, DrugSchedule? schedule) =>
        _ph.ScheduleRegisterAsync(from ?? _clock.Today, to ?? from ?? _clock.Today, schedule);
}

[ApiController, Route("api/purchase-returns"), Authorize(Policy = Policies.Inventory)]
public class PurchaseReturnsController : ControllerBase
{
    private readonly InventoryService _svc;
    private readonly IClock _clock;
    public PurchaseReturnsController(InventoryService svc, IClock clock) { _svc = svc; _clock = clock; }

    [HttpGet]
    public Task<List<PurchaseReturnDto>> List(DateOnly? from, DateOnly? to) =>
        _svc.ListPurchaseReturnsAsync(from ?? _clock.Today.AddDays(-30), to ?? _clock.Today);

    [HttpGet("{id:int}")]
    public Task<PurchaseReturnDto> Get(int id) => _svc.GetPurchaseReturnAsync(id);

    [HttpPost]
    public Task<PurchaseReturnDto> Create(PurchaseReturnRequest r) => _svc.ReturnToVendorAsync(r);
}
