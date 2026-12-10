using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/bed-categories")]
public class BedCategoriesController : ControllerBase
{
    private readonly InpatientService _ip;
    public BedCategoriesController(InpatientService ip) => _ip = ip;

    [HttpGet, Authorize]
    public Task<List<BedCategoryDto>> List(bool includeInactive = false) => _ip.BedCategoriesAsync(includeInactive);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<BedCategoryDto> Create(BedCategoryDto d) => _ip.SaveBedCategoryAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<BedCategoryDto> Update(int id, BedCategoryDto d) => _ip.SaveBedCategoryAsync(id, d);
}

[ApiController, Route("api/ip-packages")]
public class IpPackagesController : ControllerBase
{
    private readonly InpatientService _ip;
    public IpPackagesController(InpatientService ip) => _ip = ip;

    [HttpGet, Authorize]
    public Task<List<IpPackageDto>> List(bool includeInactive = false) => _ip.PackagesAsync(includeInactive);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<IpPackageDto> Create(IpPackageDto d) => _ip.SavePackageAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<IpPackageDto> Update(int id, IpPackageDto d) => _ip.SavePackageAsync(id, d);
}

[ApiController, Route("api/wards")]
public class WardsController : ControllerBase
{
    private readonly InpatientService _ip;
    public WardsController(InpatientService ip) => _ip = ip;

    [HttpGet, Authorize]
    public Task<List<WardDto>> List(bool includeInactive = false) => _ip.WardsAsync(includeInactive);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<WardDto> Create(WardDto d) => _ip.SaveWardAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<WardDto> Update(int id, WardDto d) => _ip.SaveWardAsync(id, d);
}

[ApiController, Route("api/beds")]
public class BedsController : ControllerBase
{
    private readonly InpatientService _ip;
    public BedsController(InpatientService ip) => _ip = ip;

    /// <summary>Bed board: every bed with its patient.</summary>
    [HttpGet, Authorize(Policy = Policies.InpatientView)]
    public Task<List<BedDto>> Board(int? wardId, bool includeInactive = false) => _ip.BedBoardAsync(wardId, includeInactive);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<BedDto> Create(BedDto d) => _ip.SaveBedAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<BedDto> Update(int id, BedDto d) => _ip.SaveBedAsync(id, d);

    /// <summary>Cleaned and ready, or blocked.</summary>
    [HttpPut("{id:int}/status"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Receptionist},{Roles.Nurse}")]
    public Task<BedDto> Status(int id, BedStatusRequest r) => _ip.SetBedStatusAsync(id, r);
}

[ApiController, Route("api/admissions")]
public class AdmissionsController : ControllerBase
{
    private readonly InpatientService _ip;
    public AdmissionsController(InpatientService ip) => _ip = ip;

