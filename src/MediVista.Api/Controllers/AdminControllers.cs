using MediVista.Api.Infrastructure;
using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController : ControllerBase
{
    private const int MaxFailedLogins = 5;
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;
    private readonly ICurrentUser _user;
    private readonly AuditService _audit;
    private readonly IClock _clock;

    public AuthController(AppDbContext db, TokenService tokens, ICurrentUser user, AuditService audit, IClock clock)
    {
        _db = db; _tokens = tokens; _user = user; _audit = audit; _clock = clock;
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest r)
    {
        var u = await _db.Users.Include(x => x.Department)
            .FirstOrDefaultAsync(x => x.Username == r.Username.Trim().ToLower());
        var now = _clock.UtcNow;
        if (u is { LockoutUntil: { } until } && until > now)
            throw new BusinessException($"Account locked after too many wrong passwords. Try again after {_clock.ToLocal(until):hh:mm tt}.");
        if (u == null || !u.IsActive || !BCrypt.Net.BCrypt.Verify(r.Password, u.PasswordHash))
        {
            if (u != null)
            {
                u.FailedLoginCount++;
                if (u.FailedLoginCount >= MaxFailedLogins) { u.LockoutUntil = now.AddMinutes(15); u.FailedLoginCount = 0; }
                _db.AuditLogs.Add(new AuditLog { Timestamp = now, Username = u.Username, Action = "LoginFailed", Entity = "User", EntityId = u.Id.ToString() });
                await _db.SaveChangesAsync();
            }
            return Unauthorized(new ApiError { Status = 401, Title = "Login failed", Detail = "Wrong username or password." });
        }
        u.FailedLoginCount = 0; u.LockoutUntil = null; u.LastLoginAt = now;
        _db.AuditLogs.Add(new AuditLog { Timestamp = now, Username = u.Username, Action = "Login", Entity = "User", EntityId = u.Id.ToString() });
        await _db.SaveChangesAsync();
        var (token, expires) = _tokens.Create(u);
        var doctorId = await _db.Doctors.Where(d => d.UserId == u.Id).Select(d => (int?)d.Id).FirstOrDefaultAsync();
        return new LoginResponse { Token = token, ExpiresAt = expires, User = u.ToDto(doctorId) };
    }

    [HttpGet("me")]
    public async Task<UserDto> Me()
    {
        var u = await _db.Users.Include(x => x.Department).FirstAsync(x => x.Id == _user.UserId);
        var doctorId = await _db.Doctors.Where(d => d.UserId == u.Id).Select(d => (int?)d.Id).FirstOrDefaultAsync();
        return u.ToDto(doctorId);
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest r)
    {
        var u = await _db.Users.FirstAsync(x => x.Id == _user.UserId);
        if (!BCrypt.Net.BCrypt.Verify(r.CurrentPassword, u.PasswordHash)) throw new BusinessException("Current password is wrong.");
        UsersController.CheckPasswordStrength(r.NewPassword);
        if (r.NewPassword == r.CurrentPassword) throw new BusinessException("New password must be different.");
        u.PasswordHash = DataSeeder.Hash(r.NewPassword);
        u.MustChangePassword = false;
        _audit.Log("ChangePassword", "User", u.Id);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController, Route("api/users"), Authorize(Policy = Policies.Users)]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public UsersController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    public static void CheckPasswordStrength(string p)
    {
        if (string.IsNullOrEmpty(p) || p.Length < 8 || !p.Any(char.IsDigit) || !p.Any(char.IsLetter))
            throw new BusinessException("Password must be at least 8 characters with letters and numbers.");
    }

    [HttpGet]
    public async Task<List<UserDto>> List()
    {
        var doctorLinks = await _db.Doctors.Where(d => d.UserId != null).ToDictionaryAsync(d => d.UserId!.Value, d => d.Id);
        var users = await _db.Users.Include(u => u.Department).AsNoTracking().OrderBy(u => u.Username).ToListAsync();
        return users.Select(u => u.ToDto(doctorLinks.TryGetValue(u.Id, out var d) ? d : null)).ToList();
    }

    [HttpPost]
    public async Task<UserDto> Create(SaveUserRequest r)
    {
        Validate(r);
        CheckPasswordStrength(r.Password ?? "");
        var u = new AppUser
        {
            Username = r.Username.Trim().ToLower(), FullName = r.FullName.Trim(), Email = r.Email, Phone = r.Phone,
            Role = r.Role, DepartmentId = r.DepartmentId, IsActive = r.IsActive,
            PasswordHash = DataSeeder.Hash(r.Password!), MustChangePassword = true
        };
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "User", u.Id, $"{u.Username} ({u.Role})");
        await _db.SaveChangesAsync();
        return u.ToDto();
    }

    [HttpPut("{id:int}")]
    public async Task<UserDto> Update(int id, SaveUserRequest r)
    {
        Validate(r);
        var u = await _db.Users.FindAsync(id) ?? throw new NotFoundException("User");
        if (u.Role == Roles.Admin && (r.Role != Roles.Admin || !r.IsActive) &&
            await _db.Users.CountAsync(x => x.Role == Roles.Admin && x.IsActive) == 1)
            throw new BusinessException("At least one active administrator is required.");
        u.FullName = r.FullName.Trim(); u.Email = r.Email; u.Phone = r.Phone; u.Role = r.Role;
        u.DepartmentId = r.DepartmentId; u.IsActive = r.IsActive;
        _audit.Log("Update", "User", u.Id, $"{u.Username} ({u.Role}) active={u.IsActive}");
        await _db.SaveChangesAsync();
        return u.ToDto();
    }

    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, ResetPasswordRequest r)
    {
        CheckPasswordStrength(r.NewPassword);
        var u = await _db.Users.FindAsync(id) ?? throw new NotFoundException("User");
        u.PasswordHash = DataSeeder.Hash(r.NewPassword);
        u.MustChangePassword = true; u.LockoutUntil = null; u.FailedLoginCount = 0;
        _audit.Log("ResetPassword", "User", u.Id);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static void Validate(SaveUserRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Username) || r.Username.Any(char.IsWhiteSpace))
            throw new BusinessException("Username is required and cannot contain spaces.");
        if (string.IsNullOrWhiteSpace(r.FullName)) throw new BusinessException("Full name is required.");
        if (!Roles.All.Contains(r.Role)) throw new BusinessException("Choose a valid role.");
    }
}

