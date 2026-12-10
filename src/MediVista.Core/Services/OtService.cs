using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Operation theatre: schedule (no clashes), safe-surgery start, operative notes, implants, and charges to the IP account.</summary>
public class OtService
{
    /// <summary>Service codes for anaesthesia charges by type.</summary>
    public static string AnaesthesiaCode(AnaesthesiaType t) => t switch
    {
        AnaesthesiaType.General => "ANAES-GA",
        AnaesthesiaType.Spinal or AnaesthesiaType.Epidural or AnaesthesiaType.RegionalBlock => "ANAES-RA",
        _ => "ANAES-LA"
    };

    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly BillingService _billing;
    private readonly AuditService _audit;
    private readonly IClock _clock;

    public OtService(AppDbContext db, NumberingService numbers, BillingService billing, AuditService audit, IClock clock)
    {
        _db = db; _numbers = numbers; _billing = billing; _audit = audit; _clock = clock;
    }

    // ================================================================ theatres

    public async Task<List<TheatreDto>> TheatresAsync(bool includeInactive) =>
        await _db.OperationTheatres.AsNoTracking().Where(t => includeInactive || t.IsActive).OrderBy(t => t.Code)
            .Select(t => new TheatreDto { Id = t.Id, Code = t.Code, Name = t.Name, HourlyRate = t.HourlyRate, IsActive = t.IsActive }).ToListAsync();

