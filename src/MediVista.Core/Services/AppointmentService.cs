using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

public class AppointmentService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;

    public AppointmentService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock;
    }

    public async Task<bool> IsOnLeaveAsync(int doctorId, DateOnly date) =>
        await _db.DoctorLeaves.AnyAsync(l => l.DoctorId == doctorId && l.FromDate <= date && l.ToDate >= date);

    public async Task<List<SlotDto>> GetSlotsAsync(int doctorId, DateOnly date)
    {
        var doctor = await _db.Doctors.Include(d => d.Schedules).AsNoTracking()
                         .FirstOrDefaultAsync(d => d.Id == doctorId) ?? throw new NotFoundException("Doctor");
        if (!doctor.IsActive || await IsOnLeaveAsync(doctorId, date)) return new();

        var taken = await _db.Appointments.AsNoTracking()
            .Where(a => a.DoctorId == doctorId && a.Date == date && a.Status != AppointmentStatus.Cancelled)
            .Select(a => a.SlotTime).ToListAsync();
        var takenSet = taken.ToHashSet();
        var now = _clock.Now;
        var result = new List<SlotDto>();

        foreach (var s in doctor.Schedules.Where(s => s.DayOfWeek == date.DayOfWeek).OrderBy(s => s.StartTime))
        {
            var step = Math.Max(5, s.SlotMinutes);
            int count = 0;
            for (var t = s.StartTime; t < s.EndTime && t >= s.StartTime; t = t.AddMinutes(step))
            {
                if (count++ >= s.MaxPatients) break;
                var past = date < _clock.Today || (date == _clock.Today && t <= TimeOnly.FromDateTime(now));
                result.Add(new SlotDto { Time = t, Room = s.Room, IsAvailable = !past && !takenSet.Contains(t) });
                if (t.AddMinutes(step) < t) break; // crossed midnight
            }
        }
        return result;
    }

    public async Task<List<AppointmentDto>> ListAsync(DateOnly date, int? doctorId, AppointmentStatus? status)
    {
        var q = Query().Where(a => a.Date == date);
        if (doctorId is { } d) q = q.Where(a => a.DoctorId == d);
        if (status is { } s) q = q.Where(a => a.Status == s);
        var list = await q.OrderBy(a => a.SlotTime).ToListAsync();
        return list.Select(a => a.ToDto()).ToList();
    }

    public async Task<AppointmentDto> GetAsync(int id) =>
        (await Query().FirstOrDefaultAsync(a => a.Id == id) ?? throw new NotFoundException("Appointment")).ToDto();

    private IQueryable<Appointment> Query() =>
        _db.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.Department);

    public async Task<AppointmentDto> CreateAsync(CreateAppointmentRequest r)
    {
        if (r.Date < _clock.Today) throw new BusinessException("Cannot book an appointment in the past.");
        var a = new Appointment
        {
            DoctorId = r.DoctorId, Date = r.Date, SlotTime = r.SlotTime, Source = r.Source,
            Remarks = r.Remarks, Status = AppointmentStatus.Booked
        };
        if (r.PatientId is { } pid)
        {
            var p = await _db.Patients.FindAsync(pid) ?? throw new NotFoundException("Patient");
            a.PatientId = p.Id; a.PatientName = p.FullName; a.Phone = p.Phone;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(r.PatientName) || string.IsNullOrWhiteSpace(r.Phone))
                throw new BusinessException("Patient name and phone are required.");
            a.PatientName = r.PatientName.Trim(); a.Phone = r.Phone.Trim();
        }

        var slots = await GetSlotsAsync(r.DoctorId, r.Date);
        var slot = slots.FirstOrDefault(s => s.Time == r.SlotTime);
        if (slot is null) throw new BusinessException("The doctor is not available at this time.");
        if (!slot.IsAvailable) throw new BusinessException("This slot is already booked. Choose another time.");

        if (a.PatientId != null && await _db.Appointments.AnyAsync(x => x.PatientId == a.PatientId &&
                x.DoctorId == r.DoctorId && x.Date == r.Date && x.Status == AppointmentStatus.Booked))
            throw new BusinessException("This patient already has an appointment with this doctor on this date.");

        var n = await _numbers.NextAsync($"APT-{r.Date:yyMMdd}");
        a.AppointmentNo = $"APT{r.Date:yyMMdd}{n:D3}";
        _db.Appointments.Add(a);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Appointment", a.Id, a.AppointmentNo);
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    }

    public async Task<AppointmentDto> SetStatusAsync(int id, AppointmentStatus status, string? reason)
    {
        var a = await _db.Appointments.FindAsync(id) ?? throw new NotFoundException("Appointment");
        if (a.Status is AppointmentStatus.Completed or AppointmentStatus.CheckedIn && status == AppointmentStatus.Cancelled)
            throw new BusinessException("Patient has already checked in; cancel the OP visit instead.");
        if (a.Status == AppointmentStatus.Cancelled) throw new BusinessException("Appointment is already cancelled.");
        a.Status = status;
        if (!string.IsNullOrWhiteSpace(reason)) a.Remarks = (a.Remarks + " | " + reason).Trim(' ', '|');
        _audit.Log(status.ToString(), "Appointment", a.Id, reason);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>Links an appointment booked without a UHID to a registered patient.</summary>
    public async Task<AppointmentDto> LinkPatientAsync(int id, int patientId)
    {
        var a = await _db.Appointments.FindAsync(id) ?? throw new NotFoundException("Appointment");
        var p = await _db.Patients.FindAsync(patientId) ?? throw new NotFoundException("Patient");
        a.PatientId = p.Id; a.PatientName = p.FullName; a.Phone = p.Phone;
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }
}
