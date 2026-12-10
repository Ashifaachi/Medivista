using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Discharge / death summary written by the doctor: draft → final (Admin can reopen with a reason).</summary>
public class DischargeSummaryService
{
    private readonly AppDbContext _db;
    private readonly EmrService _emr;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    public DischargeSummaryService(AppDbContext db, EmrService emr, AuditService audit, IClock clock, ICurrentUser user)
    {
        _db = db; _emr = emr; _audit = audit; _clock = clock; _user = user;
    }

    /// <summary>The saved summary, or a new one started from the admission (diagnosis, doctor's discharge notes).</summary>
    public async Task<DischargeSummaryDto> GetAsync(int admissionId)
    {
        var a = await _db.Admissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == admissionId) ?? throw new NotFoundException("Admission");
        var s = await _db.DischargeSummaries.AsNoTracking().Include(x => x.Medications)
            .FirstOrDefaultAsync(x => x.AdmissionId == admissionId);
        if (s == null)
            return new DischargeSummaryDto { AdmissionId = a.Id, FinalDiagnosis = a.ProvisionalDiagnosis, Advice = a.DischargeNotes };
        return ToDto(s);
    }

    public Task<DischargeSummaryDto> SaveAsync(int admissionId, DischargeSummaryDto d) => _db.InTransactionAsync(async () =>
    {
        var a = await _db.Admissions.FirstOrDefaultAsync(x => x.Id == admissionId) ?? throw new NotFoundException("Admission");
        if (a.Status == AdmissionStatus.Cancelled) throw new BusinessException("The admission was cancelled.");
        var s = await _db.DischargeSummaries.Include(x => x.Medications).FirstOrDefaultAsync(x => x.AdmissionId == admissionId);
        if (s?.IsFinal == true) throw new BusinessException("The summary is final. Admin can reopen it to correct.");
        if (s == null) _db.DischargeSummaries.Add(s = new DischargeSummary { AdmissionId = a.Id });
        Copy(d, s);
        _audit.Log(s.Id == 0 ? "Create" : "Update", "DischargeSummary", a.Id, a.IpNo);
        await _db.SaveChangesAsync();
        return await GetAsync(admissionId);
    });

    public Task<DischargeSummaryDto> FinalizeAsync(int admissionId, DischargeSummaryDto d) => _db.InTransactionAsync(async () =>
    {
        var a = await _db.Admissions.FirstOrDefaultAsync(x => x.Id == admissionId) ?? throw new NotFoundException("Admission");
        if (a.Status is not (AdmissionStatus.DischargeAdvised or AdmissionStatus.Discharged))
            throw new BusinessException("Advise discharge first; the summary is finalised at discharge.");
        await SaveAsync(admissionId, d);
        var s = await _db.DischargeSummaries.Include(x => x.Medications).FirstAsync(x => x.AdmissionId == admissionId);
        if (string.IsNullOrWhiteSpace(s.FinalDiagnosis)) throw new BusinessException("Enter the final diagnosis.");
        if (string.IsNullOrWhiteSpace(s.CourseInHospital)) throw new BusinessException("Enter the course in hospital.");
        var death = a.DischargeType == DischargeType.Death;
        if (!death && string.IsNullOrWhiteSpace(s.ConditionAtDischarge)) throw new BusinessException("Enter the condition at discharge.");
        if (death && s.Medications.Count > 0) throw new BusinessException("A death summary has no discharge medicines.");

        var drugIds = s.Medications.Where(m => m.DrugId != null).Select(m => m.DrugId!.Value).ToList();
        var generics = await _db.Drugs.Where(x => drugIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.GenericName);
        var conflicts = await _emr.AllergyConflictsAsync(a.PatientId,
            s.Medications.Select(m => ((string?)m.DrugName, m.DrugId is { } id ? generics.GetValueOrDefault(id) : null)));
        if (conflicts.Count > 0)
        {
            if (!d.AllergyOverride)
                throw new BusinessException("ALLERGY WARNING: " + string.Join("; ", conflicts) + ". Change the medicine, or confirm to keep it.");
            _audit.Log("AllergyOverride", "Patient", a.PatientId, "Discharge medicines: " + string.Join("; ", conflicts));
        }
        s.IsFinal = true;
        s.FinalizedAt = _clock.UtcNow;
        s.FinalizedBy = _user.Username;
        _audit.Log("Finalize", "DischargeSummary", a.Id, a.IpNo);
        await _db.SaveChangesAsync();
        return await GetAsync(admissionId);
    });

    public Task<DischargeSummaryDto> ReopenAsync(int admissionId, string reason) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter why the summary is reopened.");
        var s = await _db.DischargeSummaries.FirstOrDefaultAsync(x => x.AdmissionId == admissionId) ?? throw new NotFoundException("Discharge summary");
        if (!s.IsFinal) throw new BusinessException("The summary is still a draft.");
        s.IsFinal = false; s.FinalizedAt = null; s.FinalizedBy = null;
        _audit.Log("Reopen", "DischargeSummary", admissionId, reason.Trim());
        await _db.SaveChangesAsync();
        return await GetAsync(admissionId);
    });

    private static string? T(string? v, int max)
    {
        v = v?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length <= max ? v : v[..max];
    }

    private void Copy(DischargeSummaryDto d, DischargeSummary s)
    {
        s.FinalDiagnosis = T(d.FinalDiagnosis, 500);
        s.PresentingComplaints = T(d.PresentingComplaints, 2000);
        s.Findings = T(d.Findings, 4000);
        s.CourseInHospital = T(d.CourseInHospital, 8000);
        s.Procedures = T(d.Procedures, 2000);
        s.KeyInvestigations = T(d.KeyInvestigations, 4000);
        s.ConditionAtDischarge = T(d.ConditionAtDischarge, 500);
        s.Advice = T(d.Advice, 2000);
        s.FollowUpDate = d.FollowUpDate;
        s.FollowUpNote = T(d.FollowUpNote, 300);
        if (d.FollowUpDate is { } f && f < _clock.Today) throw new BusinessException("The follow-up date is in the past.");
        s.Medications.Clear();
        var n = 0;
        foreach (var m in d.Medications.Where(m => !string.IsNullOrWhiteSpace(m.DrugName)))
            s.Medications.Add(new DischargeMedication
            {
                DrugId = m.DrugId, DrugName = T(m.DrugName, 160)!, Dose = T(m.Dose, 60), Frequency = T(m.Frequency, 40),
                Duration = T(m.Duration, 40), Route = T(m.Route, 30), Instructions = T(m.Instructions, 200), SortOrder = ++n
            });
    }

    private DischargeSummaryDto ToDto(DischargeSummary s) => new()
    {
        AdmissionId = s.AdmissionId, Exists = true, FinalDiagnosis = s.FinalDiagnosis, PresentingComplaints = s.PresentingComplaints,
        Findings = s.Findings, CourseInHospital = s.CourseInHospital, Procedures = s.Procedures, KeyInvestigations = s.KeyInvestigations,
        ConditionAtDischarge = s.ConditionAtDischarge, Advice = s.Advice, FollowUpDate = s.FollowUpDate, FollowUpNote = s.FollowUpNote,
        Medications = s.Medications.OrderBy(m => m.SortOrder).Select(m => new PrescriptionItemDto
        {
            DrugId = m.DrugId, DrugName = m.DrugName, Dose = m.Dose, Frequency = m.Frequency, Duration = m.Duration, Route = m.Route, Instructions = m.Instructions
        }).ToList(),
        IsFinal = s.IsFinal, PreparedBy = s.UpdatedBy ?? s.CreatedBy, UpdatedAt = _clock.ToLocal(s.UpdatedAt ?? s.CreatedAt),
        FinalizedBy = s.FinalizedBy, FinalizedAt = s.FinalizedAt == null ? null : _clock.ToLocal(s.FinalizedAt.Value)
    };
}