[ApiController, Route("api/settings")]
public class SettingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public SettingsController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<HospitalSettingDto> Get()
    {
        var s = await _db.HospitalSettings.AsNoTracking().FirstAsync();
        return new HospitalSettingDto
        {
            Name = s.Name, Tagline = s.Tagline, Address = s.Address, Phone = s.Phone, Email = s.Email, Website = s.Website,
            Gstin = s.Gstin, RegistrationNo = s.RegistrationNo, DrugLicenseNo = s.DrugLicenseNo, UhidPrefix = s.UhidPrefix, ReceiptFooter = s.ReceiptFooter
        };
    }

    [HttpPut, Authorize(Policy = Policies.Masters)]
    public async Task<HospitalSettingDto> Save(HospitalSettingDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Hospital name is required.");
        if (string.IsNullOrWhiteSpace(d.UhidPrefix) || d.UhidPrefix.Length > 6 || !d.UhidPrefix.All(char.IsLetterOrDigit))
            throw new BusinessException("UHID prefix must be 1-6 letters/numbers.");
        var s = await _db.HospitalSettings.FirstAsync();
        s.Name = d.Name.Trim(); s.Tagline = d.Tagline; s.Address = d.Address; s.Phone = d.Phone; s.Email = d.Email;
        s.Website = d.Website; s.Gstin = d.Gstin; s.RegistrationNo = d.RegistrationNo; s.DrugLicenseNo = string.IsNullOrWhiteSpace(d.DrugLicenseNo) ? null : d.DrugLicenseNo.Trim();
        s.UhidPrefix = d.UhidPrefix.ToUpper(); s.ReceiptFooter = d.ReceiptFooter;
        _audit.Log("Update", "Settings", s.Id);
        await _db.SaveChangesAsync();
        return await Get();
    }
}

