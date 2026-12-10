using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Patient clinical record: allergies, problem list, drug master and prescription safety checks.</summary>
public class EmrService
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    public EmrService(AppDbContext db, AuditService audit, IClock clock, ICurrentUser user)
    {
        _db = db; _audit = audit; _clock = clock; _user = user;
    }

    public async Task<PatientEmrDto> GetSummaryAsync(int patientId, int? excludeVisitId = null)
    {
        var patient = await _db.Patients.AsNoTracking().Where(p => p.Id == patientId).Select(p => new { p.Allergies }).FirstOrDefaultAsync()
                      ?? throw new NotFoundException("Patient");
        var allergies = await _db.PatientAllergies.AsNoTracking().Where(a => a.PatientId == patientId && a.IsActive)
            .OrderByDescending(a => a.Severity).ThenBy(a => a.Allergen).ToListAsync();
        var problems = await _db.PatientProblems.AsNoTracking().Where(p => p.PatientId == patientId)
            .OrderBy(p => p.IsResolved).ThenBy(p => p.Problem).ToListAsync();
        var visits = await _db.OpVisits.AsNoTracking().Include(v => v.Doctor)
            .Where(v => v.PatientId == patientId && v.Status == VisitStatus.Completed && v.Id != excludeVisitId)
            .OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.Id).Take(5).ToListAsync();
        var ids = visits.Select(v => v.Id).ToList();
        var rx = await _db.PrescriptionItems.AsNoTracking().Where(p => ids.Contains(p.OpVisitId)).OrderBy(p => p.SortOrder).ToListAsync();
        return new PatientEmrDto
        {
            PatientId = patientId,
            AllergyNote = string.IsNullOrWhiteSpace(patient.Allergies) || IsNoAllergyText(patient.Allergies) ? null : patient.Allergies.Trim(),
            Allergies = allergies.Select(ToDto).ToList(),
            Problems = problems.Select(ToDto).ToList(),
            PastVisits = visits.Select(v => new PastVisitDto
            {
                OpVisitId = v.Id, VisitNo = v.VisitNo, VisitDate = v.VisitDate, DoctorName = v.Doctor.FullName, Diagnosis = v.Diagnosis,
                Prescription = rx.Where(r => r.OpVisitId == v.Id).Select(ToDto).ToList()
            }).ToList()
        };
    }

    // ---------- allergies ----------

    public async Task<AllergyDto> SaveAllergyAsync(int patientId, int? id, AllergyDto d)
    {
        var allergen = d.Allergen?.Trim();
        if (string.IsNullOrEmpty(allergen)) throw new BusinessException("Enter what the patient is allergic to.");
        if (allergen.Equals("NKDA", StringComparison.OrdinalIgnoreCase) || allergen.StartsWith("no known", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException("Only record real allergies. 'No known allergy' is shown when the list is empty.");
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId)) throw new NotFoundException("Patient");
        PatientAllergy a;
        if (id is { } aid)
        {
            a = await _db.PatientAllergies.FirstOrDefaultAsync(x => x.Id == aid && x.PatientId == patientId) ?? throw new NotFoundException("Allergy");
        }
        else
        {
            if (await _db.PatientAllergies.AnyAsync(x => x.PatientId == patientId && x.IsActive && x.Allergen.ToLower() == allergen.ToLower()))
                throw new BusinessException($"'{allergen}' is already in the allergy list.");
            a = new PatientAllergy { PatientId = patientId };
            _db.PatientAllergies.Add(a);
        }
        a.Allergen = allergen; a.Type = d.Type; a.Reaction = d.Reaction?.Trim(); a.Severity = d.Severity; a.IsActive = id == null || d.IsActive;
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Add" : (a.IsActive ? "Update" : "Remove"), "Allergy", a.Id, $"patient {patientId}: {allergen}");
        await _db.SaveChangesAsync();
        return ToDto(a);
    }

    // ---------- problem list ----------

    public async Task<ProblemDto> SaveProblemAsync(int patientId, int? id, ProblemDto d)
    {
        var text = d.Problem?.Trim();
        if (string.IsNullOrEmpty(text)) throw new BusinessException("Enter the problem / diagnosis.");
        if (d.OnsetDate is { } onset && onset > _clock.Today) throw new BusinessException("Onset date cannot be in the future.");
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId)) throw new NotFoundException("Patient");
        PatientProblem p;
        if (id is { } pid)
            p = await _db.PatientProblems.FirstOrDefaultAsync(x => x.Id == pid && x.PatientId == patientId) ?? throw new NotFoundException("Problem");
        else
        {
            p = new PatientProblem { PatientId = patientId };
            _db.PatientProblems.Add(p);
        }
        p.Problem = text; p.IcdCode = string.IsNullOrWhiteSpace(d.IcdCode) ? null : d.IcdCode.Trim().ToUpperInvariant();
        p.OnsetDate = d.OnsetDate; p.Notes = d.Notes?.Trim();
        if (d.IsResolved && !p.IsResolved) p.ResolvedOn = d.ResolvedOn ?? _clock.Today;
        if (!d.IsResolved) p.ResolvedOn = null;
        p.IsResolved = d.IsResolved;
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Add" : "Update", "Problem", p.Id, $"patient {patientId}: {text}{(p.IsResolved ? " (resolved)" : "")}");
        await _db.SaveChangesAsync();
        return ToDto(p);
    }

    // ---------- drug master ----------

    public async Task<List<DrugDto>> ListDrugsAsync(string? q, bool includeInactive = false, int take = 50)
    {
        var query = _db.Drugs.AsNoTracking();
        if (!includeInactive) query = query.Where(d => d.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(d => EF.Functions.ILike(d.Name, like) || (d.GenericName != null && EF.Functions.ILike(d.GenericName, like)));
        }
        return (await query.OrderBy(d => d.Name).Take(Math.Clamp(take, 1, 500)).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<DrugDto> SaveDrugAsync(int? id, DrugDto d)
    {
        var name = d.Name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new BusinessException("Enter the drug name.");
        if (await _db.Drugs.AnyAsync(x => x.Id != id && x.Name.ToLower() == name.ToLower()))
            throw new BusinessException($"A drug named '{name}' already exists.");
        Drug drug;
        if (id is { } did) drug = await _db.Drugs.FindAsync(did) ?? throw new NotFoundException("Drug");
        else { drug = new Drug(); _db.Drugs.Add(drug); }
        drug.Name = name; drug.GenericName = d.GenericName?.Trim(); drug.Form = d.Form?.Trim(); drug.Strength = d.Strength?.Trim();
        drug.DefaultDose = d.DefaultDose?.Trim(); drug.DefaultFrequency = d.DefaultFrequency?.Trim(); drug.DefaultDuration = d.DefaultDuration?.Trim();
        drug.Route = d.Route?.Trim(); drug.IsActive = d.IsActive;
        if (d.GstPercent is not (0 or 5 or 12 or 18 or 28)) throw new BusinessException("GST must be 0, 5, 12, 18 or 28 %.");
        if (d.ReorderLevel < 0) throw new BusinessException("Reorder level cannot be negative.");
        drug.Manufacturer = d.Manufacturer?.Trim(); drug.Schedule = d.Schedule; drug.HsnCode = d.HsnCode?.Trim();
        drug.GstPercent = d.GstPercent; drug.Unit = string.IsNullOrWhiteSpace(d.Unit) ? "Unit" : d.Unit.Trim();
        drug.ReorderLevel = d.ReorderLevel; drug.IsConsumable = d.IsConsumable;
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : "Update", "Drug", drug.Id, name);
        await _db.SaveChangesAsync();
        return ToDto(drug);
    }

    // ---------- prescription ----------

    public async Task<List<PrescriptionItemDto>> GetPrescriptionAsync(int opVisitId) =>
        (await _db.PrescriptionItems.AsNoTracking().Where(p => p.OpVisitId == opVisitId).OrderBy(p => p.SortOrder).ToListAsync())
        .Select(ToDto).ToList();

    /// <summary>
    /// Replaces the visit's prescription. Drug lines that match an active allergy are refused
    /// unless the doctor confirms (allergyOverride), and the override is written to the audit log.
    /// Call inside the caller's transaction / SaveChanges.
    /// </summary>
    public async Task ReplacePrescriptionAsync(OpVisit visit, List<PrescriptionItemDto> items, bool allergyOverride)
    {
        var lines = items.Where(i => !string.IsNullOrWhiteSpace(i.DrugName) || i.DrugId != null).ToList();
        if (lines.Count > 40) throw new BusinessException("A prescription can have at most 40 medicines.");
        var drugIds = lines.Where(l => l.DrugId != null).Select(l => l.DrugId!.Value).Distinct().ToList();
        var drugs = await _db.Drugs.Where(d => drugIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        foreach (var l in lines)
            if (l.DrugId is { } did && !drugs.ContainsKey(did)) throw new BusinessException("A medicine in the prescription is not in the drug master.");

        var conflicts = await AllergyConflictsAsync(visit.PatientId,
            lines.Select(l => (l.DrugName, l.DrugId is { } x ? drugs[x].GenericName : null)));
        if (conflicts.Count > 0 && !allergyOverride)
            throw new BusinessException("ALLERGY WARNING: " + string.Join("; ", conflicts) + ". Change the medicine, or confirm to prescribe anyway.");

        var old = await _db.PrescriptionItems.Where(p => p.OpVisitId == visit.Id).ToListAsync();
        _db.PrescriptionItems.RemoveRange(old);
        var order = 0;
        foreach (var l in lines)
        {
            var drug = l.DrugId is { } did ? drugs[did] : null;
            var name = string.IsNullOrWhiteSpace(l.DrugName) ? drug!.Name : l.DrugName.Trim();
            _db.PrescriptionItems.Add(new PrescriptionItem
            {
                OpVisitId = visit.Id, DrugId = drug?.Id, DrugName = Cut(name, 160)!,
                Dose = Cut(l.Dose, 60), Frequency = Cut(l.Frequency, 40), Duration = Cut(l.Duration, 40),
                Route = Cut(l.Route, 30), Instructions = Cut(l.Instructions, 200), SortOrder = ++order
            });
        }
        if (conflicts.Count > 0)
            _audit.Log("AllergyOverride", "OpVisit", visit.Id, string.Join("; ", conflicts));
    }

    /// <summary>Text matches between the patient's active allergies and the drug names / generics.</summary>
    public async Task<List<string>> AllergyConflictsAsync(int patientId, IEnumerable<(string? Name, string? Generic)> drugs)
    {
        var allergies = await _db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.IsActive && a.Type != AllergyType.Food).ToListAsync();
        // the free-text allergy note on the registration form counts too
        var note = await _db.Patients.Where(p => p.Id == patientId).Select(p => p.Allergies).FirstOrDefaultAsync();
        foreach (var part in (note ?? "").Split(',', ';', '/', '\n').Select(x => x.Trim()).Where(x => x.Length >= 3))
            if (!IsNoAllergyText(part))
                allergies.Add(new PatientAllergy { Allergen = part, Type = AllergyType.Drug });
        var found = new List<string>();
        if (allergies.Count == 0) return found;
        foreach (var (name, generic) in drugs)
        {
            var drugText = $"{name} {generic}".ToLowerInvariant();
            foreach (var a in allergies)
                if (Matches(a.Allergen, drugText))
                    found.Add($"{name} — patient is allergic to {a.Allergen}{(string.IsNullOrWhiteSpace(a.Reaction) ? "" : " (" + a.Reaction + ")")}");
        }
        return found.Distinct().ToList();
    }

    /// <summary>Drug classes written as allergies, and the name parts that belong to them.</summary>
    private static readonly Dictionary<string, string[]> DrugClasses = new()
    {
        ["penicillin"] = new[] { "penicillin", "cillin", "penem" },
        ["sulfa"] = new[] { "sulfa", "sulpha", "sulfo", "cotrimoxazole", "co-trimoxazole" },
        ["sulpha"] = new[] { "sulfa", "sulpha", "sulfo", "cotrimoxazole", "co-trimoxazole" },
        ["cephalosporin"] = new[] { "cef", "ceph" },
        ["nsaid"] = new[] { "ibuprofen", "diclofenac", "aspirin", "naproxen", "aceclofenac", "mefenamic", "ketorolac", "piroxicam", "etoricoxib", "nimesulide" },
        ["aspirin"] = new[] { "aspirin", "acetylsalicylic" },
        ["quinolone"] = new[] { "floxacin" },
        ["fluoroquinolone"] = new[] { "floxacin" },
        ["macrolide"] = new[] { "azithromycin", "erythromycin", "clarithromycin", "roxithromycin" },
        ["tetracycline"] = new[] { "cycline" },
        ["statin"] = new[] { "statin" },
    };

    private static readonly HashSet<string> NoiseWords = new() { "drug", "drugs", "allergy", "allergic", "tablet", "tablets", "group", "class", "and", "with", "injection" };

    internal static bool Matches(string allergen, string drugText)
    {
        var a = allergen.Trim().ToLowerInvariant();
        if (a.Length < 3) return false;
        if (drugText.Contains(a)) return true;
        var words = a.Split(new[] { ' ', '-', '(', ')', '.' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && !NoiseWords.Contains(w)).ToList();
        foreach (var w in words.Append(a))
        {
            var key = w.TrimEnd('s');
            if (DrugClasses.TryGetValue(key, out var parts) && parts.Any(drugText.Contains)) return true;
            if (w != a && w.Length >= 5 && drugText.Contains(w)) return true;
        }
        // "sulfa" written as an allergy should catch "sulfamethoxazole"
        return words.Count > 0 && words.Any(w => w.Length >= 5 && drugText.Split(' ', '+').Any(t => t.Trim().StartsWith(w)));
    }

    // ---------- prescription templates ----------

    private async Task<int?> OwnDoctorIdAsync() =>
        await _db.Doctors.Where(d => d.UserId == _user.UserId).Select(d => (int?)d.Id).FirstOrDefaultAsync();

    /// <summary>The current doctor's own templates plus the shared ones. Admin sees all.</summary>
    public async Task<List<PrescriptionTemplateDto>> ListTemplatesAsync()
    {
        var own = await OwnDoctorIdAsync();
        var q = _db.PrescriptionTemplates.AsNoTracking().Include(t => t.Doctor).Where(t => t.IsActive);
        if (_user.Role != Roles.Admin) q = q.Where(t => t.DoctorId == null || t.DoctorId == own);
        return (await q.OrderBy(t => t.DoctorId == null).ThenBy(t => t.Name).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<PrescriptionTemplateDto> SaveTemplateAsync(int? id, PrescriptionTemplateDto d)
    {
        var name = d.Name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new BusinessException("Give the template a name (e.g. 'Viral fever - adult').");
        var items = d.Items.Where(i => !string.IsNullOrWhiteSpace(i.DrugName)).ToList();
        if (items.Count == 0 && d.IsActive) throw new BusinessException("Add at least one medicine to the template.");
        var own = await OwnDoctorIdAsync();
        if (d.IsShared && _user.Role != Roles.Admin) throw new BusinessException("Only Admin can create templates shared with all doctors.");
        if (!d.IsShared && own == null) throw new BusinessException("Your login is not linked to a doctor. Ask Admin to mark it as shared.");
        PrescriptionTemplate t;
        if (id is { } tid)
        {
            t = await _db.PrescriptionTemplates.FindAsync(tid) ?? throw new NotFoundException("Template");
            if (_user.Role != Roles.Admin && t.DoctorId != own) throw new BusinessException("You can only change your own templates.");
        }
        else
        {
            t = new PrescriptionTemplate();
            _db.PrescriptionTemplates.Add(t);
        }
        var doctorId = d.IsShared ? null : (id == null ? own : t.DoctorId ?? own);
        if (await _db.PrescriptionTemplates.AnyAsync(x => x.Id != t.Id && x.IsActive && x.DoctorId == doctorId && x.Name.ToLower() == name.ToLower()))
            throw new BusinessException($"A template named '{name}' already exists.");
        t.Name = name; t.DoctorId = doctorId; t.Advice = Cut(d.Advice, 2000); t.IsActive = d.IsActive;
        t.ItemsJson = System.Text.Json.JsonSerializer.Serialize(items);
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : (t.IsActive ? "Update" : "Delete"), "RxTemplate", t.Id, name);
        await _db.SaveChangesAsync();
        await _db.Entry(t).Reference(x => x.Doctor).LoadAsync();
        return ToDto(t);
    }

    private static PrescriptionTemplateDto ToDto(PrescriptionTemplate t) => new()
    {
        Id = t.Id, Name = t.Name, IsShared = t.DoctorId == null, OwnerName = t.Doctor?.FullName, Advice = t.Advice, IsActive = t.IsActive,
        Items = System.Text.Json.JsonSerializer.Deserialize<List<PrescriptionItemDto>>(t.ItemsJson) ?? new()
    };

    private static bool IsNoAllergyText(string s)
    {
        var t = s.Trim().ToLowerInvariant();
        return t is "nil" or "none" or "nkda" or "nka" or "no" or "na" or "n/a" || t.StartsWith("no known") || t.StartsWith("no allerg") || t.StartsWith("not known");
    }

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : (s.Trim().Length <= max ? s.Trim() : s.Trim()[..max]);

    private AllergyDto ToDto(PatientAllergy a) => new()
    {
        Id = a.Id, PatientId = a.PatientId, Type = a.Type, Allergen = a.Allergen, Reaction = a.Reaction, Severity = a.Severity,
        IsActive = a.IsActive, NotedBy = a.CreatedBy, NotedAt = _clock.ToLocal(a.CreatedAt)
    };

    private static ProblemDto ToDto(PatientProblem p) => new()
    {
        Id = p.Id, PatientId = p.PatientId, Problem = p.Problem, IcdCode = p.IcdCode, OnsetDate = p.OnsetDate,
        IsResolved = p.IsResolved, ResolvedOn = p.ResolvedOn, Notes = p.Notes
    };

    private static DrugDto ToDto(Drug d) => new()
    {
        Id = d.Id, Name = d.Name, GenericName = d.GenericName, Form = d.Form, Strength = d.Strength, DefaultDose = d.DefaultDose,
        DefaultFrequency = d.DefaultFrequency, DefaultDuration = d.DefaultDuration, Route = d.Route, IsActive = d.IsActive,
        Manufacturer = d.Manufacturer, Schedule = d.Schedule, HsnCode = d.HsnCode, GstPercent = d.GstPercent, Unit = d.Unit,
        ReorderLevel = d.ReorderLevel, IsConsumable = d.IsConsumable
    };

    private static PrescriptionItemDto ToDto(PrescriptionItem p) => new()
    {
        DrugId = p.DrugId, DrugName = p.DrugName, Dose = p.Dose, Frequency = p.Frequency, Duration = p.Duration,
        Route = p.Route, Instructions = p.Instructions
    };
}
