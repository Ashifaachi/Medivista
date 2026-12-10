using MediVista.Core.Data;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

public class ReportService
{
    private readonly AppDbContext _db;
    private readonly IClock _clock;

    public ReportService(AppDbContext db, IClock clock) { _db = db; _clock = clock; }

    private (DateTime fromUtc, DateTime toUtc) Range(DateOnly from, DateOnly to) =>
        (_clock.ToUtc(from.ToDateTime(TimeOnly.MinValue)), _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)));

    public async Task<DashboardDto> DashboardAsync()
    {
        var today = _clock.Today;
        var (f, t) = Range(today, today);
        var visits = await _db.OpVisits.AsNoTracking().Where(v => v.VisitDate == today && v.Status != VisitStatus.Cancelled)
            .Select(v => new { v.Status, Dept = v.Department.Name }).ToListAsync();
        var appts = await _db.Appointments.AsNoTracking().Where(a => a.Date == today)
            .Select(a => a.Status).ToListAsync();
        var pays = await _db.Payments.AsNoTracking().Where(p => p.ReceivedAt >= f && p.ReceivedAt < t)
            .Select(p => new { p.Type, p.Mode, p.Amount }).ToListAsync();
        var outstanding = await _db.Bills.Where(b => b.Status == BillStatus.Finalized)
            .SumAsync(b => (decimal?)(b.NetAmount - b.ReturnedAmount - (b.PaidAmount - b.RefundedAmount))) ?? 0;

        var pharmacy = await _db.Bills.AsNoTracking()
            .Where(b => b.BillType == BillType.Pharmacy && b.Status == BillStatus.Finalized && b.BillDate >= f && b.BillDate < t)
            .Select(b => b.NetAmount - b.ReturnedAmount).ToListAsync();
        var expiryLimit = today.AddDays(InventoryService.ShortExpiryDays);
        var expiring = await _db.DrugBatches.AsNoTracking().Where(b => b.Quantity > 0 && b.ExpiryDate <= expiryLimit)
            .Select(b => b.ExpiryDate).ToListAsync();
        var pharmacyStock = await _db.DrugBatches.AsNoTracking()
            .Where(b => b.Store.Type == StoreType.Pharmacy && b.Quantity > 0 && b.ExpiryDate >= today)
            .GroupBy(b => b.DrugId).Select(g => new { g.Key, Qty = g.Sum(b => b.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
        var reorder = await _db.Drugs.AsNoTracking().Where(d => d.IsActive && d.ReorderLevel > 0)
            .Select(d => new { d.Id, d.ReorderLevel }).ToListAsync();

        var beds = await _db.Beds.AsNoTracking().Where(b => b.IsActive && b.Ward.IsActive).Select(b => b.Status).ToListAsync();
        var open = await _db.Admissions.AsNoTracking()
            .Where(a => a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised).Select(a => a.Status).ToListAsync();

        var cashIn = pays.Where(p => (p.Type is PaymentType.Receipt or PaymentType.AdvanceDeposit) && p.Mode != PaymentMode.Advance);
        var cashOut = pays.Where(p => (p.Type is PaymentType.Refund or PaymentType.AdvanceRefund) && p.Mode != PaymentMode.Advance);
        return new DashboardDto
        {
            Date = today,
            NewRegistrations = await _db.Patients.CountAsync(p => p.CreatedAt >= f && p.CreatedAt < t),
            OpVisits = visits.Count,
            OpWaiting = visits.Count(v => v.Status is VisitStatus.Waiting or VisitStatus.VitalsDone or VisitStatus.InConsultation),
            OpCompleted = visits.Count(v => v.Status == VisitStatus.Completed),
            AppointmentsToday = appts.Count(s => s != AppointmentStatus.Cancelled),
            AppointmentsPending = appts.Count(s => s == AppointmentStatus.Booked),
            CollectionToday = cashIn.Sum(p => p.Amount),
            RefundsToday = cashOut.Sum(p => p.Amount),
            OutstandingDues = outstanding,
            PharmacySalesToday = pharmacy.Sum(),
            PharmacyBillsToday = pharmacy.Count,
            BatchesNearExpiry = expiring.Count(e => e >= today),
            BatchesExpired = expiring.Count(e => e < today),
            BelowReorder = reorder.Count(d => pharmacyStock.GetValueOrDefault(d.Id) < d.ReorderLevel),
            IndentsPending = await _db.Indents.CountAsync(i => i.Status == IndentStatus.Pending || i.Status == IndentStatus.PartlyIssued),
            PurchaseOrdersToApprove = await _db.PurchaseOrders.CountAsync(p => p.Status == PurchaseOrderStatus.Draft),
            BedsTotal = beds.Count,
            BedsOccupied = beds.Count(b => b == BedStatus.Occupied),
            BedsCleaning = beds.Count(b => b == BedStatus.Cleaning),
            InPatients = open.Count,
            DischargeAdvised = open.Count(x => x == AdmissionStatus.DischargeAdvised),
            AdmissionsToday = await _db.Admissions.CountAsync(a => a.AdmittedAt >= f && a.AdmittedAt < t && a.Status != AdmissionStatus.Cancelled),
            DischargesToday = await _db.Admissions.CountAsync(a => a.DischargedAt >= f && a.DischargedAt < t),
            VisitsByDepartment = visits.GroupBy(v => v.Dept).Select(g => new NameValue(g.Key, g.Count()))
                .OrderByDescending(x => x.Value).ToList(),
            CollectionByMode = cashIn.GroupBy(p => p.Mode).Select(g => new NameValue(g.Key.ToString(), g.Sum(x => x.Amount)))
                .OrderByDescending(x => x.Value).ToList()
        };
    }

    /// <summary>Day-end cash/collection report. Money moved from advance to a bill is not counted twice.</summary>
    public async Task<CollectionReport> CollectionAsync(DateOnly from, DateOnly to, string? user)
    {
        var (f, t) = Range(from, to);
        var q = _db.Payments.AsNoTracking().Include(p => p.Bill).Include(p => p.Patient)
            .Where(p => p.ReceivedAt >= f && p.ReceivedAt < t);
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(p => p.CreatedBy == user);
        var list = await q.OrderBy(p => p.ReceivedAt).ToListAsync();
        var real = list.Where(p => p.Mode != PaymentMode.Advance).ToList();

        decimal S(PaymentType type) => real.Where(p => p.Type == type).Sum(p => p.Amount);
        decimal Signed(Entities.Payment p) => p.Type is PaymentType.Receipt or PaymentType.AdvanceDeposit ? p.Amount : -p.Amount;

        return new CollectionReport
        {
            From = from, To = to,
            TotalReceipts = S(PaymentType.Receipt), TotalRefunds = S(PaymentType.Refund),
            AdvanceDeposits = S(PaymentType.AdvanceDeposit), AdvanceRefunds = S(PaymentType.AdvanceRefund),
            NetCollection = real.Sum(Signed),
            ByMode = real.GroupBy(p => p.Mode).Select(g => new NameValue(g.Key.ToString(), g.Sum(Signed))).ToList(),
            ByUser = real.GroupBy(p => p.CreatedBy ?? "-").Select(g => new NameValue(g.Key, g.Sum(Signed))).ToList(),
            Transactions = list.Select(p => p.ToDto(_clock)).ToList()
        };
    }

    public async Task<List<OpCensusRow>> OpCensusAsync(DateOnly from, DateOnly to)
    {
        var rows = await _db.OpVisits.AsNoTracking()
            .Where(v => v.VisitDate >= from && v.VisitDate <= to && v.Status != VisitStatus.Cancelled)
            .GroupBy(v => new { Dept = v.Department.Name, v.Doctor.FullName, v.VisitType })
            .Select(g => new { g.Key.Dept, g.Key.FullName, g.Key.VisitType, Count = g.Count() })
            .ToListAsync();
        return rows.GroupBy(r => new { r.Dept, r.FullName }).Select(g => new OpCensusRow
        {
            Department = g.Key.Dept, Doctor = "Dr. " + g.Key.FullName,
            NewVisits = g.Where(x => x.VisitType == VisitType.New).Sum(x => x.Count),
            FollowUps = g.Where(x => x.VisitType == VisitType.FollowUp).Sum(x => x.Count),
            FreeFollowUps = g.Where(x => x.VisitType == VisitType.FreeFollowUp).Sum(x => x.Count),
            Emergency = g.Where(x => x.VisitType == VisitType.Emergency).Sum(x => x.Count),
            Total = g.Sum(x => x.Count)
        }).OrderBy(r => r.Department).ThenBy(r => r.Doctor).ToList();
    }

    /// <summary>Revenue from finalized bills, grouped by "doctor", "category" or "department".</summary>
    public async Task<List<RevenueRow>> RevenueAsync(DateOnly from, DateOnly to, string groupBy)
    {
        var (f, t) = Range(from, to);
        var items = await _db.BillItems.AsNoTracking()
            .Join(_db.Bills.Where(b => b.Status == BillStatus.Finalized && b.BillDate >= f && b.BillDate < t),
                i => i.BillId, b => b.Id, (i, b) => i)
            .Select(i => new RevItem(
                i.Category, i.Doctor != null ? i.Doctor.FullName : null,
                i.ServiceItem != null && i.ServiceItem.Department != null ? i.ServiceItem.Department.Name
                     : i.Doctor != null ? i.Doctor.Department.Name : null,
                i.GrossAmount, i.DiscountAmount, i.TaxAmount, i.Amount)).ToListAsync();

        Func<RevItem, string> key = groupBy?.ToLowerInvariant() switch
        {
            "doctor" => x => x.Doctor != null ? "Dr. " + x.Doctor : "(No doctor)",
            "department" => x => x.Dept ?? "(General)",
            _ => x => x.Category.ToString()
        };
        return items.GroupBy(x => key(x)).Select(g => new RevenueRow
        {
            Name = g.Key, Count = g.Count(), Gross = g.Sum(x => x.GrossAmount), Discount = g.Sum(x => x.DiscountAmount),
            Tax = g.Sum(x => x.TaxAmount), Net = g.Sum(x => x.Amount)
        }).OrderByDescending(r => r.Net).ToList();
    }

    private record RevItem(ServiceCategory Category, string? Doctor, string? Dept,
        decimal GrossAmount, decimal DiscountAmount, decimal TaxAmount, decimal Amount);
}