[ApiController, Route("api/departments")]
public class DepartmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public DepartmentsController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<List<DepartmentDto>> List(bool includeInactive = false) =>
        (await _db.Departments.AsNoTracking().Where(d => includeInactive || d.IsActive).OrderBy(d => d.Name).ToListAsync())
        .Select(d => d.ToDto()).ToList();

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public async Task<DepartmentDto> Create(DepartmentDto d)
    {
        var e = new Department();
        Apply(d, e);
        _db.Departments.Add(e);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Department", e.Id, e.Name);
        await _db.SaveChangesAsync();
        return e.ToDto();
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public async Task<DepartmentDto> Update(int id, DepartmentDto d)
    {
        var e = await _db.Departments.FindAsync(id) ?? throw new NotFoundException("Department");
        Apply(d, e);
        _audit.Log("Update", "Department", e.Id, e.Name);
        await _db.SaveChangesAsync();
        return e.ToDto();
    }

    private static void Apply(DepartmentDto d, Department e)
    {
        if (string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.Name))
            throw new BusinessException("Code and name are required.");
        e.Code = d.Code.Trim().ToUpper(); e.Name = d.Name.Trim(); e.Type = d.Type; e.Description = d.Description;
        e.Location = d.Location; e.Phone = d.Phone; e.IsActive = d.IsActive;
    }
}

[ApiController, Route("api/patient-categories")]
public class PatientCategoriesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public PatientCategoriesController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<List<PatientCategoryDto>> List() =>
        (await _db.PatientCategories.AsNoTracking().OrderBy(c => c.Id).ToListAsync()).Select(c => c.ToDto()).ToList();

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public async Task<PatientCategoryDto> Create(PatientCategoryDto d)
    {
        var e = new PatientCategory();
        Apply(d, e);
        _db.PatientCategories.Add(e);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "PatientCategory", e.Id, e.Name);
        await _db.SaveChangesAsync();
        return e.ToDto();
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public async Task<PatientCategoryDto> Update(int id, PatientCategoryDto d)
    {
        var e = await _db.PatientCategories.FindAsync(id) ?? throw new NotFoundException("Category");
        Apply(d, e);
        _audit.Log("Update", "PatientCategory", e.Id, $"{e.Name} disc {e.DefaultDiscountPercent}%");
        await _db.SaveChangesAsync();
        return e.ToDto();
    }

    private static void Apply(PatientCategoryDto d, PatientCategory e)
    {
        if (string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Code and name are required.");
        if (d.DefaultDiscountPercent is < 0 or > 100) throw new BusinessException("Discount must be 0-100%.");
        e.Code = d.Code.Trim().ToUpper(); e.Name = d.Name.Trim(); e.DefaultDiscountPercent = d.DefaultDiscountPercent; e.IsActive = d.IsActive;
    }
}

