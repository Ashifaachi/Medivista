using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/patients")]
public class PatientsController : ControllerBase
{
    private readonly PatientService _patients;
    private readonly BillingService _billing;
    public PatientsController(PatientService patients, BillingService billing) { _patients = patients; _billing = billing; }

    [HttpGet, Authorize(Policy = Policies.PatientRead)]
    public Task<PagedResult<PatientListItem>> Search(string? q, int page = 1, int pageSize = 25) => _patients.SearchAsync(q, page, pageSize);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.PatientRead)]
    public Task<PatientDto> Get(int id) => _patients.GetAsync(id);

    [HttpGet("uhid/{uhid}"), Authorize(Policy = Policies.PatientRead)]
    public Task<PatientDto> GetByUhid(string uhid) => _patients.GetByUhidAsync(uhid);

    [HttpGet("duplicates"), Authorize(Policy = Policies.FrontOffice)]
    public Task<List<PatientListItem>> Duplicates(string phone, string firstName) => _patients.FindDuplicatesAsync(phone, firstName);

    [HttpPost, Authorize(Policy = Policies.FrontOffice)]
    public async Task<ActionResult<PatientDto>> Register(PatientDto d)
    {
        var p = await _patients.RegisterAsync(d);
        return CreatedAtAction(nameof(Get), new { id = p.Id }, p);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.FrontOffice)]
    public Task<PatientDto> Update(int id, PatientDto d) => _patients.UpdateAsync(id, d);

    [HttpGet("{id:int}/visits"), Authorize(Policy = Policies.PatientRead)]
    public Task<List<OpVisitDto>> Visits(int id) => _patients.VisitHistoryAsync(id);

    [HttpGet("{id:int}/account"), Authorize(Policy = Policies.Billing)]
    public Task<PatientAccountDto> Account(int id) => _billing.GetPatientAccountAsync(id);
}

[ApiController, Route("api/appointments")]
public class AppointmentsController : ControllerBase
{
    private readonly AppointmentService _svc;
    public AppointmentsController(AppointmentService svc) => _svc = svc;

    [HttpGet, Authorize(Policy = Policies.ClinicalQueue)]
    public Task<List<AppointmentDto>> List(DateOnly date, int? doctorId, AppointmentStatus? status) => _svc.ListAsync(date, doctorId, status);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.ClinicalQueue)]
    public Task<AppointmentDto> Get(int id) => _svc.GetAsync(id);

    [HttpPost, Authorize(Policy = Policies.FrontOffice)]
    public Task<AppointmentDto> Create(CreateAppointmentRequest r) => _svc.CreateAsync(r);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.FrontOffice)]
    public Task<AppointmentDto> Cancel(int id, StatusChangeRequest r) => _svc.SetStatusAsync(id, AppointmentStatus.Cancelled, r.Reason);

    [HttpPost("{id:int}/no-show"), Authorize(Policy = Policies.FrontOffice)]
    public Task<AppointmentDto> NoShow(int id) => _svc.SetStatusAsync(id, AppointmentStatus.NoShow, null);

    [HttpPost("{id:int}/link-patient/{patientId:int}"), Authorize(Policy = Policies.FrontOffice)]
    public Task<AppointmentDto> LinkPatient(int id, int patientId) => _svc.LinkPatientAsync(id, patientId);
}

[ApiController, Route("api/op-visits")]
public class OpVisitsController : ControllerBase
{
    private readonly OpVisitService _svc;
    public OpVisitsController(OpVisitService svc) => _svc = svc;

    [HttpGet, Authorize(Policy = Policies.ClinicalQueue)]
    public Task<List<OpVisitDto>> Queue(DateOnly? date, int? doctorId, int? departmentId, VisitStatus? status) =>
        _svc.QueueAsync(date, doctorId, departmentId, status);

    [HttpGet("{id:int}"), Authorize(Policy = Policies.ClinicalQueue)]
    public Task<OpVisitDto> Get(int id) => _svc.GetAsync(id);

    [HttpGet("preview"), Authorize(Policy = Policies.FrontOffice)]
    public Task<VisitTypePreview> Preview(int patientId, int doctorId) => _svc.PreviewVisitTypeAsync(patientId, doctorId);

    [HttpPost, Authorize(Policy = Policies.FrontOffice)]
    public Task<OpVisitCreatedResponse> Create(CreateOpVisitRequest r) => _svc.CreateAsync(r);

    [HttpPut("{id:int}/vitals"), Authorize(Policy = Policies.ClinicalQueue)]
    public Task<OpVisitDto> Vitals(int id, VitalsDto v) => _svc.RecordVitalsAsync(id, v);

    [HttpPost("{id:int}/start"), Authorize(Policy = Policies.Consultation)]
    public Task<OpVisitDto> Start(int id) => _svc.StartConsultationAsync(id);

    [HttpPut("{id:int}/consultation"), Authorize(Policy = Policies.Consultation)]
    public Task<OpVisitDto> Consultation(int id, ConsultationRequest r) => _svc.SaveConsultationAsync(id, r);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.FrontOffice)]
    public Task<OpVisitDto> Cancel(int id, StatusChangeRequest r) => _svc.CancelAsync(id, r.Reason);
}
