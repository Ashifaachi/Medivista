using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>
/// Wards, beds and the in-patient journey: admit → (transfer) → discharge advice → final bill → discharge.
/// Bed and nursing charges are worked out by midnight census: each midnight is charged at the bed the
/// patient was in at that midnight; a stay with no midnight (day care) is charged one day.
/// </summary>
public partial class InpatientService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly BillingService _billing;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    /// <summary>An admission can be cancelled (wrong patient / not admitted after all) only this soon.</summary>
    public const int CancelWithinHours = 24;

    public InpatientService(AppDbContext db, NumberingService numbers, BillingService billing, AuditService audit, IClock clock, ICurrentUser user)
    {
        _db = db; _numbers = numbers; _billing = billing; _audit = audit; _clock = clock; _user = user;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ================================================================ masters

    public async Task<List<BedCategoryDto>> BedCategoriesAsync(bool includeInactive) =>
        (await _db.BedCategories.AsNoTracking().Where(c => includeInactive || c.IsActive).OrderBy(c => c.DailyRate).ToListAsync())
        .Select(ToDto).ToList();

    public async Task<BedCategoryDto> SaveBedCategoryAsync(int? id, BedCategoryDto d)
    {
        var code = Clean(d.Code)?.ToUpperInvariant() ?? throw new BusinessException("Enter the code.");
        var name = Clean(d.Name) ?? throw new BusinessException("Enter the name.");
        if (d.DailyRate < 0 || d.NursingRate < 0) throw new BusinessException("Rates cannot be negative.");
        if (await _db.BedCategories.AnyAsync(c => c.Code == code && c.Id != (id ?? 0))) throw new BusinessException($"Code {code} is already used.");
        BedCategory c;
        if (id is { } cid) c = await _db.BedCategories.FindAsync(cid) ?? throw new NotFoundException("Bed category");
        else _db.BedCategories.Add(c = new BedCategory());
        c.Code = code; c.Name = name; c.DailyRate = d.DailyRate; c.NursingRate = d.NursingRate; c.IsIntensive = d.IsIntensive; c.IsActive = d.IsActive;
        _audit.Log(id == null ? "Create" : "Update", "BedCategory", c.Id, $"{code} {d.DailyRate}+{d.NursingRate}");
        await _db.SaveChangesAsync();
        return ToDto(c);
    }

    public async Task<List<WardDto>> WardsAsync(bool includeInactive)
    {
        var wards = await _db.Wards.AsNoTracking().Include(w => w.Store).Include(w => w.Beds)
            .Where(w => includeInactive || w.IsActive).OrderBy(w => w.Name).ToListAsync();
        return wards.Select(w => new WardDto
        {
            Id = w.Id, Code = w.Code, Name = w.Name, Floor = w.Floor, StoreId = w.StoreId, StoreName = w.Store?.Name, IsActive = w.IsActive,
            Beds = w.Beds.Count(b => b.IsActive), Occupied = w.Beds.Count(b => b.IsActive && b.Status == BedStatus.Occupied)
        }).ToList();
    }

    public async Task<WardDto> SaveWardAsync(int? id, WardDto d)
    {
        var code = Clean(d.Code)?.ToUpperInvariant() ?? throw new BusinessException("Enter the ward code.");
        var name = Clean(d.Name) ?? throw new BusinessException("Enter the ward name.");
        if (await _db.Wards.AnyAsync(w => w.Code == code && w.Id != (id ?? 0))) throw new BusinessException($"Ward code {code} is already used.");
        if (d.StoreId is { } sid && !await _db.Stores.AnyAsync(s => s.Id == sid)) throw new NotFoundException("Store");
        Ward w;
        if (id is { } wid)
        {
            w = await _db.Wards.Include(x => x.Beds).FirstOrDefaultAsync(x => x.Id == wid) ?? throw new NotFoundException("Ward");
            if (w.IsActive && !d.IsActive && w.Beds.Any(b => b.Status == BedStatus.Occupied))
                throw new BusinessException("Patients are admitted in this ward. Move them before closing it.");
        }
        else _db.Wards.Add(w = new Ward());
        w.Code = code; w.Name = name; w.Floor = Clean(d.Floor); w.StoreId = d.StoreId; w.IsActive = d.IsActive;
        _audit.Log(id == null ? "Create" : "Update", "Ward", w.Id, code);
        await _db.SaveChangesAsync();
        return (await WardsAsync(true)).First(x => x.Id == w.Id);
    }

    public async Task<BedDto> SaveBedAsync(int? id, BedDto d)
    {
        var no = Clean(d.BedNo)?.ToUpperInvariant() ?? throw new BusinessException("Enter the bed number.");
        if (!await _db.Wards.AnyAsync(w => w.Id == d.WardId)) throw new NotFoundException("Ward");
        var cat = await _db.BedCategories.FindAsync(d.BedCategoryId) ?? throw new NotFoundException("Bed category");
        if (!cat.IsActive) throw new BusinessException($"Bed category '{cat.Name}' is inactive.");
        if (await _db.Beds.AnyAsync(b => b.WardId == d.WardId && b.BedNo == no && b.Id != (id ?? 0)))
            throw new BusinessException($"Bed {no} already exists in this ward.");
        Bed b;
        if (id is { } bid)
        {
            b = await _db.Beds.FindAsync(bid) ?? throw new NotFoundException("Bed");
            if (b.Status == BedStatus.Occupied && (b.WardId != d.WardId || !d.IsActive))
                throw new BusinessException("A patient is in this bed. Transfer the patient first.");
        }
        else _db.Beds.Add(b = new Bed { Status = BedStatus.Available });
        b.WardId = d.WardId; b.BedNo = no; b.RoomNo = Clean(d.RoomNo); b.BedCategoryId = cat.Id; b.IsActive = d.IsActive;
        _audit.Log(id == null ? "Create" : "Update", "Bed", b.Id, no);
        await _db.SaveChangesAsync();
        return (await BedBoardAsync(null, true)).First(x => x.Id == b.Id);
    }

    /// <summary>Housekeeping / nursing: bed cleaned and ready, or blocked (maintenance, isolation).</summary>
    public async Task<BedDto> SetBedStatusAsync(int id, BedStatusRequest r)
    {
        var b = await _db.Beds.FindAsync(id) ?? throw new NotFoundException("Bed");
        if (b.Status == BedStatus.Occupied) throw new BusinessException("A patient is in this bed.");
        if (r.Status == BedStatus.Occupied) throw new BusinessException("A bed becomes occupied only by admitting or transferring a patient.");
        if (r.Status == BedStatus.Blocked && string.IsNullOrWhiteSpace(r.Note)) throw new BusinessException("Enter why the bed is blocked.");
        b.Status = r.Status; b.StatusNote = Clean(r.Note);
        _audit.Log("BedStatus", "Bed", b.Id, $"{r.Status} {r.Note}");
        await _db.SaveChangesAsync();
        return (await BedBoardAsync(null, true)).First(x => x.Id == b.Id);
    }

    /// <summary>Every bed with its occupant: the bed board.</summary>
    public async Task<List<BedDto>> BedBoardAsync(int? wardId, bool includeInactive = false)
    {
        var beds = await _db.Beds.AsNoTracking().Include(b => b.Ward).Include(b => b.BedCategory)
            .Where(b => (wardId == null || b.WardId == wardId) && (includeInactive || (b.IsActive && b.Ward.IsActive)))
            .OrderBy(b => b.Ward.Name).ThenBy(b => b.BedNo.Length).ThenBy(b => b.BedNo).ToListAsync();
        var ids = beds.Select(b => b.Id).ToList();
        var open = await _db.Admissions.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor)
            .Where(a => ids.Contains(a.BedId) && (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised))
            .ToDictionaryAsync(a => a.BedId);
        return beds.Select(b =>
        {
            var a = open.GetValueOrDefault(b.Id);
            return new BedDto
            {
                Id = b.Id, WardId = b.WardId, WardName = b.Ward.Name, BedNo = b.BedNo, RoomNo = b.RoomNo, BedCategoryId = b.BedCategoryId,
                BedCategoryName = b.BedCategory.Name, DailyRate = b.BedCategory.DailyRate, Status = b.Status, StatusNote = b.StatusNote,
                IsActive = b.IsActive, AdmissionId = a?.Id, IpNo = a?.IpNo, PatientName = a?.Patient.FullName, Uhid = a?.Patient.Uhid,
                DoctorName = a?.Doctor.FullName, AdmittedAt = a == null ? null : _clock.ToLocal(a.AdmittedAt),
                DischargeAdvised = a?.Status == AdmissionStatus.DischargeAdvised
            };
        }).ToList();
    }

    // ================================================================ admission

    private IQueryable<Admission> Query() => _db.Admissions
        .Include(a => a.Patient).ThenInclude(p => p.PatientCategory)
        .Include(a => a.Doctor).Include(a => a.Department).Include(a => a.Package)
        .Include(a => a.Bed).ThenInclude(b => b.Ward)
        .Include(a => a.Stays).ThenInclude(s => s.Bed).ThenInclude(b => b.Ward)
        .Include(a => a.Stays).ThenInclude(s => s.BedCategory);

    public async Task<AdmissionDto> GetAsync(int id) =>
        await ToDtoAsync(await Query().AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(a => a.Id == id) ?? throw new NotFoundException("Admission"));

    public async Task<List<AdmissionDto>> ListAsync(bool currentOnly, DateOnly? from, DateOnly? to, string? q)
    {
        var query = Query().AsNoTracking().AsSplitQuery();
        if (currentOnly) query = query.Where(a => a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised);
        if (from is { } f) { var fu = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue)); query = query.Where(a => a.AdmittedAt >= fu); }
        if (to is { } t) { var tu = _clock.ToUtc(t.AddDays(1).ToDateTime(TimeOnly.MinValue)); query = query.Where(a => a.AdmittedAt < tu); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(a => EF.Functions.ILike(a.IpNo, like) || EF.Functions.ILike(a.Patient.Uhid, like) ||
                                     EF.Functions.ILike(a.Patient.FirstName + " " + a.Patient.LastName, like) || a.Patient.Phone.Contains(q.Trim()));
        }
        var list = await query.OrderByDescending(a => a.AdmittedAt).Take(500).ToListAsync();
        var result = new List<AdmissionDto>();
        foreach (var a in list) result.Add(await ToDtoAsync(a));
        return result;
    }

    /// <summary>The patient's current admission, if any.</summary>
    public async Task<AdmissionDto?> CurrentForPatientAsync(int patientId)
    {
        var id = await _db.Admissions.Where(a => a.PatientId == patientId &&
                (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised))
            .Select(a => (int?)a.Id).FirstOrDefaultAsync();
        return id == null ? null : await GetAsync(id.Value);
    }

    private async Task<Bed> LockBedAsync(int bedId)
    {
        var bed = await _db.Beds.FromSqlInterpolated($"SELECT *, xmin FROM \"Beds\" WHERE \"Id\" = {bedId} FOR UPDATE").FirstOrDefaultAsync()
                  ?? throw new NotFoundException("Bed");
        await _db.Entry(bed).Reference(b => b.Ward).LoadAsync();
        await _db.Entry(bed).Reference(b => b.BedCategory).LoadAsync();
        if (!bed.IsActive || !bed.Ward.IsActive) throw new BusinessException($"Bed {bed.BedNo} is not in use.");
        if (bed.Status != BedStatus.Available)
            throw new BusinessException($"Bed {bed.BedNo} in {bed.Ward.Name} is {bed.Status.ToString().ToLowerInvariant()}" +
                                        (bed.StatusNote == null ? "." : $" ({bed.StatusNote})."));
        return bed;
    }

    public Task<AdmissionDto> AdmitAsync(AdmitRequest r) => _db.InTransactionAsync(async () =>
    {
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == r.PatientId) ?? throw new NotFoundException("Patient");
        if (!patient.IsActive) throw new BusinessException("This patient record is inactive.");
        if (await _db.Admissions.AnyAsync(a => a.PatientId == patient.Id && (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised)))
            throw new BusinessException($"{patient.FullName} is already admitted.");
        var doctor = await _db.Doctors.FirstOrDefaultAsync(d => d.Id == r.DoctorId) ?? throw new NotFoundException("Doctor");
        if (!doctor.IsActive) throw new BusinessException($"Dr. {doctor.FullName} is inactive.");
        if (r.OpVisitId is { } vid && !await _db.OpVisits.AnyAsync(v => v.Id == vid && v.PatientId == patient.Id))
            throw new BusinessException("The OP visit does not belong to this patient.");
        if (string.IsNullOrWhiteSpace(r.AttendantName) || string.IsNullOrWhiteSpace(r.AttendantPhone))
            throw new BusinessException("Enter the attendant's name and phone number.");
        if (r.IsMlc && string.IsNullOrWhiteSpace(r.MlcNo)) throw new BusinessException("Enter the MLC number (police intimation) for a medico-legal case.");
        var bed = await LockBedAsync(r.BedId);

        var now = _clock.UtcNow;
        var a = new Admission
        {
            IpNo = $"IP{_clock.Now:yy}{await _numbers.NextAsync($"IP-{_clock.Now:yy}"):D6}", PatientId = patient.Id, Type = r.Type,
            Status = AdmissionStatus.Admitted, AdmittedAt = now, DoctorId = doctor.Id, DepartmentId = doctor.DepartmentId,
            OpVisitId = r.OpVisitId, BedId = bed.Id, ProvisionalDiagnosis = Clean(r.ProvisionalDiagnosis),
            AttendantName = Clean(r.AttendantName), AttendantPhone = Clean(r.AttendantPhone), AttendantRelation = Clean(r.AttendantRelation),
            IsMlc = r.IsMlc, MlcNo = r.IsMlc ? Clean(r.MlcNo) : null
        };
        a.Stays.Add(new BedStay { BedId = bed.Id, BedCategoryId = bed.BedCategoryId, FromAt = now, Reason = "Admission", By = _user.Username });
        bed.Status = BedStatus.Occupied; bed.StatusNote = null;
        _db.Admissions.Add(a);
        await _db.SaveChangesAsync();
        _audit.Log("Admit", "Admission", a.Id, $"{a.IpNo} {patient.Uhid} bed {bed.Ward.Code}/{bed.BedNo}");
        if (r.Advance is { Amount: > 0 } adv)
            await _billing.DepositAdvanceAsync(new AdvanceDepositRequest
            {
                PatientId = patient.Id, Amount = adv.Amount, Mode = adv.Mode, Reference = adv.Reference, Remarks = $"Admission advance {a.IpNo}"
            });
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    private async Task<Admission> OpenAdmissionAsync(int id)
    {
        var a = await _db.Admissions.FromSqlInterpolated($"SELECT *, xmin FROM \"Admissions\" WHERE \"Id\" = {id} FOR UPDATE").FirstOrDefaultAsync()
                ?? throw new NotFoundException("Admission");
        await _db.Entry(a).Collection(x => x.Stays).LoadAsync();
        await _db.Entry(a).Reference(x => x.Patient).LoadAsync();
        if (a.Status is AdmissionStatus.Discharged or AdmissionStatus.Cancelled)
            throw new BusinessException($"Admission {a.IpNo} is already {a.Status.ToString().ToLowerInvariant()}.");
        return a;
    }

    private async Task<bool> HasLiveFinalBillAsync(Admission a) =>
        a.FinalBillId is { } bid && await _db.Bills.AnyAsync(b => b.Id == bid && b.Status != BillStatus.Cancelled);

    public Task<AdmissionDto> TransferAsync(int id, TransferBedRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for the transfer.");
        var a = await OpenAdmissionAsync(id);
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is ready. Cancel it before moving the patient.");
        if (r.BedId == a.BedId) throw new BusinessException("The patient is already in this bed.");
        var bed = await LockBedAsync(r.BedId);
        var old = await _db.Beds.FirstAsync(b => b.Id == a.BedId);
        var now = _clock.UtcNow;
        var stay = a.Stays.Single(s => s.ToAt == null);
        stay.ToAt = now;
        a.Stays.Add(new BedStay { BedId = bed.Id, BedCategoryId = bed.BedCategoryId, FromAt = now, Reason = r.Reason.Trim(), By = _user.Username });
        old.Status = BedStatus.Cleaning;
        bed.Status = BedStatus.Occupied; bed.StatusNote = null;
        a.BedId = bed.Id;
        _audit.Log("TransferBed", "Admission", a.Id, $"{a.IpNo} {old.BedNo} → {bed.Ward.Code}/{bed.BedNo}: {r.Reason.Trim()}");
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    public Task<AdmissionDto> AdviseDischargeAsync(int id, DischargeAdviceRequest r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (a.Status == AdmissionStatus.DischargeAdvised) throw new BusinessException("Discharge is already advised.");
        a.Status = AdmissionStatus.DischargeAdvised;
        a.DischargeAdvisedAt = _clock.UtcNow;
        a.DischargeAdvisedBy = _user.Username;
        a.DischargeType = r.Type;
        a.DischargeNotes = Clean(r.Notes);
        _audit.Log("AdviseDischarge", "Admission", a.Id, $"{a.IpNo} {r.Type}");
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    /// <summary>Doctor changed their mind (patient not fit yet).</summary>
    public Task<AdmissionDto> RevokeDischargeAdviceAsync(int id) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (a.Status != AdmissionStatus.DischargeAdvised) throw new BusinessException("Discharge has not been advised.");
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is ready. Cancel it first.");
        a.Status = AdmissionStatus.Admitted;
        a.DischargeAdvisedAt = null; a.DischargeAdvisedBy = null; a.DischargeType = null;
        _audit.Log("RevokeDischargeAdvice", "Admission", a.Id, a.IpNo);
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    public Task<AdmissionDto> CancelAsync(int id, string? reason) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for cancelling the admission.");
        var a = await OpenAdmissionAsync(id);
        if (_clock.UtcNow - a.AdmittedAt > TimeSpan.FromHours(CancelWithinHours))
            throw new BusinessException($"An admission can be cancelled only within {CancelWithinHours} hours. Discharge the patient instead.");
        if (await _db.IpCharges.AnyAsync(c => c.AdmissionId == a.Id && !c.IsCancelled))
            throw new BusinessException("Charges are posted on this admission. Cancel them first.");
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("A final bill exists. Cancel it first.");
        var bed = await _db.Beds.FirstAsync(b => b.Id == a.BedId);
        bed.Status = BedStatus.Available;
        foreach (var s in a.Stays.Where(s => s.ToAt == null)) s.ToAt = _clock.UtcNow;
        a.Status = AdmissionStatus.Cancelled;
        a.CancelReason = reason.Trim();
        _audit.Log("CancelAdmission", "Admission", a.Id, $"{a.IpNo}: {reason.Trim()}");
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    // ================================================================ charges and bill

    public Task<IpChargeDto> AddChargeAsync(int id, IpChargeInput r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is ready. No more charges can be added.");
        if (r.Quantity <= 0) throw new BusinessException("Quantity must be more than zero.");
        var at = r.ChargedAt is { } c ? _clock.ToUtc(c) : _clock.UtcNow;
        if (at < a.AdmittedAt.AddMinutes(-5) || at > _clock.UtcNow.AddMinutes(5)) throw new BusinessException("The charge date must be during the admission.");
        if (r.DoctorId is { } did && !await _db.Doctors.AnyAsync(d => d.Id == did)) throw new NotFoundException("Doctor");
        var charge = new IpCharge { AdmissionId = a.Id, ChargedAt = at, Quantity = r.Quantity, DoctorId = r.DoctorId };
        if (r.ServiceItemId is { } sid)
        {
            var s = await _db.ServiceItems.Include(x => x.Tariffs).FirstOrDefaultAsync(x => x.Id == sid) ?? throw new NotFoundException("Service");
            if (!s.IsActive) throw new BusinessException($"Service '{s.Name}' is inactive.");
            if (s.Category == ServiceCategory.Room) throw new BusinessException("Bed charges are worked out automatically from the bed the patient is in.");
            charge.ServiceItemId = s.Id; charge.Description = Clean(r.Description) ?? s.Name; charge.Category = s.Category;
            charge.Rate = await _billing.ResolveRateAsync(s, a.Patient.PatientCategoryId); charge.TaxPercent = s.TaxPercent;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(r.Description) || r.Rate is null) throw new BusinessException("A manual charge needs a description and a rate.");
            if (!Policies.Allows(Policies.BillApproval, _user.Role)) throw new BusinessException("Only a Manager can post a charge that is not in the service list.");
            if (r.Rate < 0) throw new BusinessException("Rate cannot be negative.");
            charge.Description = r.Description.Trim(); charge.Category = r.Category ?? ServiceCategory.Miscellaneous; charge.Rate = r.Rate.Value;
        }
        _db.IpCharges.Add(charge);
        _audit.Log("IpCharge", "Admission", a.Id, $"{a.IpNo} {charge.Description} x{charge.Quantity} @ {charge.Rate}");
        await _db.SaveChangesAsync();
        return ToDto(charge, null);
    });

    public Task<IpChargeDto> CancelChargeAsync(int id, int chargeId, string? reason) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for removing the charge.");
        var a = await OpenAdmissionAsync(id);
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is ready. Cancel it first.");
        var c = await _db.IpCharges.FirstOrDefaultAsync(x => x.Id == chargeId && x.AdmissionId == id) ?? throw new NotFoundException("Charge");
        if (c.IsCancelled) throw new BusinessException("This charge is already removed.");
        if (c.CreatedBy != _user.Username && !Policies.Allows(Policies.BillApproval, _user.Role))
            throw new BusinessException("Only the person who posted it or a Manager can remove a charge.");
        if (c.OrderItemId is { } oi)
        {
            // a ward test: removing the charge cancels the test, but only before the sample is taken / scan is done
            var item = await _db.InvestigationOrderItems.FirstAsync(i => i.Id == oi);
            if (item.Status != OrderItemStatus.Billed) throw new BusinessException("The sample is already taken or the test is done, so the charge stays.");
            item.Status = OrderItemStatus.Cancelled; item.Remarks = "Cancelled: " + reason.Trim();
        }
        c.IsCancelled = true; c.CancelReason = reason.Trim();
        _audit.Log("IpChargeCancel", "Admission", a.Id, $"{a.IpNo} {c.Description}: {reason.Trim()}");
        await _db.SaveChangesAsync();
        return ToDto(c, null);
    });

    /// <summary>Bed and nursing days per bed category, by midnight census, up to <paramref name="until"/>.</summary>
    public List<(BedCategory Category, int Days)> BedDays(Admission a, DateTime until)
    {
        var stays = a.Stays.OrderBy(s => s.FromAt).ToList();
        var days = new List<(BedCategory, int)>();
        foreach (var s in stays)
        {
            var from = DateOnly.FromDateTime(_clock.ToLocal(s.FromAt));
            var to = DateOnly.FromDateTime(_clock.ToLocal(s.ToAt ?? until));
            var n = Math.Max(0, to.DayNumber - from.DayNumber);
            if (n > 0) days.Add((s.BedCategory, n));
        }
        // no midnight (day care, or discharged the same day): one day at the dearest bed used
        if (days.Count == 0 && stays.Count > 0) days.Add((stays.Select(s => s.BedCategory).OrderByDescending(c => c.DailyRate).First(), 1));
        return days.GroupBy(d => d.Item1.Id).Select(g => (g.First().Item1, g.Sum(x => x.Item2))).ToList();
    }

    private static decimal LineAmount(decimal qty, decimal rate, decimal tax) => Money.R(qty * rate) + Money.R(Money.R(qty * rate) * tax / 100m);

    public async Task<IpAccountDto> AccountAsync(int id)
    {
        var a = await _db.Admissions.AsNoTracking().Include(x => x.Stays).ThenInclude(s => s.BedCategory)
                    .FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Admission");
        var until = a.DischargedAt ?? _clock.UtcNow;
        var charges = await _db.IpCharges.AsNoTracking().Include(c => c.Doctor).Where(c => c.AdmissionId == id)
            .OrderBy(c => c.ChargedAt).ToListAsync();
        var pkg = a.PackageId is { } pid ? await _db.IpPackages.AsNoTracking().FirstAsync(p => p.Id == pid) : null;
        var list = new List<IpChargeDto>();
        var admittedLocal = _clock.ToLocal(a.AdmittedAt);
        if (pkg != null)
            list.Add(new IpChargeDto
            {
                Description = $"Package — {pkg.Name}", Category = ServiceCategory.Package, Quantity = 1, Rate = a.PackageAmount ?? pkg.Amount,
                Amount = a.PackageAmount ?? pkg.Amount, IsBedCharge = true, ChargedAt = admittedLocal
            });
        foreach (var line in BedLines(BedDays(a, until), pkg))
            list.Add(new IpChargeDto
            {
                Description = line.Description, Category = line.Category, Quantity = line.Quantity, Rate = line.Rate,
                Amount = line.InPackage ? 0 : Money.R(line.Quantity * line.Rate), IsBedCharge = true, InPackage = line.InPackage, ChargedAt = admittedLocal
            });
        foreach (var c in charges)
        {
            var dto = ToDto(c, c.Doctor?.FullName);
            if (pkg != null && !c.IsCancelled && Covers(pkg, c.Category, c.Description)) { dto.InPackage = true; dto.Amount = 0; }
            list.Add(dto);
        }
        return new IpAccountDto
        {
            Admission = await GetAsync(id), Charges = list,
            ChargesTotal = list.Where(c => !c.IsCancelled).Sum(c => c.Amount),
            AdvanceBalance = await _billing.GetAdvanceBalanceAsync(a.PatientId),
            PharmacyBills = await PharmacyBillsAsync(id)
        };
    }

    /// <summary>Pharmacy bills charged to the admission (not the final IP bill).</summary>
    public async Task<List<IpPharmacyBillDto>> PharmacyBillsAsync(int admissionId)
    {
        var bills = await _db.Bills.AsNoTracking().Include(b => b.Items)
            .Where(b => b.AdmissionId == admissionId && b.BillType == BillType.Pharmacy && b.Status == BillStatus.Finalized)
            .OrderBy(b => b.BillDate).ToListAsync();
        return bills.Select(b => new IpPharmacyBillDto
        {
            BillId = b.Id, BillNo = b.BillNo, BillDate = _clock.ToLocal(b.BillDate), Items = b.Items.Count, NetAmount = b.NetAmount,
            ReturnedAmount = b.ReturnedAmount, PaidAmount = b.PaidAmount - b.RefundedAmount, Balance = b.Balance,
            Medicines = b.Items.Where(i => i.Quantity > i.ReturnedQuantity).Select(i => i.Description).Distinct().ToList()
        }).ToList();
    }

    /// <summary>Final IP bill from the bed days and posted charges (patient category discount applies). Then payments are taken on it.</summary>
    public Task<BillDto> PrepareFinalBillAsync(int id, string? discountReason, List<BillItemInput>? discounts) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (a.Status != AdmissionStatus.DischargeAdvised) throw new BusinessException("The doctor must advise discharge before the final bill.");
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is already made.");
        foreach (var s in a.Stays) await _db.Entry(s).Reference(x => x.BedCategory).LoadAsync();
        var items = new List<BillItemInput>();
        var pkg = a.PackageId is { } pid ? await _db.IpPackages.FirstAsync(p => p.Id == pid) : null;
        if (pkg != null)
            items.Add(new BillItemInput { Description = $"Package — {pkg.Name}", Category = ServiceCategory.Package, Quantity = 1, Rate = a.PackageAmount ?? pkg.Amount });
        foreach (var line in BedLines(BedDays(a, _clock.UtcNow), pkg).Where(l => !l.InPackage))
            items.Add(new BillItemInput { Description = line.Description, Category = line.Category, Quantity = line.Quantity, Rate = line.Rate });
        var charges = (await _db.IpCharges.Where(c => c.AdmissionId == a.Id && !c.IsCancelled).OrderBy(c => c.ChargedAt).ToListAsync())
            .Where(c => pkg == null || !Covers(pkg, c.Category, c.Description)).ToList();
        // same service on the same rate is one line on the bill
        foreach (var g in charges.GroupBy(c => (c.ServiceItemId, c.Description, c.Rate, c.DoctorId, c.Category)))
            items.Add(new BillItemInput
            {
                ServiceItemId = g.Key.ServiceItemId, Description = g.Key.Description, Category = g.Key.Category, Quantity = g.Sum(c => c.Quantity),
                Rate = g.Key.Rate, DoctorId = g.Key.DoctorId
            });
        // optional discounts: matched by description
        foreach (var d in discounts ?? new())
        {
            var line = items.FirstOrDefault(i => i.Description == d.Description) ?? throw new BusinessException($"'{d.Description}' is not on the bill.");
            line.DiscountPercent = d.DiscountPercent; line.DiscountAmount = d.DiscountAmount;
        }
        var bill = await _billing.CreateEntityAsync(new CreateBillRequest
        {
            PatientId = a.PatientId, BillType = BillType.IP, Items = items, DiscountReason = discountReason, Finalize = true
        });
        bill.AdmissionId = a.Id;
        a.FinalBillId = bill.Id;
        _audit.Log("IpFinalBill", "Admission", a.Id, $"{a.IpNo} {bill.BillNo} {bill.NetAmount}");
        await _db.SaveChangesAsync();
        return await _billing.GetAsync(bill.Id);
    });

    public Task<AdmissionDto> DischargeAsync(int id, DischargeRequest r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (a.Status != AdmissionStatus.DischargeAdvised) throw new BusinessException("The doctor must advise discharge first.");
        var bill = a.FinalBillId is { } bid ? await _db.Bills.FirstOrDefaultAsync(b => b.Id == bid && b.Status != BillStatus.Cancelled) : null;
        if (bill == null) throw new BusinessException("Make the final bill first.");
        if (bill.Balance > 0)
        {
            if (string.IsNullOrWhiteSpace(r.CreditReason))
                throw new BusinessException($"₹ {bill.Balance:0.00} is still due on bill {bill.BillNo}. Take the payment, or a Manager can allow credit with a reason.");
            if (!Policies.Allows(Policies.BillApproval, _user.Role)) throw new BusinessException("Only a Manager can discharge with an amount due.");
            _audit.Log("DischargeOnCredit", "Admission", a.Id, $"{a.IpNo} due {bill.Balance}: {r.CreditReason.Trim()}");
        }
        var medDue = (await PharmacyBillsAsync(a.Id)).Where(b => b.Balance > 0).ToList();
        if (medDue.Count > 0)
        {
            var text = string.Join(", ", medDue.Select(b => $"{b.BillNo} ₹ {b.Balance:0.00}"));
            if (string.IsNullOrWhiteSpace(r.CreditReason))
                throw new BusinessException($"Pharmacy bills still due: {text}. Take the payment, or a Manager can allow credit with a reason.");
            if (!Policies.Allows(Policies.BillApproval, _user.Role)) throw new BusinessException("Only a Manager can discharge with an amount due.");
            _audit.Log("DischargeOnCredit", "Admission", a.Id, $"{a.IpNo} pharmacy due {text}: {r.CreditReason.Trim()}");
        }
        var now = _clock.UtcNow;
        foreach (var s in a.Stays.Where(s => s.ToAt == null)) s.ToAt = now;
        var bed = await _db.Beds.FirstAsync(b => b.Id == a.BedId);
        bed.Status = BedStatus.Cleaning; bed.StatusNote = null;
        a.Status = AdmissionStatus.Discharged;
        a.DischargedAt = now;
        a.DischargeType = r.Type;
        if (!string.IsNullOrWhiteSpace(r.Notes)) a.DischargeNotes = r.Notes.Trim();
        _audit.Log("Discharge", "Admission", a.Id, $"{a.IpNo} {r.Type}");
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    // ================================================================ mapping

    private static BedCategoryDto ToDto(BedCategory c) => new()
    {
        Id = c.Id, Code = c.Code, Name = c.Name, DailyRate = c.DailyRate, NursingRate = c.NursingRate, IsIntensive = c.IsIntensive, IsActive = c.IsActive
    };

    private IpChargeDto ToDto(IpCharge c, string? doctor) => new()
    {
        Id = c.Id, ChargedAt = _clock.ToLocal(c.ChargedAt), ServiceItemId = c.ServiceItemId, Description = c.Description, Category = c.Category,
        DoctorName = doctor, Quantity = c.Quantity, Rate = c.Rate, TaxPercent = c.TaxPercent, Amount = LineAmount(c.Quantity, c.Rate, c.TaxPercent),
        IsCancelled = c.IsCancelled, CancelReason = c.CancelReason, CreatedBy = c.CreatedBy
    };

    private static string BedText(Bed b) => $"{b.Ward?.Name} · Bed {b.BedNo}{(string.IsNullOrEmpty(b.RoomNo) ? "" : $" (Room {b.RoomNo})")}";

    private async Task<AdmissionDto> ToDtoAsync(Admission a)
    {
        var until = a.DischargedAt ?? (a.Status == AdmissionStatus.Cancelled ? a.Stays.Max(s => s.ToAt) ?? a.AdmittedAt : _clock.UtcNow);
        var billNo = a.FinalBillId is { } bid ? await _db.Bills.Where(b => b.Id == bid).Select(b => b.BillNo).FirstOrDefaultAsync() : null;
        var stays = a.Stays.OrderBy(s => s.FromAt).ToList();
        return new AdmissionDto
        {
            Id = a.Id, IpNo = a.IpNo, PatientId = a.PatientId, PatientName = a.Patient.FullName, Uhid = a.Patient.Uhid,
            AgeText = Mapping.AgeText(a.Patient.DateOfBirth, _clock.Today), Gender = a.Patient.Gender, Phone = a.Patient.Phone,
            PatientCategoryName = a.Patient.PatientCategory?.Name ?? "", Type = a.Type, Status = a.Status, AdmittedAt = _clock.ToLocal(a.AdmittedAt),
            DoctorId = a.DoctorId, DoctorName = a.Doctor.FullName, DepartmentName = a.Department.Name, BedId = a.BedId, BedText = BedText(a.Bed),
            ProvisionalDiagnosis = a.ProvisionalDiagnosis, AttendantName = a.AttendantName, AttendantPhone = a.AttendantPhone,
            AttendantRelation = a.AttendantRelation, IsMlc = a.IsMlc, MlcNo = a.MlcNo,
            DischargeAdvisedAt = a.DischargeAdvisedAt == null ? null : _clock.ToLocal(a.DischargeAdvisedAt.Value), DischargeAdvisedBy = a.DischargeAdvisedBy,
            DischargedAt = a.DischargedAt == null ? null : _clock.ToLocal(a.DischargedAt.Value), DischargeType = a.DischargeType,
            DischargeNotes = a.DischargeNotes, FinalBillId = a.FinalBillId, FinalBillNo = billNo, CancelReason = a.CancelReason,
            DaysAdmitted = Math.Max(1, DateOnly.FromDateTime(_clock.ToLocal(until)).DayNumber - DateOnly.FromDateTime(_clock.ToLocal(a.AdmittedAt)).DayNumber),
            CreatedBy = a.CreatedBy, PackageId = a.PackageId, PackageName = a.Package?.Name, PackageAmount = a.PackageAmount, PackageNote = a.PackageNote,
            Stays = stays.Select(s => new BedStayDto
            {
                BedText = BedText(s.Bed), BedCategoryName = s.BedCategory?.Name ?? "", FromAt = _clock.ToLocal(s.FromAt),
                ToAt = s.ToAt == null ? null : _clock.ToLocal(s.ToAt.Value), Reason = s.Reason,
                Days = Math.Max(0, DateOnly.FromDateTime(_clock.ToLocal(s.ToAt ?? until)).DayNumber - DateOnly.FromDateTime(_clock.ToLocal(s.FromAt)).DayNumber)
            }).ToList()
        };
    }
}
