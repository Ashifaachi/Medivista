using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

public class OpVisitService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly BillingService _billing;
    private readonly AppointmentService _appointments;
    private readonly EmrService _emr;

    public OpVisitService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock,
        ICurrentUser user, BillingService billing, AppointmentService appointments, EmrService emr)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock; _user = user;
        _billing = billing; _appointments = appointments; _emr = emr;
    }

    private IQueryable<OpVisit> Query() => _db.OpVisits.AsNoTracking()
        .Include(v => v.Patient).Include(v => v.Doctor).Include(v => v.Department).Include(v => v.Bill);

    public async Task<OpVisitDto> GetAsync(int id)
    {
        var dto = (await Query().FirstOrDefaultAsync(v => v.Id == id) ?? throw new NotFoundException("OP visit")).ToDto(_clock);
        dto.Prescription = await _emr.GetPrescriptionAsync(id);
        return dto;
    }

    /// <summary>The OP queue. Doctors see only their own patients.</summary>
    public async Task<List<OpVisitDto>> QueueAsync(DateOnly? date, int? doctorId, int? departmentId, VisitStatus? status)
    {
        var d = date ?? _clock.Today;
        var q = Query().Where(v => v.VisitDate == d);
        if (_user.Role == Roles.Doctor)
        {
            var own = await OwnDoctorIdAsync();
            q = q.Where(v => v.DoctorId == own);
        }
        else if (doctorId is { } doc) q = q.Where(v => v.DoctorId == doc);
        if (departmentId is { } dep) q = q.Where(v => v.DepartmentId == dep);
        if (status is { } s) q = q.Where(v => v.Status == s);
        var list = await q.OrderBy(v => v.DoctorId).ThenBy(v => v.TokenNo).ToListAsync();
        var dtos = list.Select(v => v.ToDto(_clock)).ToList();
        var ids = dtos.Select(v => v.Id).ToList();
        var rx = await _db.PrescriptionItems.AsNoTracking().Where(p => ids.Contains(p.OpVisitId)).OrderBy(p => p.SortOrder).ToListAsync();
        foreach (var v in dtos)
            v.Prescription = rx.Where(p => p.OpVisitId == v.Id).Select(p => new PrescriptionItemDto
            {
                DrugId = p.DrugId, DrugName = p.DrugName, Dose = p.Dose, Frequency = p.Frequency, Duration = p.Duration,
                Route = p.Route, Instructions = p.Instructions
            }).ToList();
        return dtos;
    }

    private async Task<int> OwnDoctorIdAsync() =>
        await _db.Doctors.Where(x => x.UserId == _user.UserId).Select(x => (int?)x.Id).FirstOrDefaultAsync()
        ?? throw new BusinessException("Your login is not linked to a doctor profile. Ask the administrator.");

    /// <summary>Works out New / FollowUp / FreeFollowUp from the patient's last paid visit to this doctor.</summary>
    public async Task<VisitTypePreview> PreviewVisitTypeAsync(int patientId, int doctorId)
    {
        var doctor = await _db.Doctors.FindAsync(doctorId) ?? throw new NotFoundException("Doctor");
        var today = _clock.Today;
        var last = await _db.OpVisits
            .Where(v => v.PatientId == patientId && v.DoctorId == doctorId && v.Status != VisitStatus.Cancelled
                        && (v.VisitType == VisitType.New || v.VisitType == VisitType.Emergency))
            .OrderByDescending(v => v.VisitDate).Select(v => (DateOnly?)v.VisitDate).FirstOrDefaultAsync();

        if (last is { } l)
        {
            var days = today.DayNumber - l.DayNumber;
            if (days <= doctor.FreeFollowUpDays)
                return new() { VisitType = VisitType.FreeFollowUp, Fee = 0, LastVisitDate = l,
                    Message = $"Free follow-up: last consultation {days} day(s) ago." };
            if (days <= doctor.FollowUpValidDays)
                return new() { VisitType = VisitType.FollowUp, Fee = doctor.FollowUpFee, LastVisitDate = l,
                    Message = $"Follow-up: last consultation {days} day(s) ago." };
        }
        return new() { VisitType = VisitType.New, Fee = doctor.ConsultationFee, LastVisitDate = last,
            Message = last == null ? "First consultation with this doctor." : "Follow-up validity expired: new consultation." };
    }

    public Task<OpVisitCreatedResponse> CreateAsync(CreateOpVisitRequest r) => _db.InTransactionAsync(async () =>
    {
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == r.PatientId) ?? throw new NotFoundException("Patient");
        if (!patient.IsActive) throw new BusinessException("This patient record is inactive.");
        var doctor = await _db.Doctors.Include(d => d.Department).FirstOrDefaultAsync(d => d.Id == r.DoctorId)
                     ?? throw new NotFoundException("Doctor");
        if (!doctor.IsActive) throw new BusinessException("This doctor is not active.");
        var today = _clock.Today;
        if (!r.IsEmergency && await _appointments.IsOnLeaveAsync(doctor.Id, today))
            throw new BusinessException($"Dr. {doctor.FullName} is on leave today.");

        if (await _db.OpVisits.AnyAsync(v => v.PatientId == patient.Id && v.DoctorId == doctor.Id && v.VisitDate == today
                                             && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.Completed))
            throw new BusinessException("This patient is already in today's queue for this doctor.");

        Appointment? appt = null;
        if (r.AppointmentId is { } aid)
        {
            appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == aid) ?? throw new NotFoundException("Appointment");
            if (appt.Status != AppointmentStatus.Booked) throw new BusinessException("Appointment is not in booked state.");
            if (appt.DoctorId != doctor.Id) throw new BusinessException("Appointment is for a different doctor.");
            if (appt.Date != today) throw new BusinessException("Appointment is not for today.");
        }

        VisitType type; decimal fee;
        if (r.IsEmergency) { type = VisitType.Emergency; fee = doctor.ConsultationFee; }
        else
        {
            var preview = await PreviewVisitTypeAsync(patient.Id, doctor.Id);
            type = r.VisitType ?? preview.VisitType;
            if (type == VisitType.FreeFollowUp && preview.VisitType != VisitType.FreeFollowUp)
                throw new BusinessException("Free follow-up period is over for this patient.");
            fee = type switch
            {
                VisitType.FreeFollowUp => 0,
                VisitType.FollowUp => doctor.FollowUpFee,
                _ => doctor.ConsultationFee
            };
        }

        var token = (int)await _numbers.NextAsync($"TOKEN-{doctor.Id}-{today:yyyyMMdd}");
        var seq = await _numbers.NextAsync($"OPV-{today:yyMMdd}");
        var visit = new OpVisit
        {
            VisitNo = $"OP{today:yyMMdd}{seq:D4}", TokenNo = token, PatientId = patient.Id, DoctorId = doctor.Id,
            DepartmentId = doctor.DepartmentId, VisitDate = today, VisitTime = _clock.UtcNow, VisitType = type,
            Status = VisitStatus.Waiting, ChiefComplaint = r.ChiefComplaint, ReferredBy = r.ReferredBy,
            AppointmentId = appt?.Id
        };
        _db.OpVisits.Add(visit);
        await _db.SaveChangesAsync();
        if (appt != null)
        {
            appt.Status = AppointmentStatus.CheckedIn;
            appt.OpVisitId = visit.Id;
            appt.PatientId ??= patient.Id;
        }
        _audit.Log("Create", "OpVisit", visit.Id, $"{visit.VisitNo} token {token} {type}");

        Bill? bill = null;
        if (r.CreateBill)
        {
            var label = type switch
            {
                VisitType.FollowUp => "Follow-up Consultation",
                VisitType.FreeFollowUp => "Follow-up Consultation (Free)",
                VisitType.Emergency => "Emergency Consultation",
                _ => "Consultation"
            };
            bill = await _billing.CreateEntityAsync(new CreateBillRequest
            {
                PatientId = patient.Id, OpVisitId = visit.Id, BillType = BillType.OP, Finalize = true,
                Items = { new BillItemInput
                {
                    Description = $"{label} - Dr. {doctor.FullName}", Category = ServiceCategory.Consultation,
                    Rate = fee, DoctorId = doctor.Id
                } },
                Payments = r.Payment is { Amount: > 0 } p ? new List<PaymentInput> { p } : new()
            });
            visit.BillId = bill.Id;
        }
        await _db.SaveChangesAsync();

        return new OpVisitCreatedResponse
        {
            Visit = await GetAsync(visit.Id),
            Bill = bill == null ? null : await _billing.GetAsync(bill.Id)
        };
    });

    public async Task<OpVisitDto> RecordVitalsAsync(int id, VitalsDto v)
    {
        var visit = await _db.OpVisits.FindAsync(id) ?? throw new NotFoundException("OP visit");
        if (visit.Status is VisitStatus.Cancelled or VisitStatus.Completed)
            throw new BusinessException("Visit is closed.");
        if (v.SpO2 is < 0 or > 100) throw new BusinessException("SpO2 must be between 0 and 100.");
        if (v.TemperatureF is < 80 or > 115) throw new BusinessException("Check the temperature (°F).");
        if (v.BpSystolic is < 40 or > 300 || v.BpDiastolic is < 20 or > 200) throw new BusinessException("Check the blood pressure.");
        visit.TemperatureF = v.TemperatureF; visit.Pulse = v.Pulse; visit.RespiratoryRate = v.RespiratoryRate;
        visit.BpSystolic = v.BpSystolic; visit.BpDiastolic = v.BpDiastolic; visit.SpO2 = v.SpO2;
        visit.WeightKg = v.WeightKg; visit.HeightCm = v.HeightCm; visit.BloodSugar = v.BloodSugar;
        visit.PainScore = v.PainScore;
        visit.VitalsRecordedBy = _user.Username;
        visit.VitalsRecordedAt = _clock.UtcNow;
        if (visit.Status == VisitStatus.Waiting) visit.Status = VisitStatus.VitalsDone;
        _audit.Log("Vitals", "OpVisit", id);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<OpVisitDto> StartConsultationAsync(int id)
    {
        var visit = await LoadForDoctorAsync(id);
        if (visit.Status is VisitStatus.Cancelled or VisitStatus.Completed) throw new BusinessException("Visit is closed.");
        visit.Status = VisitStatus.InConsultation;
        visit.ConsultStartedAt ??= _clock.UtcNow;
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<OpVisitDto> SaveConsultationAsync(int id, ConsultationRequest r)
    {
        var visit = await LoadForDoctorAsync(id);
        if (visit.Status == VisitStatus.Cancelled) throw new BusinessException("Visit is cancelled.");
        if (visit.Status == VisitStatus.Completed && _user.Role != Roles.Admin)
            throw new BusinessException("Consultation is already completed.");
        visit.Diagnosis = r.Diagnosis; visit.ClinicalNotes = r.ClinicalNotes; visit.Advice = r.Advice;
        visit.FollowUpDate = r.FollowUpDate;
        visit.ConsultStartedAt ??= _clock.UtcNow;
        if (r.Prescription != null) await _emr.ReplacePrescriptionAsync(visit, r.Prescription, r.AllergyOverride);
        if (r.Complete)
        {
            visit.Status = VisitStatus.Completed;
            visit.CompletedAt = _clock.UtcNow;
            if (visit.AppointmentId is { } aid && await _db.Appointments.FindAsync(aid) is { } appt)
                appt.Status = AppointmentStatus.Completed;
        }
        else if (visit.Status != VisitStatus.Completed) visit.Status = VisitStatus.InConsultation;
        _audit.Log(r.Complete ? "Complete" : "Consult", "OpVisit", id);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    private async Task<OpVisit> LoadForDoctorAsync(int id)
    {
        var visit = await _db.OpVisits.FindAsync(id) ?? throw new NotFoundException("OP visit");
        if (_user.Role == Roles.Doctor && visit.DoctorId != await OwnDoctorIdAsync())
            throw new BusinessException("This patient is in another doctor's queue.");
        return visit;
    }

    public Task<OpVisitDto> CancelAsync(int id, string? reason) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for cancelling.");
        var visit = await _db.OpVisits.Include(v => v.Bill).FirstOrDefaultAsync(v => v.Id == id)
                    ?? throw new NotFoundException("OP visit");
        if (visit.Status == VisitStatus.Completed) throw new BusinessException("A completed consultation cannot be cancelled.");
        if (visit.Status == VisitStatus.Cancelled) throw new BusinessException("Visit is already cancelled.");
        if (visit.Bill is { Status: not BillStatus.Cancelled } bill)
        {
            if (bill.PaidAmount - bill.RefundedAmount != 0)
                throw new BusinessException("Refund the consultation fee first, then cancel the visit.");
            bill.Status = BillStatus.Cancelled;
            bill.CancelReason = "OP visit cancelled: " + reason;
            bill.CancelledBy = _user.Username;
            bill.CancelledAt = _clock.UtcNow;
        }
        visit.Status = VisitStatus.Cancelled;
        // Tests the doctor ordered but nobody billed go with the visit; billed ones are handled through their bill.
        foreach (var t in await _db.InvestigationOrderItems
                     .Where(i => i.Order.OpVisitId == id && i.Status == OrderItemStatus.Ordered).ToListAsync())
        {
            t.Status = OrderItemStatus.Cancelled;
            t.Remarks = "Cancelled with the OP visit";
        }
        if (visit.AppointmentId is { } aid && await _db.Appointments.FindAsync(aid) is { } appt)
            appt.Status = AppointmentStatus.Cancelled;
        _audit.Log("Cancel", "OpVisit", id, reason);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    });
}