    [HttpGet, Authorize(Policy = Policies.InpatientView)]
    public Task<List<AdmissionDto>> List(bool current = true, DateOnly? from = null, DateOnly? to = null, string? q = null) =>
        _ip.ListAsync(current, from, to, q);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.InpatientView)]
    public Task<AdmissionDto> Get(int id) => _ip.GetAsync(id);

    [HttpGet("patient/{patientId:int}/current"), Authorize(Policy = Policies.PatientRead)]
    public async Task<ActionResult<AdmissionDto>> Current(int patientId) =>
        await _ip.CurrentForPatientAsync(patientId) is { } a ? a : NoContent();

    [HttpPost, Authorize(Policy = Policies.Admission)]
    public Task<AdmissionDto> Admit(AdmitRequest r) => _ip.AdmitAsync(r);

    [HttpPost("{id:int}/transfer"), Authorize(Policy = Policies.Admission)]
    public Task<AdmissionDto> Transfer(int id, TransferBedRequest r) => _ip.TransferAsync(id, r);

    [HttpPost("{id:int}/advise-discharge"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<AdmissionDto> AdviseDischarge(int id, DischargeAdviceRequest r) => _ip.AdviseDischargeAsync(id, r);

    [HttpPost("{id:int}/revoke-discharge-advice"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<AdmissionDto> RevokeAdvice(int id) => _ip.RevokeDischargeAdviceAsync(id);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.Admission)]
    public Task<AdmissionDto> Cancel(int id, ReasonRequest b) => _ip.CancelAsync(id, b.Reason);

    [HttpGet("{id:int}/account"), Authorize(Policy = Policies.InpatientView)]
    public Task<IpAccountDto> Account(int id) => _ip.AccountAsync(id);

    [HttpPost("{id:int}/charges"), Authorize(Policy = Policies.IpCharges)]
    public Task<IpChargeDto> AddCharge(int id, IpChargeInput r) => _ip.AddChargeAsync(id, r);

    [HttpPost("{id:int}/charges/{chargeId:int}/cancel"), Authorize(Policy = Policies.IpCharges)]
    public Task<IpChargeDto> CancelCharge(int id, int chargeId, ReasonRequest b) => _ip.CancelChargeAsync(id, chargeId, b.Reason);

    [HttpPut("{id:int}/package"), Authorize(Policy = Policies.IpCharges)]
    public Task<AdmissionDto> SetPackage(int id, IpPackageRequest r) => _ip.SetPackageAsync(id, r);

    [HttpPost("{id:int}/final-bill"), Authorize(Policy = Policies.Billing)]
    public Task<BillDto> FinalBill(int id, FinalBillRequest r) => _ip.PrepareFinalBillAsync(id, r.DiscountReason, r.Discounts);

    [HttpPost("{id:int}/discharge"), Authorize(Policy = Policies.Admission)]
    public Task<AdmissionDto> Discharge(int id, DischargeRequest r) => _ip.DischargeAsync(id, r);
}

[ApiController, Route("api/admissions/{id:int}/discharge-summary")]
public class DischargeSummaryController : ControllerBase
{
    private readonly DischargeSummaryService _ds;
    public DischargeSummaryController(DischargeSummaryService ds) => _ds = ds;

    [HttpGet, Authorize(Policy = Policies.InpatientView)]
    public Task<DischargeSummaryDto> Get(int id) => _ds.GetAsync(id);

    [HttpPut, Authorize(Policy = Policies.DischargeAdvice)]
    public Task<DischargeSummaryDto> Save(int id, DischargeSummaryDto d) => _ds.SaveAsync(id, d);

    [HttpPost("finalize"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<DischargeSummaryDto> Finalize(int id, DischargeSummaryDto d) => _ds.FinalizeAsync(id, d);

    [HttpPost("reopen"), Authorize(Roles = Roles.Admin)]
    public Task<DischargeSummaryDto> Reopen(int id, ReasonRequest r) => _ds.ReopenAsync(id, r.Reason ?? "");
}

[ApiController, Route("api/admissions/{id:int}/nursing")]
public class NursingController : ControllerBase
{
    private readonly NursingService _ns;
    public NursingController(NursingService ns) => _ns = ns;

    [HttpGet, Authorize(Policy = Policies.InpatientView)]
    public Task<NursingChartDto> Chart(int id) => _ns.ChartAsync(id);

    [HttpPost("vitals"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<IpVitalDto> Vitals(int id, IpVitalDto v) => _ns.AddVitalsAsync(id, v);

    [HttpPost("notes"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<IpNoteDto> Note(int id, IpNoteInput n) => _ns.AddNoteAsync(id, n);

    [HttpPost("notes/{noteId:int}/strike"), Authorize(Policy = Policies.ClinicalRecord)]
    public async Task<IActionResult> Strike(int id, int noteId, ReasonRequest r) { await _ns.StrikeNoteAsync(id, noteId, r.Reason); return NoContent(); }

    [HttpPost("orders"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<MedOrderDto> Order(int id, MedOrderInput r) => _ns.OrderAsync(id, r);

    [HttpPost("orders/{orderId:int}/stop"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<MedOrderDto> Stop(int id, int orderId, ReasonRequest r) => _ns.StopOrderAsync(id, orderId, r.Reason);

    [HttpPost("orders/{orderId:int}/doses"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<DoseDto> Dose(int id, int orderId, DoseInput r) => _ns.RecordDoseAsync(id, orderId, r);
}

[ApiController, Route("api/ot")]
public class OtController : ControllerBase
{
    private readonly OtService _ot;
    public OtController(OtService ot) => _ot = ot;

    [HttpGet("theatres"), Authorize]
    public Task<List<TheatreDto>> Theatres(bool includeInactive = false) => _ot.TheatresAsync(includeInactive);

    [HttpPost("theatres"), Authorize(Policy = Policies.Masters)]
    public Task<TheatreDto> CreateTheatre(TheatreDto d) => _ot.SaveTheatreAsync(null, d);

    [HttpPut("theatres/{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<TheatreDto> UpdateTheatre(int id, TheatreDto d) => _ot.SaveTheatreAsync(id, d);

    [HttpGet("surgeries"), Authorize(Policy = Policies.InpatientView)]
    public Task<List<SurgeryDto>> List(DateOnly? date, int? admissionId) => _ot.ListAsync(date, admissionId);

    [HttpGet("surgeries/{id:int}"), Authorize(Policy = Policies.InpatientView)]
    public Task<SurgeryDto> Get(int id) => _ot.GetAsync(id);

    [HttpPost("surgeries"), Authorize(Policy = Policies.OtSchedule)]
    public Task<SurgeryDto> Schedule(ScheduleSurgeryRequest r) => _ot.ScheduleAsync(r);

    [HttpPost("surgeries/{id:int}/cancel"), Authorize(Policy = Policies.OtSchedule)]
    public Task<SurgeryDto> Cancel(int id, ReasonRequest r) => _ot.CancelAsync(id, r.Reason);

    [HttpPost("surgeries/{id:int}/start"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<SurgeryDto> Start(int id, StartSurgeryRequest r) => _ot.StartAsync(id, r);

    [HttpPost("surgeries/{id:int}/complete"), Authorize(Policy = Policies.DischargeAdvice)]
    public Task<SurgeryDto> Complete(int id, CompleteSurgeryRequest r) => _ot.CompleteAsync(id, r);
}

[ApiController, Route("api/emergency")]
public class EmergencyController : ControllerBase
{
    private readonly EmergencyService _er;
    public EmergencyController(EmergencyService er) => _er = er;

    [HttpGet, Authorize(Policy = Policies.Emergency)]
    public Task<List<ErVisitDto>> Board(bool open = true, DateOnly? date = null) => _er.BoardAsync(open, date);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.Emergency)]
    public Task<ErVisitDto> Get(int id) => _er.GetAsync(id);

    [HttpPost, Authorize(Policy = Policies.Emergency)]
    public Task<ErVisitDto> Register(ErRegisterRequest r) => _er.RegisterAsync(r);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Emergency)]
    public Task<ErVisitDto> Update(int id, ErUpdateRequest r) => _er.UpdateAsync(id, r);

    [HttpPost("{id:int}/mlc"), Authorize(Policy = Policies.Emergency)]
    public Task<ErVisitDto> Mlc(int id, ErMlcRequest r) => _er.MarkMlcAsync(id, r);

    [HttpPost("{id:int}/close"), Authorize(Policy = Policies.Emergency)]
    public Task<ErVisitDto> Close(int id, ErCloseRequest r) => _er.CloseAsync(id, r);

    [HttpGet("mlc-register"), Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Doctor}")]
    public Task<List<MlcRegisterRow>> MlcRegister(DateOnly from, DateOnly to) => _er.MlcRegisterAsync(from, to);
}
