using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/patients/{patientId:int}")]
public class EmrController : ControllerBase
{
    private readonly EmrService _emr;
    public EmrController(EmrService emr) => _emr = emr;

    /// <summary>Allergies, problem list and the last completed visits with their prescriptions.</summary>
    [HttpGet("emr"), Authorize(Policy = Policies.PatientRead)]
    public Task<PatientEmrDto> Summary(int patientId, int? excludeVisitId) => _emr.GetSummaryAsync(patientId, excludeVisitId);

    [HttpPost("allergies"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<AllergyDto> AddAllergy(int patientId, AllergyDto d) => _emr.SaveAllergyAsync(patientId, null, d);

    [HttpPut("allergies/{id:int}"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<AllergyDto> UpdateAllergy(int patientId, int id, AllergyDto d) => _emr.SaveAllergyAsync(patientId, id, d);

    [HttpPost("problems"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<ProblemDto> AddProblem(int patientId, ProblemDto d) => _emr.SaveProblemAsync(patientId, null, d);

    [HttpPut("problems/{id:int}"), Authorize(Policy = Policies.ClinicalRecord)]
    public Task<ProblemDto> UpdateProblem(int patientId, int id, ProblemDto d) => _emr.SaveProblemAsync(patientId, id, d);
}

[ApiController, Route("api/drugs"), Authorize]
public class DrugsController : ControllerBase
{
    private readonly EmrService _emr;
    public DrugsController(EmrService emr) => _emr = emr;

    [HttpGet]
    public Task<List<DrugDto>> List(string? q, bool includeInactive = false, int take = 50) => _emr.ListDrugsAsync(q, includeInactive, take);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public Task<DrugDto> Create(DrugDto d) => _emr.SaveDrugAsync(null, d);

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public Task<DrugDto> Update(int id, DrugDto d) => _emr.SaveDrugAsync(id, d);
}

[ApiController, Route("api/prescription-templates"), Authorize(Policy = Policies.Consultation)]
public class PrescriptionTemplatesController : ControllerBase
{
    private readonly EmrService _emr;
    public PrescriptionTemplatesController(EmrService emr) => _emr = emr;

    [HttpGet]
    public Task<List<PrescriptionTemplateDto>> List() => _emr.ListTemplatesAsync();

    [HttpPost]
    public Task<PrescriptionTemplateDto> Create(PrescriptionTemplateDto d) => _emr.SaveTemplateAsync(null, d);

    [HttpPut("{id:int}")]
    public Task<PrescriptionTemplateDto> Update(int id, PrescriptionTemplateDto d) => _emr.SaveTemplateAsync(id, d);
}
