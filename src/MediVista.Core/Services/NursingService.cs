using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Nursing station: vitals chart, notes, the doctor's drug chart and the nurse's record of doses (MAR).</summary>
public class NursingService
{
    /// <summary>A second "given" for the same order within this many minutes is refused (double-dose guard).</summary>
    public const int RepeatDoseMinutes = 15;
    /// <summary>The author may strike out a note within this many hours.</summary>
    public const int StrikeHours = 24;

    private readonly AppDbContext _db;
    private readonly EmrService _emr;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    public NursingService(AppDbContext db, EmrService emr, AuditService audit, IClock clock, ICurrentUser user)
    {
        _db = db; _emr = emr; _audit = audit; _clock = clock; _user = user;
    }

    private async Task<Admission> OpenAsync(int admissionId)
    {
        var a = await _db.Admissions.FirstOrDefaultAsync(x => x.Id == admissionId) ?? throw new NotFoundException("Admission");
        if (a.Status is not (AdmissionStatus.Admitted or AdmissionStatus.DischargeAdvised))
            throw new BusinessException($"Admission {a.IpNo} is {a.Status.ToString().ToLowerInvariant()}; the chart is closed.");
        return a;
    }

    private async Task<string> MyNameAsync() =>
        await _db.Users.Where(u => u.Username == _user.Username).Select(u => u.FullName).FirstOrDefaultAsync() ?? _user.Username ?? "";

    /// <summary>Time charted: now, or an earlier time in this admission (late entry), never in the future.</summary>
    private DateTime ChartTime(DateTime? local, Admission a)
    {
        if (local == null) return _clock.UtcNow;
        var utc = _clock.ToUtc(local.Value);
        if (utc > _clock.UtcNow.AddMinutes(5)) throw new BusinessException("The time is in the future.");
        if (utc < a.AdmittedAt.AddMinutes(-5)) throw new BusinessException("The time is before the admission.");
        return utc;
    }

    // ================================================================ chart