[ApiController, Route("api/doctors")]
public class DoctorsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly AppointmentService _appointments;
    public DoctorsController(AppDbContext db, AuditService audit, AppointmentService appointments)
    {
        _db = db; _audit = audit; _appointments = appointments;
    }

    [HttpGet]
    public async Task<List<DoctorDto>> List(int? departmentId, bool includeInactive = false)
    {
        var q = _db.Doctors.AsNoTracking().Include(d => d.Department).Include(d => d.Schedules)
            .Where(d => includeInactive || d.IsActive);
        if (departmentId is { } dep) q = q.Where(d => d.DepartmentId == dep);
        return (await q.OrderBy(d => d.FullName).ToListAsync()).Select(d => d.ToDto()).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<DoctorDto> Get(int id) =>
        (await _db.Doctors.AsNoTracking().Include(d => d.Department).Include(d => d.Schedules)
            .FirstOrDefaultAsync(d => d.Id == id) ?? throw new NotFoundException("Doctor")).ToDto();

    [HttpGet("{id:int}/slots")]
    public Task<List<SlotDto>> Slots(int id, DateOnly date) => _appointments.GetSlotsAsync(id, date);

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public async Task<DoctorDto> Create(DoctorDto d)
    {
        var e = new Doctor();
        await Apply(d, e);
        _db.Doctors.Add(e);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Doctor", e.Id, e.FullName);
        await _db.SaveChangesAsync();
        return await Get(e.Id);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public async Task<DoctorDto> Update(int id, DoctorDto d)
    {
        var e = await _db.Doctors.Include(x => x.Schedules).FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Doctor");
        await Apply(d, e);
        _audit.Log("Update", "Doctor", e.Id, $"{e.FullName} fee {e.ConsultationFee}");
        await _db.SaveChangesAsync();
        return await Get(id);
    }

    private async Task Apply(DoctorDto d, Doctor e)
    {
        if (string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.FullName)) throw new BusinessException("Code and name are required.");
        if (!await _db.Departments.AnyAsync(x => x.Id == d.DepartmentId)) throw new BusinessException("Choose a department.");
        if (d.ConsultationFee < 0 || d.FollowUpFee < 0) throw new BusinessException("Fees cannot be negative.");
        if (d.FreeFollowUpDays < 0 || d.FollowUpValidDays < d.FreeFollowUpDays)
            throw new BusinessException("Follow-up validity must be at least the free follow-up days.");
        if (d.UserId is { } uid)
        {
            var u = await _db.Users.FindAsync(uid) ?? throw new BusinessException("Linked login not found.");
            if (u.Role != Roles.Doctor) throw new BusinessException("Linked login must have the Doctor role.");
        }
        foreach (var s in d.Schedules)
        {
            if (s.EndTime <= s.StartTime) throw new BusinessException($"{s.DayOfWeek}: end time must be after start time.");
            if (s.SlotMinutes is < 5 or > 120) throw new BusinessException("Slot length must be 5-120 minutes.");
        }
        e.Code = d.Code.Trim().ToUpper(); e.FullName = System.Text.RegularExpressions.Regex.Replace(d.FullName.Trim(), @"^Dr\.?\s+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        e.Qualification = d.Qualification; e.Specialization = d.Specialization; e.RegistrationNo = d.RegistrationNo;
        e.DepartmentId = d.DepartmentId; e.ConsultationFee = d.ConsultationFee; e.FollowUpFee = d.FollowUpFee;
        e.FreeFollowUpDays = d.FreeFollowUpDays; e.FollowUpValidDays = d.FollowUpValidDays; e.Phone = d.Phone;
        e.Email = d.Email; e.UserId = d.UserId; e.IsActive = d.IsActive;
        e.Schedules.Clear();
        foreach (var s in d.Schedules)
            e.Schedules.Add(new DoctorSchedule
            {
                DayOfWeek = s.DayOfWeek, StartTime = s.StartTime, EndTime = s.EndTime,
                SlotMinutes = s.SlotMinutes, MaxPatients = s.MaxPatients, Room = s.Room
            });
    }

    [HttpGet("{id:int}/leaves")]
    public async Task<List<DoctorLeaveDto>> Leaves(int id) =>
        await _db.DoctorLeaves.AsNoTracking().Where(l => l.DoctorId == id).OrderByDescending(l => l.FromDate)
            .Select(l => new DoctorLeaveDto { Id = l.Id, DoctorId = l.DoctorId, FromDate = l.FromDate, ToDate = l.ToDate, Reason = l.Reason })
            .ToListAsync();

    [HttpPost("{id:int}/leaves"), Authorize(Policy = Policies.Masters)]
    public async Task<DoctorLeaveDto> AddLeave(int id, DoctorLeaveDto d)
    {
        if (d.ToDate < d.FromDate) throw new BusinessException("'To' date must be on or after 'From' date.");
        if (!await _db.Doctors.AnyAsync(x => x.Id == id)) throw new NotFoundException("Doctor");
        var booked = await _db.Appointments.CountAsync(a => a.DoctorId == id && a.Date >= d.FromDate && a.Date <= d.ToDate
                                                            && a.Status == AppointmentStatus.Booked);
        var e = new DoctorLeave { DoctorId = id, FromDate = d.FromDate, ToDate = d.ToDate, Reason = d.Reason };
        _db.DoctorLeaves.Add(e);
        _audit.Log("Leave", "Doctor", id, $"{d.FromDate}..{d.ToDate}; {booked} booked appointment(s) to reschedule");
        await _db.SaveChangesAsync();
        d.Id = e.Id; d.DoctorId = id;
        if (booked > 0) Response.Headers["X-Warning"] = $"{booked} appointment(s) are booked in this period. Please inform the patients.";
        return d;
    }

    [HttpDelete("{id:int}/leaves/{leaveId:int}"), Authorize(Policy = Policies.Masters)]
    public async Task<IActionResult> DeleteLeave(int id, int leaveId)
    {
        var e = await _db.DoctorLeaves.FirstOrDefaultAsync(l => l.Id == leaveId && l.DoctorId == id) ?? throw new NotFoundException("Leave");
        _db.DoctorLeaves.Remove(e);
        _audit.Log("DeleteLeave", "Doctor", id, $"{e.FromDate}..{e.ToDate}");
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController, Route("api/services")]
public class ServicesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public ServicesController(AppDbContext db, AuditService audit) { _db = db; _audit = audit; }

    [HttpGet]
    public async Task<List<ServiceItemDto>> List(string? q, ServiceCategory? category, bool includeInactive = false)
    {
        var query = _db.ServiceItems.AsNoTracking().Include(s => s.Department).Include(s => s.Tariffs).ThenInclude(t => t.PatientCategory)
            .Where(s => includeInactive || s.IsActive);
        if (category is { } c) query = query.Where(s => s.Category == c);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(s => EF.Functions.ILike(s.Name, $"%{q.Trim()}%") || s.Code == q.Trim().ToUpper());
        return (await query.OrderBy(s => s.Category).ThenBy(s => s.Name).Take(500).ToListAsync()).Select(s => s.ToDto()).ToList();
    }

    [HttpPost, Authorize(Policy = Policies.Masters)]
    public async Task<ServiceItemDto> Create(ServiceItemDto d)
    {
        var e = new ServiceItem();
        Apply(d, e);
        _db.ServiceItems.Add(e);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Service", e.Id, $"{e.Code} {e.Rate}");
        await _db.SaveChangesAsync();
        return await Get(e.Id);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Masters)]
    public async Task<ServiceItemDto> Update(int id, ServiceItemDto d)
    {
        var e = await _db.ServiceItems.Include(s => s.Tariffs).FirstOrDefaultAsync(s => s.Id == id) ?? throw new NotFoundException("Service");
        var oldRate = e.Rate;
        Apply(d, e);
        _audit.Log("Update", "Service", e.Id, $"{e.Code} rate {oldRate} -> {e.Rate}");
        await _db.SaveChangesAsync();
        return await Get(id);
    }

    private async Task<ServiceItemDto> Get(int id) =>
        (await _db.ServiceItems.AsNoTracking().Include(s => s.Department).Include(s => s.Tariffs).ThenInclude(t => t.PatientCategory)
            .FirstAsync(s => s.Id == id)).ToDto();

    private static void Apply(ServiceItemDto d, ServiceItem e)
    {
        if (string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Code and name are required.");
        if (d.Rate < 0 || d.TaxPercent is < 0 or > 28) throw new BusinessException("Check rate and tax %.");
        if (d.Tariffs.Any(t => t.Rate < 0)) throw new BusinessException("Tariff rates cannot be negative.");
        if (d.Tariffs.GroupBy(t => t.PatientCategoryId).Any(g => g.Count() > 1)) throw new BusinessException("Each category can have only one tariff.");
        e.Code = d.Code.Trim().ToUpper(); e.Name = d.Name.Trim(); e.Category = d.Category; e.DepartmentId = d.DepartmentId;
        e.Rate = d.Rate; e.TaxPercent = d.TaxPercent; e.HsnSac = d.HsnSac; e.DiscountAllowed = d.DiscountAllowed; e.IsActive = d.IsActive;
        e.Tariffs.Clear();
        foreach (var t in d.Tariffs) e.Tariffs.Add(new ServiceTariff { PatientCategoryId = t.PatientCategoryId, Rate = t.Rate });
    }
}

[ApiController, Route("api/audit"), Authorize(Roles = Roles.Admin)]
public class AuditController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IClock _clock;
    public AuditController(AppDbContext db, IClock clock) { _db = db; _clock = clock; }

    [HttpGet]
    public async Task<List<AuditLogDto>> List(DateOnly? date, string? user, string? entity, int take = 500)
    {
        var d = date ?? _clock.Today;
        var f = _clock.ToUtc(d.ToDateTime(TimeOnly.MinValue));
        var t = f.AddDays(1);
        var q = _db.AuditLogs.AsNoTracking().Where(a => a.Timestamp >= f && a.Timestamp < t);
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(a => a.Username == user);
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.Entity == entity);
        var list = await q.OrderByDescending(a => a.Id).Take(Math.Clamp(take, 1, 5000)).ToListAsync();
        return list.Select(a => new AuditLogDto
        {
            Id = a.Id, Timestamp = _clock.ToLocal(a.Timestamp), Username = a.Username, Action = a.Action,
            Entity = a.Entity, EntityId = a.EntityId, Details = a.Details
        }).ToList();
    }
}