    public async Task<TheatreDto> SaveTheatreAsync(int? id, TheatreDto d)
    {
        var code = d.Code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code) || string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Enter the code and name.");
        if (d.HourlyRate < 0) throw new BusinessException("Rate cannot be negative.");
        if (await _db.OperationTheatres.AnyAsync(t => t.Code == code && t.Id != (id ?? 0))) throw new BusinessException($"Code {code} is already used.");
        var t = id is { } tid ? await _db.OperationTheatres.FindAsync(tid) ?? throw new NotFoundException("Theatre") : _db.OperationTheatres.Add(new OperationTheatre()).Entity;
        t.Code = code; t.Name = d.Name.Trim(); t.HourlyRate = d.HourlyRate; t.IsActive = d.IsActive;
        await _db.SaveChangesAsync();
        return new TheatreDto { Id = t.Id, Code = t.Code, Name = t.Name, HourlyRate = t.HourlyRate, IsActive = t.IsActive };
    }

    // ================================================================ list

    private IQueryable<Surgery> Q() => _db.Surgeries.AsNoTracking().Include(s => s.Admission).ThenInclude(a => a.Patient)
        .Include(s => s.Admission).ThenInclude(a => a.Bed).ThenInclude(b => b.Ward)
        .Include(s => s.Theatre).Include(s => s.Surgeon).Include(s => s.Anaesthetist).Include(s => s.Implants);

    public async Task<List<SurgeryDto>> ListAsync(DateOnly? date, int? admissionId)
    {
        var q = Q();
        if (admissionId is { } aid) q = q.Where(s => s.AdmissionId == aid);
        else
        {
            var d = date ?? _clock.Today;
            var f = _clock.ToUtc(d.ToDateTime(TimeOnly.MinValue));
            q = q.Where(s => s.ScheduledAt >= f && s.ScheduledAt < f.AddDays(1));
        }
        return (await q.OrderBy(s => s.ScheduledAt).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<SurgeryDto> GetAsync(int id) => ToDto(await Q().FirstOrDefaultAsync(s => s.Id == id) ?? throw new NotFoundException("Surgery"));

    // ================================================================ schedule

    private async Task CheckClashAsync(int theatreId, int surgeonId, DateTime from, int minutes, int exceptId)
    {
        var to = from.AddMinutes(minutes);
        var others = await _db.Surgeries.Include(s => s.Theatre).Include(s => s.Surgeon)
            .Where(s => s.Id != exceptId && (s.Status == SurgeryStatus.Scheduled || s.Status == SurgeryStatus.InProgress)
                        && (s.TheatreId == theatreId || s.SurgeonId == surgeonId)
                        && s.ScheduledAt < to && s.ScheduledAt > from.AddHours(-24))
            .ToListAsync();
        var clash = others.FirstOrDefault(s => s.ScheduledAt.AddMinutes(s.ExpectedMinutes) > from);
        if (clash != null)
            throw new BusinessException(clash.TheatreId == theatreId
                ? $"{clash.Theatre.Name} is booked {_clock.ToLocal(clash.ScheduledAt):hh:mm tt}–{_clock.ToLocal(clash.ScheduledAt.AddMinutes(clash.ExpectedMinutes)):hh:mm tt} ({clash.SurgeryNo})."
                : $"Dr. {clash.Surgeon.FullName} is operating {_clock.ToLocal(clash.ScheduledAt):hh:mm tt}–{_clock.ToLocal(clash.ScheduledAt.AddMinutes(clash.ExpectedMinutes)):hh:mm tt} ({clash.SurgeryNo}).");
    }

    public Task<SurgeryDto> ScheduleAsync(ScheduleSurgeryRequest r) => _db.InTransactionAsync(async () =>
    {
        var a = await _db.Admissions.FirstOrDefaultAsync(x => x.Id == r.AdmissionId) ?? throw new NotFoundException("Admission");
        if (a.Status != AdmissionStatus.Admitted) throw new BusinessException($"Admission {a.IpNo} is not active for surgery.");
        var ot = await _db.OperationTheatres.FindAsync(r.TheatreId) ?? throw new NotFoundException("Theatre");
        if (!ot.IsActive) throw new BusinessException($"{ot.Name} is closed.");
        if (!await _db.Doctors.AnyAsync(d => d.Id == r.SurgeonId && d.IsActive)) throw new BusinessException("Choose the surgeon.");
        if (r.AnaesthetistId is { } an && !await _db.Doctors.AnyAsync(d => d.Id == an && d.IsActive)) throw new NotFoundException("Anaesthetist");
        if (r.AnaesthesiaType != AnaesthesiaType.Local && r.AnaesthetistId == null)
            throw new BusinessException("Choose the anaesthetist (needed for all but local anaesthesia).");
        ServiceItem? svc = null;
        if (r.ProcedureServiceId is { } sid)
        {
            svc = await _db.ServiceItems.FindAsync(sid) ?? throw new NotFoundException("Procedure");
            if (svc.Category != ServiceCategory.Procedure || !svc.IsActive) throw new BusinessException($"'{svc.Name}' is not an active procedure.");
        }
        var name = string.IsNullOrWhiteSpace(r.ProcedureName) ? svc?.Name : r.ProcedureName.Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Enter the procedure.");
        if (r.ExpectedMinutes is < 10 or > 720) throw new BusinessException("Expected duration must be 10 minutes to 12 hours.");
        var at = _clock.ToUtc(r.ScheduledAt);
        if (at < _clock.UtcNow.AddHours(-1)) throw new BusinessException("The time is in the past.");
        if (at < a.AdmittedAt) throw new BusinessException("The surgery is before the admission.");
        await CheckClashAsync(ot.Id, r.SurgeonId, at, r.ExpectedMinutes, 0);
        var yy = _clock.Today.ToString("yy");
        var s = new Surgery
        {
            SurgeryNo = $"OT{yy}{await _numbers.NextAsync($"OT-{yy}"):D5}", AdmissionId = a.Id, TheatreId = ot.Id, ProcedureServiceId = svc?.Id,
            ProcedureName = name.Length > 200 ? name[..200] : name, SurgeonId = r.SurgeonId, AnaesthetistId = r.AnaesthetistId,
            AssistantName = string.IsNullOrWhiteSpace(r.AssistantName) ? null : r.AssistantName.Trim(), AnaesthesiaType = r.AnaesthesiaType,
            ScheduledAt = at, ExpectedMinutes = r.ExpectedMinutes, Status = SurgeryStatus.Scheduled,
            PreOpDiagnosis = string.IsNullOrWhiteSpace(r.PreOpDiagnosis) ? a.ProvisionalDiagnosis : r.PreOpDiagnosis.Trim()
        };
        _db.Surgeries.Add(s);
        await _db.SaveChangesAsync();
        _audit.Log("Schedule", "Surgery", s.Id, $"{s.SurgeryNo} {a.IpNo} {s.ProcedureName}");
        await _db.SaveChangesAsync();
        return await GetAsync(s.Id);
    });

    public async Task<SurgeryDto> CancelAsync(int id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter why the surgery is cancelled.");
        var s = await _db.Surgeries.FindAsync(id) ?? throw new NotFoundException("Surgery");
        if (s.Status != SurgeryStatus.Scheduled) throw new BusinessException("Only a scheduled surgery can be cancelled.");
        s.Status = SurgeryStatus.Cancelled; s.CancelReason = reason.Trim();
        _audit.Log("Cancel", "Surgery", s.Id, $"{s.SurgeryNo}: {reason.Trim()}");
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    // ================================================================ conduct

    public Task<SurgeryDto> StartAsync(int id, StartSurgeryRequest r) => _db.InTransactionAsync(async () =>
    {
        var s = await _db.Surgeries.Include(x => x.Admission).Include(x => x.Theatre).FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Surgery");
        if (s.Status != SurgeryStatus.Scheduled) throw new BusinessException($"The surgery is {s.Status.ToString().ToLowerInvariant()}.");
        if (s.Admission.Status != AdmissionStatus.Admitted) throw new BusinessException($"Admission {s.Admission.IpNo} is not active.");
        if (!r.ConsentTaken) throw new BusinessException("Take the signed consent for surgery and anaesthesia first.");
        if (!r.ChecklistDone) throw new BusinessException("Complete the safe-surgery sign-in checklist first.");
        var busy = await _db.Surgeries.Where(x => x.TheatreId == s.TheatreId && x.Status == SurgeryStatus.InProgress && x.Id != s.Id)
            .Select(x => x.SurgeryNo).FirstOrDefaultAsync();
        if (busy != null) throw new BusinessException($"{s.Theatre.Name} is in use ({busy}). Complete that surgery first.");
        s.ConsentTaken = true; s.ChecklistDone = true; s.Status = SurgeryStatus.InProgress; s.StartedAt = _clock.UtcNow;
        _audit.Log("Start", "Surgery", s.Id, s.SurgeryNo);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    });

    /// <summary>Surgery over: notes saved, and surgery, anaesthesia, OT time and implants go on the IP account.</summary>
    public Task<SurgeryDto> CompleteAsync(int id, CompleteSurgeryRequest r) => _db.InTransactionAsync(async () =>
    {
        var s = await _db.Surgeries.Include(x => x.Admission).ThenInclude(a => a.Patient).Include(x => x.Theatre).Include(x => x.ProcedureService)
                    .Include(x => x.Implants).FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Surgery");
        if (s.Status != SurgeryStatus.InProgress) throw new BusinessException("Start the surgery first.");
        if (string.IsNullOrWhiteSpace(r.OperativeNotes)) throw new BusinessException("Write the operative notes.");
        var a = s.Admission;
        if (a.FinalBillId is { } bid && await _db.Bills.AnyAsync(b => b.Id == bid && b.Status != BillStatus.Cancelled))
            throw new BusinessException("The final bill is already made. Cancel it before adding surgery charges.");
        foreach (var i in r.Implants)
        {
            if (string.IsNullOrWhiteSpace(i.Name)) throw new BusinessException("Enter the implant name.");
            if (i.Quantity <= 0 || i.Rate < 0) throw new BusinessException($"Check the quantity and rate of '{i.Name}'.");
            if (string.IsNullOrWhiteSpace(i.SerialNo)) throw new BusinessException($"Enter the serial / lot number of '{i.Name}' (needed for implant tracking).");
        }
        static string? T(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().Length <= max ? v.Trim() : v.Trim()[..max];
        var now = _clock.UtcNow;
        s.EndedAt = now; s.Status = SurgeryStatus.Completed;
        s.OperativeNotes = T(r.OperativeNotes, 8000); s.AnaesthesiaNotes = T(r.AnaesthesiaNotes, 2000); s.Complications = T(r.Complications, 1000);
        foreach (var i in r.Implants)
            s.Implants.Add(new SurgeryImplant { Name = T(i.Name, 160)!, Manufacturer = T(i.Manufacturer, 100), SerialNo = T(i.SerialNo, 80), Quantity = i.Quantity, Rate = i.Rate });

        // charges
        void Charge(string desc, ServiceCategory cat, decimal qty, decimal rate, int? serviceId = null, int? doctorId = null, decimal tax = 0) =>
            _db.IpCharges.Add(new IpCharge
            {
                AdmissionId = a.Id, ChargedAt = now, ServiceItemId = serviceId, Description = desc.Length > 200 ? desc[..200] : desc, Category = cat,
                Quantity = qty, Rate = rate, TaxPercent = tax, DoctorId = doctorId
            });
        if (s.ProcedureService is { } ps)
            Charge($"Surgery — {s.ProcedureName}", ServiceCategory.Procedure, 1, await _billing.ResolveRateAsync(ps, a.Patient.PatientCategoryId), ps.Id, s.SurgeonId, ps.TaxPercent);
        var anaes = await _db.ServiceItems.Include(x => x.Tariffs).FirstOrDefaultAsync(x => x.Code == AnaesthesiaCode(s.AnaesthesiaType) && x.IsActive);
        if (anaes != null)
            Charge($"{anaes.Name}", anaes.Category, 1, await _billing.ResolveRateAsync(anaes, a.Patient.PatientCategoryId), anaes.Id, s.AnaesthetistId, anaes.TaxPercent);
        var hours = Math.Max(1, (int)Math.Ceiling((now - s.StartedAt!.Value).TotalMinutes / 60.0));
        if (s.Theatre.HourlyRate > 0) Charge($"OT charges — {s.Theatre.Name}", ServiceCategory.Procedure, hours, s.Theatre.HourlyRate);
        foreach (var i in s.Implants)
            Charge($"{InpatientService.ImplantPrefix} {i.Name} (S/N {i.SerialNo})", ServiceCategory.Procedure, i.Quantity, i.Rate);
        _audit.Log("Complete", "Surgery", s.Id, $"{s.SurgeryNo} {hours} h, {s.Implants.Count} implants");
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    });

    private SurgeryDto ToDto(Surgery s) => new()
    {
        Id = s.Id, SurgeryNo = s.SurgeryNo, AdmissionId = s.AdmissionId, IpNo = s.Admission.IpNo, PatientName = s.Admission.Patient.FullName,
        Uhid = s.Admission.Patient.Uhid, BedText = $"{s.Admission.Bed?.Ward?.Name} · Bed {s.Admission.Bed?.BedNo}", TheatreId = s.TheatreId, TheatreName = s.Theatre.Name,
        ProcedureServiceId = s.ProcedureServiceId, ProcedureName = s.ProcedureName, SurgeonId = s.SurgeonId, SurgeonName = s.Surgeon.FullName,
        AnaesthetistId = s.AnaesthetistId, AnaesthetistName = s.Anaesthetist?.FullName, AssistantName = s.AssistantName, AnaesthesiaType = s.AnaesthesiaType,
        ScheduledAt = _clock.ToLocal(s.ScheduledAt), ExpectedMinutes = s.ExpectedMinutes, Status = s.Status, PreOpDiagnosis = s.PreOpDiagnosis,
        ConsentTaken = s.ConsentTaken, ChecklistDone = s.ChecklistDone,
        StartedAt = s.StartedAt == null ? null : _clock.ToLocal(s.StartedAt.Value), EndedAt = s.EndedAt == null ? null : _clock.ToLocal(s.EndedAt.Value),
        OperativeNotes = s.OperativeNotes, AnaesthesiaNotes = s.AnaesthesiaNotes, Complications = s.Complications, CancelReason = s.CancelReason,
        Implants = s.Implants.Select(i => new ImplantDto { Name = i.Name, Manufacturer = i.Manufacturer, SerialNo = i.SerialNo, Quantity = i.Quantity, Rate = i.Rate }).ToList()
    };
}