    public async Task<NursingChartDto> ChartAsync(int admissionId)
    {
        var a = await _db.Admissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == admissionId) ?? throw new NotFoundException("Admission");
        var vitals = await _db.IpVitals.AsNoTracking().Where(v => v.AdmissionId == a.Id).OrderByDescending(v => v.RecordedAt).Take(200).ToListAsync();
        var notes = await _db.IpNotes.AsNoTracking().Where(n => n.AdmissionId == a.Id).OrderByDescending(n => n.NotedAt).Take(300).ToListAsync();
        var orders = await _db.IpMedicationOrders.AsNoTracking().Where(o => o.AdmissionId == a.Id).OrderBy(o => o.Status).ThenBy(o => o.StartAt).ToListAsync();
        var doses = await _db.IpMedicationDoses.AsNoTracking().Where(d => d.AdmissionId == a.Id).OrderByDescending(d => d.GivenAt).ToListAsync();
        var users = vitals.Select(v => v.CreatedBy).Concat(notes.Select(n => n.CreatedBy)).Distinct().ToList();
        var names = await _db.Users.AsNoTracking().Where(u => users.Contains(u.Username)).ToDictionaryAsync(u => u.Username, u => u.FullName);
        var dayStart = _clock.ToUtc(_clock.Today.ToDateTime(new TimeOnly(8, 0)));
        if (dayStart > _clock.UtcNow) dayStart = dayStart.AddDays(-1);   // the 24-hour chart runs 8 AM to 8 AM
        var todayStart = _clock.ToUtc(_clock.Today.ToDateTime(TimeOnly.MinValue));
        var orderText = orders.ToDictionary(o => o.Id, o => $"{o.DrugName} {o.Dose}".Trim());
        return new NursingChartDto
        {
            AdmissionId = a.Id,
            Vitals = vitals.Select(v => new IpVitalDto
            {
                Id = v.Id, RecordedAt = _clock.ToLocal(v.RecordedAt), TemperatureF = v.TemperatureF, Pulse = v.Pulse, RespiratoryRate = v.RespiratoryRate,
                BpSystolic = v.BpSystolic, BpDiastolic = v.BpDiastolic, SpO2 = v.SpO2, BloodSugar = v.BloodSugar, PainScore = v.PainScore,
                IntakeMl = v.IntakeMl, OutputMl = v.OutputMl, Note = v.Note, RecordedBy = v.CreatedBy is { } c ? names.GetValueOrDefault(c, c) : null
            }).ToList(),
            Notes = notes.Select(n => new IpNoteDto
            {
                Id = n.Id, Type = n.Type, NotedAt = _clock.ToLocal(n.NotedAt), Text = n.Text, AuthorName = n.AuthorName, Author = n.CreatedBy,
                IsStruck = n.IsStruck, StruckReason = n.StruckReason
            }).ToList(),
            Orders = orders.Select(o =>
            {
                var given = doses.Where(d => d.OrderId == o.Id && d.Status == DoseStatus.Given).ToList();
                var last = given.FirstOrDefault();
                return new MedOrderDto
                {
                    Id = o.Id, DrugId = o.DrugId, DrugName = o.DrugName, Dose = o.Dose, Route = o.Route, Frequency = o.Frequency, IsPrn = o.IsPrn,
                    IsStat = o.IsStat, Instructions = o.Instructions, StartAt = _clock.ToLocal(o.StartAt), Status = o.Status, OrderedByName = o.OrderedByName,
                    StoppedAt = o.StoppedAt == null ? null : _clock.ToLocal(o.StoppedAt.Value), StopReason = o.StopReason,
                    LastGivenAt = last == null ? null : _clock.ToLocal(last.GivenAt), LastGivenBy = last?.GivenByName,
                    GivenToday = given.Count(d => d.GivenAt >= todayStart)
                };
            }).ToList(),
            Doses = doses.Take(200).Select(d => new DoseDto
            {
                Id = d.Id, OrderId = d.OrderId, DrugText = orderText.GetValueOrDefault(d.OrderId, ""), GivenAt = _clock.ToLocal(d.GivenAt),
                Status = d.Status, Note = d.Note, GivenByName = d.GivenByName
            }).ToList(),
            IntakeToday = vitals.Where(v => v.RecordedAt >= dayStart).Sum(v => v.IntakeMl ?? 0),
            OutputToday = vitals.Where(v => v.RecordedAt >= dayStart).Sum(v => v.OutputMl ?? 0)
        };
    }

    // ================================================================ vitals

    public async Task<IpVitalDto> AddVitalsAsync(int admissionId, IpVitalDto v)
    {
        var a = await OpenAsync(admissionId);
        if (v.TemperatureF == null && v.Pulse == null && v.RespiratoryRate == null && v.BpSystolic == null && v.SpO2 == null
            && v.BloodSugar == null && v.PainScore == null && v.IntakeMl == null && v.OutputMl == null)
            throw new BusinessException("Enter at least one reading.");
        static void Range<T>(T? x, T lo, T hi, string what) where T : struct, IComparable<T>
        {
            if (x is { } val && (val.CompareTo(lo) < 0 || val.CompareTo(hi) > 0)) throw new BusinessException($"Check the {what}: {val} is not possible.");
        }
        Range(v.TemperatureF, 85m, 110m, "temperature (°F)");
        Range(v.Pulse, 20, 250, "pulse");
        Range(v.RespiratoryRate, 4, 80, "respiratory rate");
        Range(v.BpSystolic, 40, 280, "systolic BP");
        Range(v.BpDiastolic, 20, 180, "diastolic BP");
        Range(v.SpO2, 40, 100, "SpO2");
        Range(v.BloodSugar, 10m, 900m, "blood sugar");
        Range(v.PainScore, 0, 10, "pain score (0–10)");
        Range(v.IntakeMl, 0, 10000, "intake");
        Range(v.OutputMl, 0, 10000, "output");
        if ((v.BpSystolic == null) != (v.BpDiastolic == null)) throw new BusinessException("Enter both systolic and diastolic BP.");
        if (v.BpSystolic <= v.BpDiastolic) throw new BusinessException("Systolic BP must be higher than diastolic.");
        var e = new IpVital
        {
            AdmissionId = a.Id, RecordedAt = ChartTime(v.RecordedAt, a), TemperatureF = v.TemperatureF, Pulse = v.Pulse, RespiratoryRate = v.RespiratoryRate,
            BpSystolic = v.BpSystolic, BpDiastolic = v.BpDiastolic, SpO2 = v.SpO2, BloodSugar = v.BloodSugar, PainScore = v.PainScore,
            IntakeMl = v.IntakeMl, OutputMl = v.OutputMl, Note = string.IsNullOrWhiteSpace(v.Note) ? null : v.Note.Trim()
        };
        _db.IpVitals.Add(e);
        await _db.SaveChangesAsync();
        v.Id = e.Id; v.RecordedAt = _clock.ToLocal(e.RecordedAt); v.RecordedBy = await MyNameAsync();
        return v;
    }

    // ================================================================ notes

    public async Task<IpNoteDto> AddNoteAsync(int admissionId, IpNoteInput n)
    {
        var a = await OpenAsync(admissionId);
        if (string.IsNullOrWhiteSpace(n.Text)) throw new BusinessException("Write the note.");
        if (n.Type == IpNoteType.DoctorProgress && !Policies.Allows(Policies.DischargeAdvice, _user.Role))
            throw new BusinessException("Only a doctor writes progress notes.");
        var e = new IpNote
        {
            AdmissionId = a.Id, Type = n.Type, NotedAt = _clock.UtcNow, AuthorName = await MyNameAsync(),
            Text = n.Text.Trim().Length > 4000 ? n.Text.Trim()[..4000] : n.Text.Trim()
        };
        _db.IpNotes.Add(e);
        await _db.SaveChangesAsync();
        return new IpNoteDto { Id = e.Id, Type = e.Type, NotedAt = _clock.ToLocal(e.NotedAt), Text = e.Text, AuthorName = e.AuthorName, Author = e.CreatedBy };
    }

    public async Task StrikeNoteAsync(int admissionId, int noteId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter why the note is struck out.");
        var n = await _db.IpNotes.FirstOrDefaultAsync(x => x.Id == noteId && x.AdmissionId == admissionId) ?? throw new NotFoundException("Note");
        if (n.IsStruck) throw new BusinessException("The note is already struck out.");
        if (n.CreatedBy != _user.Username) throw new BusinessException("Only the author can strike out a note.");
        if (n.NotedAt < _clock.UtcNow.AddHours(-StrikeHours)) throw new BusinessException($"Notes can be struck out only within {StrikeHours} hours. Write a new note instead.");
        n.IsStruck = true; n.StruckReason = reason.Trim();
        _audit.Log("StrikeNote", "Admission", admissionId, $"note {n.Id}: {reason.Trim()}");
        await _db.SaveChangesAsync();
    }

    // ================================================================ drug chart

    public Task<MedOrderDto> OrderAsync(int admissionId, MedOrderInput r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAsync(admissionId);
        Drug? drug = null;
        if (r.DrugId is { } did)
        {
            drug = await _db.Drugs.FindAsync(did) ?? throw new NotFoundException("Drug");
            if (string.IsNullOrWhiteSpace(r.DrugName)) r.DrugName = drug.Name;
        }
        if (string.IsNullOrWhiteSpace(r.DrugName)) throw new BusinessException("Enter the medicine.");
        if (r.IsStat) { r.Frequency = "STAT"; r.IsPrn = false; }
        if (string.IsNullOrWhiteSpace(r.Frequency)) throw new BusinessException("Enter how often (e.g. 1-0-1, 8th hourly, SOS).");
        if (string.IsNullOrWhiteSpace(r.Dose)) throw new BusinessException("Enter the dose.");
        var active = await _db.IpMedicationOrders.AnyAsync(o => o.AdmissionId == a.Id && o.Status == MedOrderStatus.Active && !o.IsStat
                                                             && (drug != null ? o.DrugId == drug.Id : o.DrugName == r.DrugName.Trim()));
        if (active && !r.IsStat) throw new BusinessException($"'{r.DrugName.Trim()}' is already on the drug chart. Stop the old order first to change it.");
        var conflicts = await _emr.AllergyConflictsAsync(a.PatientId, new[] { ((string?)r.DrugName, drug?.GenericName) });
        if (conflicts.Count > 0)
        {
            if (!r.AllergyOverride)
                throw new BusinessException("ALLERGY WARNING: " + string.Join("; ", conflicts) + ". Change the medicine, or confirm to order anyway.");
            _audit.Log("AllergyOverride", "Patient", a.PatientId, $"IP order {a.IpNo}: " + string.Join("; ", conflicts));
        }
        static string? T(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length <= max ? s.Trim() : s.Trim()[..max];
        var o = new IpMedicationOrder
        {
            AdmissionId = a.Id, DrugId = drug?.Id, DrugName = T(r.DrugName, 160)!, Dose = T(r.Dose, 60), Route = T(r.Route, 30),
            Frequency = T(r.Frequency, 40)!, IsPrn = r.IsPrn, IsStat = r.IsStat, Instructions = T(r.Instructions, 200),
            StartAt = _clock.UtcNow, Status = MedOrderStatus.Active, OrderedByName = await MyNameAsync()
        };
        _db.IpMedicationOrders.Add(o);
        await _db.SaveChangesAsync();
        _audit.Log("MedOrder", "Admission", a.Id, $"{a.IpNo}: {o.DrugName} {o.Dose} {o.Frequency}");
        await _db.SaveChangesAsync();
        return (await ChartAsync(a.Id)).Orders.First(x => x.Id == o.Id);
    });

    public async Task<MedOrderDto> StopOrderAsync(int admissionId, int orderId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter why the medicine is stopped.");
        var o = await _db.IpMedicationOrders.FirstOrDefaultAsync(x => x.Id == orderId && x.AdmissionId == admissionId) ?? throw new NotFoundException("Order");
        if (o.Status != MedOrderStatus.Active) throw new BusinessException("The order is not active.");
        o.Status = MedOrderStatus.Stopped; o.StoppedAt = _clock.UtcNow; o.StoppedBy = _user.Username; o.StopReason = reason.Trim();
        _audit.Log("MedStop", "Admission", admissionId, $"{o.DrugName}: {reason.Trim()}");
        await _db.SaveChangesAsync();
        return (await ChartAsync(admissionId)).Orders.First(x => x.Id == o.Id);
    }

    /// <summary>The nurse records a dose: given, held, refused or not available (the last three need a note).</summary>
    public Task<DoseDto> RecordDoseAsync(int admissionId, int orderId, DoseInput r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAsync(admissionId);
        var o = await _db.IpMedicationOrders.FromSqlInterpolated($"SELECT * FROM \"IpMedicationOrders\" WHERE \"Id\" = {orderId} FOR UPDATE")
                    .FirstOrDefaultAsync() ?? throw new NotFoundException("Order");
        if (o.AdmissionId != a.Id) throw new NotFoundException("Order");
        if (o.Status != MedOrderStatus.Active)
            throw new BusinessException($"'{o.DrugName}' was {(o.Status == MedOrderStatus.Completed ? "already given (STAT)" : "stopped")}. Do not give it.");
        if (r.Status != DoseStatus.Given && string.IsNullOrWhiteSpace(r.Note))
            throw new BusinessException($"Write why the dose was {r.Status.ToString().ToLowerInvariant()}.");
        var at = ChartTime(r.GivenAt, a);
        if (r.Status == DoseStatus.Given)
        {
            var recent = await _db.IpMedicationDoses.Where(d => d.OrderId == o.Id && d.Status == DoseStatus.Given
                                                              && d.GivenAt > at.AddMinutes(-RepeatDoseMinutes) && d.GivenAt < at.AddMinutes(RepeatDoseMinutes))
                .OrderByDescending(d => d.GivenAt).FirstOrDefaultAsync();
            if (recent != null)
                throw new BusinessException($"'{o.DrugName}' was already given at {_clock.ToLocal(recent.GivenAt):hh:mm tt} by {recent.GivenByName}. Check before giving again.");
        }
        var d = new IpMedicationDose
        {
            OrderId = o.Id, AdmissionId = a.Id, GivenAt = at, Status = r.Status, GivenByName = await MyNameAsync(),
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()
        };
        _db.IpMedicationDoses.Add(d);
        if (o.IsStat && r.Status == DoseStatus.Given) o.Status = MedOrderStatus.Completed;
        await _db.SaveChangesAsync();
        return new DoseDto
        {
            Id = d.Id, OrderId = o.Id, DrugText = $"{o.DrugName} {o.Dose}".Trim(), GivenAt = _clock.ToLocal(d.GivenAt), Status = d.Status, Note = d.Note,
            GivenByName = d.GivenByName
        };
    });
}
