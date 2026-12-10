using MediVista.Core.Data;
using MediVista.Core.Infrastructure;
using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Fixed-price packages: the master list, putting one on an admission, and what it covers on the bill.</summary>
public partial class InpatientService
{
    /// <summary>Implants are always billed on top of a package (posted by the OT as "Implant: ...").</summary>
    public const string ImplantPrefix = "Implant:";

    public record BedLine(string Description, ServiceCategory Category, int Quantity, decimal Rate, bool InPackage);

    public async Task<List<IpPackageDto>> PackagesAsync(bool includeInactive) =>
        (await _db.IpPackages.AsNoTracking().Where(p => includeInactive || p.IsActive).OrderBy(p => p.Name).ToListAsync()).Select(ToDto).ToList();

    public async Task<IpPackageDto> SavePackageAsync(int? id, IpPackageDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Enter the package code and name.");
        if (d.Amount <= 0) throw new BusinessException("Enter the package price.");
        if (d.StayDays < 0 || d.StayDays > 60) throw new BusinessException("Days included must be between 0 and 60.");
        var code = d.Code.Trim().ToUpper();
        if (await _db.IpPackages.AnyAsync(p => p.Code == code && p.Id != (id ?? 0))) throw new BusinessException($"Package code {code} is already used.");
        var p = id is { } i ? await _db.IpPackages.FirstOrDefaultAsync(x => x.Id == i) ?? throw new NotFoundException("Package") : new IpPackage();
        p.Code = code; p.Name = d.Name.Trim(); p.Amount = d.Amount; p.StayDays = d.StayDays;
        p.IncludesConsultation = d.IncludesConsultation; p.IncludesProcedures = d.IncludesProcedures;
        p.IncludesLab = d.IncludesLab; p.IncludesRadiology = d.IncludesRadiology; p.Notes = Clean(d.Notes); p.IsActive = d.IsActive;
        if (id == null) _db.IpPackages.Add(p);
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : "Update", "IpPackage", p.Id, $"{p.Code} {p.Name} {p.Amount}");
        await _db.SaveChangesAsync();
        return ToDto(p);
    }

    /// <summary>Put a package on the admission, change its price, or take it off (PackageId null).</summary>
    public Task<AdmissionDto> SetPackageAsync(int id, IpPackageRequest r) => _db.InTransactionAsync(async () =>
    {
        var a = await OpenAdmissionAsync(id);
        if (await HasLiveFinalBillAsync(a)) throw new BusinessException("The final bill is ready. Cancel it before changing the package.");
        if (r.PackageId is not { } pid)
        {
            if (a.PackageId == null) throw new BusinessException("No package is set on this admission.");
            if (string.IsNullOrWhiteSpace(r.Note)) throw new BusinessException("Enter why the package is being removed.");
            _audit.Log("IpPackageRemove", "Admission", a.Id, $"{a.IpNo}: {r.Note.Trim()}");
            a.PackageId = null; a.PackageAmount = null; a.PackageBy = null; a.PackageNote = null;
        }
        else
        {
            var p = await _db.IpPackages.FirstOrDefaultAsync(x => x.Id == pid) ?? throw new NotFoundException("Package");
            if (!p.IsActive) throw new BusinessException($"Package '{p.Name}' is inactive.");
            var amount = r.Amount ?? p.Amount;
            if (amount < 0) throw new BusinessException("The package price cannot be negative.");
            if (amount != p.Amount)
            {
                if (!Policies.Allows(Policies.BillApproval, _user.Role)) throw new BusinessException("Only a Manager can change the package price.");
                if (string.IsNullOrWhiteSpace(r.Note)) throw new BusinessException("Enter why the package price is different from the list price.");
            }
            a.PackageId = p.Id; a.PackageAmount = amount; a.PackageBy = _user.Username; a.PackageNote = Clean(r.Note);
            _audit.Log("IpPackage", "Admission", a.Id, $"{a.IpNo} {p.Code} ₹ {amount}{(amount != p.Amount ? $" (list ₹ {p.Amount}): {r.Note!.Trim()}" : "")}");
        }
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    });

    /// <summary>Whether a posted charge is inside the package price.</summary>
    public static bool Covers(IpPackage p, ServiceCategory category, string description) =>
        !description.StartsWith(ImplantPrefix, StringComparison.OrdinalIgnoreCase) && category switch
        {
            ServiceCategory.Consultation => p.IncludesConsultation,
            ServiceCategory.Procedure => p.IncludesProcedures,
            ServiceCategory.Laboratory => p.IncludesLab,
            ServiceCategory.Radiology => p.IncludesRadiology,
            _ => false
        };

    /// <summary>Bed and nursing lines; with a package, the first <see cref="IpPackage.StayDays"/> days are inside it and the rest are extra.</summary>
    public static List<BedLine> BedLines(List<(BedCategory Category, int Days)> bedDays, IpPackage? p)
    {
        var lines = new List<BedLine>();
        var left = p?.StayDays ?? 0;
        foreach (var (cat, days) in bedDays)
        {
            var covered = p == null ? 0 : Math.Min(days, left);
            left -= covered;
            void Add(int n, bool inPkg)
            {
                if (n <= 0) return;
                var tag = p == null ? "" : inPkg ? " (in package)" : " (beyond package)";
                lines.Add(new BedLine($"Bed charges — {cat.Name}{tag}", ServiceCategory.Room, n, cat.DailyRate, inPkg));
                if (cat.NursingRate > 0) lines.Add(new BedLine($"Nursing charges — {cat.Name}{tag}", ServiceCategory.Nursing, n, cat.NursingRate, inPkg));
            }
            Add(covered, true);
            Add(days - covered, false);
        }
        return lines;
    }

    private static IpPackageDto ToDto(IpPackage p) => new()
    {
        Id = p.Id, Code = p.Code, Name = p.Name, Amount = p.Amount, StayDays = p.StayDays, IncludesConsultation = p.IncludesConsultation,
        IncludesProcedures = p.IncludesProcedures, IncludesLab = p.IncludesLab, IncludesRadiology = p.IncludesRadiology, Notes = p.Notes, IsActive = p.IsActive
    };
}
