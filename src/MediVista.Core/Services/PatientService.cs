using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

public class PatientService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;

    public PatientService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock;
    }

    public async Task<PagedResult<PatientListItem>> SearchAsync(string? q, int page = 1, int pageSize = 25)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = _db.Patients.Include(p => p.PatientCategory).AsNoTracking().Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            var like = $"%{t}%";
            query = query.Where(p =>
                p.Uhid == t.ToUpper() ||
                EF.Functions.ILike(p.Phone, like) ||
                EF.Functions.ILike(p.FirstName + " " + (p.LastName ?? ""), like) ||
                (p.IdProofNumber != null && p.IdProofNumber == t));
        }
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var today = _clock.Today;
        return new PagedResult<PatientListItem>
        {
            Items = items.Select(p => p.ToListItem(today)).ToList(), Total = total, Page = page, PageSize = pageSize
        };
    }

    public async Task<PatientDto> GetAsync(int id)
    {
        var p = await _db.Patients.Include(x => x.PatientCategory).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NotFoundException("Patient");
        return p.ToDto(_clock.Today);
    }

    public async Task<PatientDto> GetByUhidAsync(string uhid)
    {
        var p = await _db.Patients.Include(x => x.PatientCategory).AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Uhid == uhid.Trim().ToUpper())
                ?? throw new NotFoundException("Patient");
        return p.ToDto(_clock.Today);
    }

    /// <summary>Patients with the same phone and similar name — shown before registering a new one.</summary>
    public async Task<List<PatientListItem>> FindDuplicatesAsync(string phone, string firstName)
    {
        var today = _clock.Today;
        var list = await _db.Patients.Include(p => p.PatientCategory).AsNoTracking()
            .Where(p => p.IsActive && p.Phone == phone.Trim() && EF.Functions.ILike(p.FirstName, firstName.Trim() + "%"))
            .Take(10).ToListAsync();
        return list.Select(p => p.ToListItem(today)).ToList();
    }

    public async Task<PatientDto> RegisterAsync(PatientDto dto)
    {
        Validate(dto);
        var settings = await _db.HospitalSettings.AsNoTracking().FirstOrDefaultAsync();
        var prefix = settings?.UhidPrefix ?? "MV";
        await EnsureCategory(dto.PatientCategoryId);

        var p = new Patient();
        Apply(dto, p);
        var n = await _numbers.NextAsync("UHID");
        p.Uhid = $"{prefix}{n:D7}";
        _db.Patients.Add(p);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Patient", p.Id, p.Uhid);
        await _db.SaveChangesAsync();
        return await GetAsync(p.Id);
    }

    public async Task<PatientDto> UpdateAsync(int id, PatientDto dto)
    {
        Validate(dto);
        var p = await _db.Patients.FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Patient");
        await EnsureCategory(dto.PatientCategoryId);
        Apply(dto, p);
        p.IsActive = dto.IsActive;
        _audit.Log("Update", "Patient", p.Id, p.Uhid);
        await _db.SaveChangesAsync();
        return await GetAsync(p.Id);
    }

    private async Task EnsureCategory(int categoryId)
    {
        if (!await _db.PatientCategories.AnyAsync(c => c.Id == categoryId && c.IsActive))
            throw new BusinessException("Select a valid patient category.");
    }

    private void Validate(PatientDto d)
    {
        if (string.IsNullOrWhiteSpace(d.FirstName)) throw new BusinessException("Patient name is required.");
        var digits = new string((d.Phone ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length < 10) throw new BusinessException("Enter a valid mobile number (10 digits).");
        if (d.DateOfBirth is null && d.AgeYears is null) throw new BusinessException("Enter date of birth or age.");
        if (d.DateOfBirth is { } dob && dob > _clock.Today) throw new BusinessException("Date of birth cannot be in the future.");
        if (d.AgeYears is < 0 or > 130) throw new BusinessException("Enter a valid age.");
    }

    private void Apply(PatientDto d, Patient p)
    {
        p.Title = d.Title?.Trim();
        p.FirstName = d.FirstName.Trim();
        p.LastName = d.LastName?.Trim();
        p.Gender = d.Gender;
        if (d.DateOfBirth is { } dob)
        {
            p.DateOfBirth = dob;
            p.IsDobEstimated = d.IsDobEstimated;
        }
        else if (d.AgeYears is { } age)
        {
            var today = _clock.Today;
            p.DateOfBirth = new DateOnly(today.Year - age, 7, 1);   // mid-year estimate
            p.IsDobEstimated = true;
        }
        p.BloodGroup = d.BloodGroup; p.MaritalStatus = d.MaritalStatus;
        p.Phone = d.Phone.Trim(); p.AltPhone = d.AltPhone; p.Email = d.Email;
        p.Address = d.Address; p.City = d.City; p.District = d.District; p.State = d.State;
        p.Pincode = d.Pincode; p.Nationality = d.Nationality; p.Occupation = d.Occupation;
        p.IdProofType = d.IdProofType; p.IdProofNumber = d.IdProofNumber;
        p.GuardianName = d.GuardianName; p.GuardianRelation = d.GuardianRelation;
        p.EmergencyContactName = d.EmergencyContactName; p.EmergencyContactPhone = d.EmergencyContactPhone;
        p.Allergies = d.Allergies; p.Notes = d.Notes; p.PatientCategoryId = d.PatientCategoryId;
        p.IsVip = d.IsVip; p.PreferredLanguage = d.PreferredLanguage; p.DietPreference = d.DietPreference;
    }

    public async Task<List<OpVisitDto>> VisitHistoryAsync(int patientId)
    {
        var visits = await _db.OpVisits.AsNoTracking()
            .Include(v => v.Patient).Include(v => v.Doctor).Include(v => v.Department).Include(v => v.Bill)
            .Where(v => v.PatientId == patientId).OrderByDescending(v => v.Id).Take(100).ToListAsync();
        return visits.Select(v => v.ToDto(_clock)).ToList();
    }
}
