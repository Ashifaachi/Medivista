using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Casualty: quick registration, triage board, medico-legal cases (auto MLC number, police intimation), disposition.</summary>
public class EmergencyService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly PatientService _patients;
    private readonly AuditService _audit;
    private readonly IClock _clock;

    public EmergencyService(AppDbContext db, NumberingService numbers, PatientService patients, AuditService audit, IClock clock)
    {
        _db = db; _numbers = numbers; _patients = patients; _audit = audit; _clock = clock;
    }

    private static string? T(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().Length <= max ? v.Trim() : v.Trim()[..max];

    private async Task<string> NextMlcNoAsync()
    {
        var yy = _clock.Today.ToString("yy");
        return $"MLC/{yy}/{await _numbers.NextAsync($"MLC-{yy}"):D5}";
    }

    public Task<ErVisitDto> RegisterAsync(ErRegisterRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.ChiefComplaint)) throw new BusinessException("Enter the complaint / reason for coming.");
        if (r.IsMlc && (string.IsNullOrWhiteSpace(r.BroughtBy) || string.IsNullOrWhiteSpace(r.PoliceStation)))
            throw new BusinessException("A medico-legal case needs who brought the patient and the police station.");
        int patientId;
        if (r.PatientId is { } pid)
        {
            if (!await _db.Patients.AnyAsync(p => p.Id == pid)) throw new NotFoundException("Patient");
            if (await _db.EmergencyVisits.AnyAsync(v => v.PatientId == pid && v.Status != ErStatus.Closed))
                throw new BusinessException("The patient is already in casualty.");
            patientId = pid;
        }
        else
        {
            // quick registration: unknown / unconscious patients get a placeholder name and the bringer's phone
            if (r.QuickAge == null) throw new BusinessException("Enter the approximate age.");
            var phone = r.BroughtByPhone?.Trim();
            if (string.IsNullOrEmpty(phone)) throw new BusinessException("Enter the phone number of the person who brought the patient.");
            var name = string.IsNullOrWhiteSpace(r.QuickName) ? $"Unknown {(r.QuickGender == Gender.Female ? "female" : "male")}" : r.QuickName.Trim();
            var p = await _patients.RegisterAsync(new PatientDto
            {
                FirstName = name, Gender = r.QuickGender, AgeYears = r.QuickAge, Phone = phone, PatientCategoryId = 1,
                Address = r.IsMlc ? "Brought to casualty — details pending" : null
            });
            patientId = p.Id;
        }
        var yy = _clock.Today.ToString("yy");
        var v = new EmergencyVisit
        {
            CasualtyNo = $"ER{yy}{await _numbers.NextAsync($"ER-{yy}"):D6}", PatientId = patientId, ArrivedAt = _clock.UtcNow, ArrivalMode = r.ArrivalMode,
            Triage = r.Triage, ChiefComplaint = T(r.ChiefComplaint, 500)!, Pulse = r.Pulse, BpSystolic = r.BpSystolic, BpDiastolic = r.BpDiastolic,
            SpO2 = r.SpO2, RespiratoryRate = r.RespiratoryRate, Gcs = r.Gcs, BroughtBy = T(r.BroughtBy, 120), BroughtByPhone = T(r.BroughtByPhone, 20),
            IsMlc = r.IsMlc, PoliceStation = T(r.PoliceStation, 120), InjuryDetails = T(r.InjuryDetails, 300), Status = ErStatus.Waiting
        };
        if (r.Gcs is < 3 or > 15) throw new BusinessException("GCS is 3 to 15.");
        if (r.Triage == TriageLevel.Black) { v.Status = ErStatus.Closed; v.Disposition = ErDisposition.Death; v.ClosedAt = v.ArrivedAt; v.DispositionNote = "Brought dead"; v.IsMlc = true; }
        if (v.IsMlc) v.MlcNo = await NextMlcNoAsync();
        _db.EmergencyVisits.Add(v);
        await _db.SaveChangesAsync();
        _audit.Log("Register", "EmergencyVisit", v.Id, $"{v.CasualtyNo} {v.Triage}" + (v.IsMlc ? $" {v.MlcNo}" : ""));
        await _db.SaveChangesAsync();
        return await GetAsync(v.Id);
    });

    /// <summary>Doctor sees the patient / re-triage / notes / police informed.</summary>
    public async Task<ErVisitDto> UpdateAsync(int id, ErUpdateRequest r)
    {
        var v = await _db.EmergencyVisits.FindAsync(id) ?? throw new NotFoundException("Casualty visit");
        if (v.Status == ErStatus.Closed) throw new BusinessException("The casualty visit is closed.");
        if (r.DoctorId is { } did)
        {
            if (!await _db.Doctors.AnyAsync(d => d.Id == did)) throw new NotFoundException("Doctor");
            if (v.DoctorId == null) { v.SeenAt = _clock.UtcNow; v.Status = ErStatus.InTreatment; }
            v.DoctorId = did;
        }
        if (r.Triage == TriageLevel.Black) throw new BusinessException("For a death, close the visit with the outcome Death.");
        if (r.Triage != v.Triage) _audit.Log("Retriage", "EmergencyVisit", v.Id, $"{v.Triage} → {r.Triage}");
        v.Triage = r.Triage;
        v.Notes = T(r.Notes, 4000);
        if (r.PoliceInformed && v.PoliceInformedAt == null)
        {
            if (!v.IsMlc) throw new BusinessException("Mark the case as MLC first.");
            v.PoliceInformedAt = _clock.UtcNow;
        }
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>A case found to be medico-legal after registration gets its MLC number now.</summary>
    public Task<ErVisitDto> MarkMlcAsync(int id, ErMlcRequest r) => _db.InTransactionAsync(async () =>
    {
        var v = await _db.EmergencyVisits.FindAsync(id) ?? throw new NotFoundException("Casualty visit");
        if (v.IsMlc) throw new BusinessException($"Already MLC {v.MlcNo}.");
        if (string.IsNullOrWhiteSpace(r.PoliceStation)) throw new BusinessException("Enter the police station.");
        v.IsMlc = true; v.MlcNo = await NextMlcNoAsync(); v.PoliceStation = T(r.PoliceStation, 120); v.InjuryDetails = T(r.InjuryDetails, 300) ?? v.InjuryDetails;
        _audit.Log("MarkMlc", "EmergencyVisit", v.Id, v.MlcNo);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    });

    public Task<ErVisitDto> CloseAsync(int id, ErCloseRequest r) => _db.InTransactionAsync(async () =>
    {
        var v = await _db.EmergencyVisits.FindAsync(id) ?? throw new NotFoundException("Casualty visit");
        if (v.Status == ErStatus.Closed) throw new BusinessException("The casualty visit is already closed.");
        if (r.Disposition == ErDisposition.None) throw new BusinessException("Choose the outcome.");
        if (v.DoctorId == null && r.Disposition is not (ErDisposition.LAMA or ErDisposition.Absconded))
            throw new BusinessException("A doctor must see the patient before the visit is closed.");
        if (r.Disposition is ErDisposition.Death or ErDisposition.LAMA or ErDisposition.Absconded or ErDisposition.Referred
            && string.IsNullOrWhiteSpace(r.Note))
            throw new BusinessException($"Write a note for {r.Disposition} (time, cause / reason, where referred).");
        if (r.Disposition == ErDisposition.Admitted)
        {
            var aid = r.AdmissionId ?? await _db.Admissions.Where(a => a.PatientId == v.PatientId && (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised))
                .Select(a => (int?)a.Id).FirstOrDefaultAsync() ?? throw new BusinessException("Admit the patient first (In-Patients → Admit), then close the casualty visit.");
            var adm = await _db.Admissions.FirstOrDefaultAsync(a => a.Id == aid && a.PatientId == v.PatientId) ?? throw new BusinessException("The admission is not for this patient.");
            v.AdmissionId = adm.Id;
            if (v.IsMlc && !adm.IsMlc) { adm.IsMlc = true; adm.MlcNo = v.MlcNo; }   // the MLC follows the patient to the ward
        }
        v.Status = ErStatus.Closed; v.Disposition = r.Disposition; v.ClosedAt = _clock.UtcNow; v.DispositionNote = T(r.Note, 300);
        _audit.Log("Close", "EmergencyVisit", v.Id, $"{v.CasualtyNo} {r.Disposition}");
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    });

    // ================================================================ lists

    private IQueryable<EmergencyVisit> Q() => _db.EmergencyVisits.AsNoTracking().Include(v => v.Patient).Include(v => v.Doctor);

    public async Task<ErVisitDto> GetAsync(int id) => ToDto(await Q().FirstOrDefaultAsync(v => v.Id == id) ?? throw new NotFoundException("Casualty visit"));

    /// <summary>The casualty board: open cases by triage then arrival; or the day's closed cases.</summary>
    public async Task<List<ErVisitDto>> BoardAsync(bool open, DateOnly? date)
    {
        var q = Q();
        if (open) q = q.Where(v => v.Status != ErStatus.Closed);
        else
        {
            var f = _clock.ToUtc((date ?? _clock.Today).ToDateTime(TimeOnly.MinValue));
            q = q.Where(v => v.ArrivedAt >= f && v.ArrivedAt < f.AddDays(1));
        }
        return (await q.OrderBy(v => v.Status == ErStatus.Closed).ThenBy(v => v.Triage).ThenBy(v => v.ArrivedAt).ToListAsync()).Select(ToDto).ToList();
    }

    /// <summary>MLC register: casualty MLCs and MLC admissions (not already counted from casualty).</summary>
    public async Task<List<MlcRegisterRow>> MlcRegisterAsync(DateOnly from, DateOnly to)
    {
        var f = _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var t = _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var today = _clock.Today;
        var er = await Q().Where(v => v.IsMlc && v.ArrivedAt >= f && v.ArrivedAt < t).ToListAsync();
        var fromEr = er.Where(v => v.AdmissionId != null).Select(v => v.AdmissionId!.Value).ToHashSet();
        var ip = await _db.Admissions.AsNoTracking().Include(a => a.Patient)
            .Where(a => a.IsMlc && a.AdmittedAt >= f && a.AdmittedAt < t && a.Status != AdmissionStatus.Cancelled).ToListAsync();
        var rows = er.Select(v => new MlcRegisterRow
        {
            MlcNo = v.MlcNo ?? "", At = _clock.ToLocal(v.ArrivedAt), Source = "Casualty", RefNo = v.CasualtyNo, PatientName = v.Patient.FullName, Uhid = v.Patient.Uhid,
            AgeSex = $"{Mapping.AgeText(v.Patient.DateOfBirth, today)} / {v.Patient.Gender}", Address = string.Join(", ", new[] { v.Patient.Address, v.Patient.City }.Where(x => !string.IsNullOrEmpty(x))),
            BroughtBy = v.BroughtBy, PoliceStation = v.PoliceStation, Details = $"{v.ChiefComplaint}{(v.InjuryDetails is { } inj ? " — " + inj : "")}",
            PoliceInformedAt = v.PoliceInformedAt == null ? null : _clock.ToLocal(v.PoliceInformedAt.Value),
            Outcome = v.Status == ErStatus.Closed ? $"{v.Disposition}{(v.DispositionNote is { } n ? ": " + n : "")}" : "In casualty"
        }).ToList();
        rows.AddRange(ip.Where(a => !fromEr.Contains(a.Id)).Select(a => new MlcRegisterRow
        {
            MlcNo = a.MlcNo ?? "", At = _clock.ToLocal(a.AdmittedAt), Source = "Admission", RefNo = a.IpNo, PatientName = a.Patient.FullName, Uhid = a.Patient.Uhid,
            AgeSex = $"{Mapping.AgeText(a.Patient.DateOfBirth, today)} / {a.Patient.Gender}", Address = string.Join(", ", new[] { a.Patient.Address, a.Patient.City }.Where(x => !string.IsNullOrEmpty(x))),
            BroughtBy = a.AttendantName, Details = a.ProvisionalDiagnosis, Outcome = a.Status.ToString()
        }));
        return rows.OrderBy(r => r.At).ToList();
    }

    private ErVisitDto ToDto(EmergencyVisit v) => new()
    {
        Id = v.Id, CasualtyNo = v.CasualtyNo, PatientId = v.PatientId, PatientName = v.Patient.FullName, Uhid = v.Patient.Uhid,
        AgeSex = $"{Mapping.AgeText(v.Patient.DateOfBirth, _clock.Today)} / {v.Patient.Gender}", ArrivedAt = _clock.ToLocal(v.ArrivedAt),
        ArrivalMode = v.ArrivalMode, Triage = v.Triage, ChiefComplaint = v.ChiefComplaint,
        VitalsText = string.Join("  ", new[]
        {
            v.Pulse is { } p ? $"P {p}" : null, v.BpSystolic is { } s ? $"BP {s}/{v.BpDiastolic}" : null, v.SpO2 is { } o ? $"SpO2 {o}%" : null,
            v.RespiratoryRate is { } rr ? $"RR {rr}" : null, v.Gcs is { } g ? $"GCS {g}" : null
        }.Where(x => x != null)),
        BroughtBy = v.BroughtBy, BroughtByPhone = v.BroughtByPhone, IsMlc = v.IsMlc, MlcNo = v.MlcNo, PoliceStation = v.PoliceStation,
        InjuryDetails = v.InjuryDetails, PoliceInformedAt = v.PoliceInformedAt == null ? null : _clock.ToLocal(v.PoliceInformedAt.Value),
        DoctorId = v.DoctorId, DoctorName = v.Doctor?.FullName, SeenAt = v.SeenAt == null ? null : _clock.ToLocal(v.SeenAt.Value), Notes = v.Notes,
        Status = v.Status, Disposition = v.Disposition, ClosedAt = v.ClosedAt == null ? null : _clock.ToLocal(v.ClosedAt.Value),
        DispositionNote = v.DispositionNote, AdmissionId = v.AdmissionId,
        WaitingMinutes = (int)((v.ClosedAt ?? _clock.UtcNow) - v.ArrivedAt).TotalMinutes
    };
}
