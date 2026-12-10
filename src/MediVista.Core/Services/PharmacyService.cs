using System.Text.RegularExpressions;
using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Pharmacy sales (on the patient's account), returns, prescription filling and consumable issue.</summary>
public class PharmacyService
{
    /// <summary>Medicines can be returned only within this many days of the sale.</summary>
    public const int ReturnDays = 30;

    private readonly AppDbContext _db;
    private readonly BillingService _billing;
    private readonly StockLedger _ledger;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly EmrService _emr;

    public PharmacyService(AppDbContext db, BillingService billing, StockLedger ledger, AuditService audit, IClock clock, ICurrentUser user, EmrService emr)
    {
        _db = db; _billing = billing; _ledger = ledger; _audit = audit; _clock = clock; _user = user; _emr = emr;
    }

    // ================================================================ sale

    public Task<BillDto> SellAsync(PharmacySaleRequest r) => _db.InTransactionAsync(async () =>
    {
        var patient = await _db.Patients.Include(p => p.PatientCategory).FirstOrDefaultAsync(p => p.Id == r.PatientId)
                      ?? throw new NotFoundException("Patient");
        var store = await _db.Stores.FindAsync(r.StoreId) ?? throw new NotFoundException("Store");
        if (!store.IsActive || store.Type != StoreType.Pharmacy)
            throw new BusinessException("Medicines can be sold only from an open pharmacy store.");
        var lines = r.Items.Where(i => i.Quantity != 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Add at least one medicine.");

        OpVisit? visit = null;
        var prescribed = new HashSet<int>();
        if (r.OpVisitId is { } vid)
        {
            visit = await _db.OpVisits.Include(v => v.Doctor).FirstOrDefaultAsync(v => v.Id == vid && v.PatientId == patient.Id)
                    ?? throw new BusinessException("The OP visit does not belong to this patient.");
            prescribed = (await _db.PrescriptionItems.Where(p => p.OpVisitId == vid && p.DrugId != null)
                .Select(p => p.DrugId!.Value).ToListAsync()).ToHashSet();
        }
        Admission? admission = null;
        if (r.AdmissionId is { } aid)
        {
            admission = await _db.Admissions.Include(a => a.Doctor).FirstOrDefaultAsync(a => a.Id == aid && a.PatientId == patient.Id)
                        ?? throw new BusinessException("The admission does not belong to this patient.");
            if (admission.Status is not (AdmissionStatus.Admitted or AdmissionStatus.DischargeAdvised))
                throw new BusinessException($"Admission {admission.IpNo} is closed. Sell as a normal (paid) bill.");
            if (r.Payments.Any(p => p.Amount > 0))
                throw new BusinessException("Medicines for an in-patient go on the IP account; take the payment at discharge.");
        }
        var prescriber = r.PrescriberName?.Trim();
        if (string.IsNullOrEmpty(prescriber) && visit != null) prescriber = "Dr. " + visit.Doctor.FullName;
        // in-patient: the treating consultant's order covers scheduled medicines
        if (string.IsNullOrEmpty(prescriber) && admission != null) prescriber = $"Dr. {admission.Doctor.FullName} (IP {admission.IpNo})";

        var drugIds = lines.Select(l => l.DrugId).Distinct().ToList();
        var drugs = await _db.Drugs.Where(d => drugIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        foreach (var l in lines)
        {
            var drug = drugs.GetValueOrDefault(l.DrugId) ?? throw new NotFoundException("Drug");
            if (!drug.IsActive) throw new BusinessException($"'{drug.Name}' is inactive in the drug master.");
            if (drug.Schedule == DrugSchedule.None) continue;
            if (!prescribed.Contains(drug.Id) && admission == null && string.IsNullOrWhiteSpace(r.PrescriberName))
                throw new BusinessException($"'{drug.Name}' is a Schedule {drug.Schedule} medicine. Enter the prescribing doctor's name (or sell it against the OP visit that prescribed it).");
            if (drug.Schedule == DrugSchedule.X && string.IsNullOrWhiteSpace(r.PrescriptionRef))
                throw new BusinessException($"'{drug.Name}' is Schedule X. Enter the prescription number; keep the prescription copy for 2 years.");
        }

        // Allergy check on medicines the doctor did not prescribe in this visit (the doctor already confirmed those).
        var unchecked_ = lines.Select(l => drugs[l.DrugId]).Where(d => !prescribed.Contains(d.Id)).DistinctBy(d => d.Id).ToList();
        var conflicts = await _emr.AllergyConflictsAsync(patient.Id, unchecked_.Select(d => ((string?)d.Name, d.GenericName)));
        if (conflicts.Count > 0)
        {
            if (!r.AllergyOverride)
                throw new BusinessException("ALLERGY WARNING: " + string.Join("; ", conflicts) + ". Check with the doctor before giving this medicine.");
            _audit.Log("AllergyOverride", "Patient", patient.Id, "Pharmacy sale: " + string.Join("; ", conflicts));
        }

        var bill = new Bill
        {
            BillType = BillType.Pharmacy, Status = BillStatus.Finalized, PatientId = patient.Id,
            PatientCategoryId = patient.PatientCategoryId, OpVisitId = visit?.Id, BillDate = _clock.UtcNow,
            StoreId = store.Id, DiscountReason = r.DiscountReason?.Trim(), AdmissionId = admission?.Id,
            PrescriberName = Cut(prescriber, 120), PrescriptionRef = Cut(r.PrescriptionRef?.Trim(), 60),
            BillNo = await _billing.NextBillNoAsync(BillType.Pharmacy)
        };
        var manualDiscount = false;
        var moves = new List<(DrugBatch Batch, decimal Qty)>();
        foreach (var l in lines)
        {
            var drug = drugs[l.DrugId];
            if (l.DiscountPercent is < 0 or > 100) throw new BusinessException("Invalid discount.");
            manualDiscount |= l.DiscountPercent > 0;
            var pct = l.DiscountPercent > 0 ? l.DiscountPercent : patient.PatientCategory.DefaultDiscountPercent;
            foreach (var (batch, qty) in await _ledger.AllocateAsync(store.Id, drug, l.Quantity, l.DrugBatchId))
            {
                bill.Items.Add(DrugLine(drug, batch, qty, pct));
                moves.Add((batch, qty));
            }
        }
        Totals(bill);
        if (manualDiscount)
        {
            if (string.IsNullOrWhiteSpace(bill.DiscountReason)) throw new BusinessException("Enter the reason for the discount.");
            var pct = bill.GrossAmount == 0 ? 0 : bill.DiscountAmount * 100m / bill.GrossAmount;
            if (pct > BillingService.DiscountApprovalPercent && !Policies.Allows(Policies.BillApproval, _user.Role))
                throw new BusinessException($"Discount above {BillingService.DiscountApprovalPercent}% needs Manager approval.");
        }
        foreach (var (batch, qty) in moves) _ledger.Move(batch, StockMovementType.Sale, -qty, bill.BillNo, patient.Uhid);
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Bill", bill.Id, $"{bill.BillNo} pharmacy net {bill.NetAmount}" + (admission != null ? $" to {admission.IpNo}" : ""));
        foreach (var p in r.Payments.Where(p => p.Amount > 0)) await _billing.AddPaymentEntityAsync(bill, p);
        await _db.SaveChangesAsync();
        return await _billing.GetAsync(bill.Id);
    });

    /// <summary>One bill line at MRP (GST included): tax is worked back out of the amount.</summary>
    private static BillItem DrugLine(Drug drug, DrugBatch batch, decimal qty, decimal discountPercent)
    {
        var gross = Money.R(qty * batch.Mrp);
        var discount = Money.R(gross * discountPercent / 100m);
        var amount = gross - discount;
        return new BillItem
        {
            Description = drug.Name, Category = ServiceCategory.Pharmacy, Quantity = qty, Rate = batch.Mrp,
            GrossAmount = gross, DiscountAmount = discount, TaxPercent = batch.GstPercent,
            TaxAmount = Money.R(amount * batch.GstPercent / (100m + batch.GstPercent)), Amount = amount,
            DrugBatch = batch, DrugBatchId = batch.Id
        };
    }

    private static void Totals(Bill bill)
    {
        bill.GrossAmount = bill.Items.Sum(x => x.GrossAmount);
        bill.DiscountAmount = bill.Items.Sum(x => x.DiscountAmount);
        bill.TaxAmount = bill.Items.Sum(x => x.TaxAmount);       // included in the MRP, shown for GST
        bill.NetAmount = bill.Items.Sum(x => x.Amount);
    }

    private static string? Cut(string? s, int max) => string.IsNullOrEmpty(s) ? null : s.Length <= max ? s : s[..max];

    // ================================================================ return

    /// <summary>A bill with medicines on it, found by its number (for returns and reprints at the pharmacy counter).</summary>
    public async Task<BillDto> FindSaleAsync(string billNo)
    {
        var no = billNo?.Trim().ToUpperInvariant() ?? "";
        var id = await _db.Bills.Where(b => b.BillNo == no && b.Items.Any(i => i.DrugBatchId != null)).Select(b => (int?)b.Id).FirstOrDefaultAsync()
                 ?? throw new BusinessException($"No medicine bill numbered {no}.");
        return await _billing.GetAsync(id);
    }

    public Task<BillDto> ReturnAsync(int billId, PharmacyReturnRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for the return.");
        var bill = await _db.Bills.Include(b => b.Items).ThenInclude(i => i.DrugBatch).Include(b => b.Patient)
                       .FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        if (bill.Status != BillStatus.Finalized) throw new BusinessException("Medicines can be returned only on a finalized bill.");
        if (_clock.Today.DayNumber - DateOnly.FromDateTime(_clock.ToLocal(bill.BillDate)).DayNumber > ReturnDays)
            throw new BusinessException($"Returns are accepted only within {ReturnDays} days of the bill.");
        var lines = r.Items.Where(i => i.Quantity > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Enter the quantity returned.");

        var returnNo = "RET-" + bill.BillNo;
        decimal value = 0;
        foreach (var l in lines)
        {
            var item = bill.Items.FirstOrDefault(i => i.Id == l.BillItemId) ?? throw new BusinessException("The item is not on this bill.");
            if (item.DrugBatch == null) throw new BusinessException($"'{item.Description}' is not a medicine and cannot be returned here.");
            var returnable = item.Quantity - item.ReturnedQuantity;
            if (l.Quantity > returnable)
                throw new BusinessException($"Only {returnable:0.###} of '{item.Description}' can be returned.");
            var batch = (await _ledger.LockBatchesAsync(item.DrugBatch.StoreId, item.DrugBatch.DrugId)).First(b => b.Id == item.DrugBatchId);
            _ledger.Move(batch, StockMovementType.SaleReturn, l.Quantity, returnNo, r.Reason.Trim());
            item.ReturnedQuantity += l.Quantity;
            value += Money.R(item.Amount * l.Quantity / item.Quantity);
        }
        bill.ReturnedAmount += value;
        _audit.Log("Return", "Bill", bill.Id, $"{bill.BillNo} returned {value}: {r.Reason.Trim()}");

        // Money: the return first clears any amount still due; the rest is paid back.
        var refund = -bill.Balance;
        if (refund > 0)
        {
            _db.Payments.Add(new Payment
            {
                Type = PaymentType.Refund, Mode = r.RefundMode, Amount = refund, Remarks = "Medicine return: " + r.Reason.Trim(),
                BillId = bill.Id, PatientId = bill.PatientId, ReceivedAt = _clock.UtcNow,
                ReceiptNo = await _billing.NextReceiptNoAsync("RFD")
            });
            bill.RefundedAmount += refund;
        }
        await _db.SaveChangesAsync();
        return await _billing.GetAsync(bill.Id);
    });

    // ================================================================ consumables

    /// <summary>Consumables used on a patient: stock leaves the ward / store and the items go on a finalized bill.</summary>
    public Task<BillDto> IssueToPatientAsync(PatientIssueRequest r) => _db.InTransactionAsync(async () =>
    {
        var patient = await _db.Patients.Include(p => p.PatientCategory).FirstOrDefaultAsync(p => p.Id == r.PatientId)
                      ?? throw new NotFoundException("Patient");
        var store = await _db.Stores.FindAsync(r.StoreId) ?? throw new NotFoundException("Store");
        if (!store.IsActive) throw new BusinessException($"Store '{store.Name}' is closed.");
        if (r.OpVisitId is { } vid && !await _db.OpVisits.AnyAsync(v => v.Id == vid && v.PatientId == patient.Id))
            throw new BusinessException("The OP visit does not belong to this patient.");
        var lines = r.Items.Where(i => i.Quantity != 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Add the items used.");

        var bill = new Bill
        {
            BillType = BillType.OP, Status = BillStatus.Finalized, PatientId = patient.Id, PatientCategoryId = patient.PatientCategoryId,
            OpVisitId = r.OpVisitId, BillDate = _clock.UtcNow, StoreId = store.Id,
            BillNo = await _billing.NextBillNoAsync(BillType.OP)
        };
        var moves = new List<(DrugBatch, decimal)>();
        foreach (var l in lines)
        {
            var drug = await _db.Drugs.FindAsync(l.DrugId) ?? throw new NotFoundException("Item");
            if (!drug.IsConsumable && drug.Schedule != DrugSchedule.None)
                throw new BusinessException($"'{drug.Name}' is a Schedule {drug.Schedule} medicine — issue it through the pharmacy against a prescription.");
            foreach (var (batch, qty) in await _ledger.AllocateAsync(store.Id, drug, l.Quantity, l.DrugBatchId))
            {
                bill.Items.Add(DrugLine(drug, batch, qty, patient.PatientCategory.DefaultDiscountPercent));
                moves.Add((batch, qty));
            }
        }
        Totals(bill);
        foreach (var (batch, qty) in moves) _ledger.Move(batch, StockMovementType.PatientIssue, -qty, bill.BillNo, patient.Uhid + (r.Remarks is { } rm ? " " + rm : ""));
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Bill", bill.Id, $"{bill.BillNo} consumables from {store.Code} net {bill.NetAmount}");
        await _db.SaveChangesAsync();
        return await _billing.GetAsync(bill.Id);
    });

    // ================================================================ prescription filling

    /// <summary>The patient's OP visits of the last 7 days that have a prescription.</summary>
    public async Task<List<PrescriptionVisitDto>> PrescriptionVisitsAsync(int patientId)
    {
        var since = _clock.Today.AddDays(-7);
        var visits = await _db.OpVisits.AsNoTracking().Include(v => v.Doctor)
            .Where(v => v.PatientId == patientId && v.VisitDate >= since && v.Status != VisitStatus.Cancelled)
            .OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.Id).ToListAsync();
        var ids = visits.Select(v => v.Id).ToList();
        var counts = await _db.PrescriptionItems.Where(p => ids.Contains(p.OpVisitId)).GroupBy(p => p.OpVisitId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var sold = await _db.Bills.Where(b => b.BillType == BillType.Pharmacy && b.Status != BillStatus.Cancelled && b.OpVisitId != null && ids.Contains(b.OpVisitId.Value))
            .Select(b => b.OpVisitId!.Value).Distinct().ToListAsync();
        return visits.Where(v => counts.ContainsKey(v.Id)).Select(v => new PrescriptionVisitDto
        {
            OpVisitId = v.Id, VisitNo = v.VisitNo, VisitDate = v.VisitDate, DoctorName = v.Doctor.FullName,
            Medicines = counts[v.Id], AlreadySold = sold.Contains(v.Id)
        }).ToList();
    }

    public async Task<List<PrescriptionFillLine>> PrescriptionFillAsync(int opVisitId, int storeId)
    {
        var items = await _db.PrescriptionItems.AsNoTracking().Include(p => p.Drug)
            .Where(p => p.OpVisitId == opVisitId).OrderBy(p => p.SortOrder).ToListAsync();
        var today = _clock.Today;
        var drugIds = items.Where(i => i.DrugId != null).Select(i => i.DrugId!.Value).ToList();
        var stock = await _db.DrugBatches.AsNoTracking()
            .Where(b => b.StoreId == storeId && drugIds.Contains(b.DrugId) && b.Quantity > 0 && b.ExpiryDate >= today)
            .ToListAsync();
        return items.Select(i =>
        {
            var bs = stock.Where(b => b.DrugId == i.DrugId).OrderBy(b => b.ExpiryDate).ToList();
            var line = new PrescriptionFillLine
            {
                DrugId = i.DrugId, DrugName = i.DrugName, Dose = i.Dose, Frequency = i.Frequency, Duration = i.Duration,
                Available = bs.Sum(b => b.Quantity), Mrp = bs.FirstOrDefault()?.Mrp,
                SuggestedQuantity = SuggestQuantity(i.Frequency, i.Duration, i.Drug?.Form)
            };
            if (i.DrugId == null) line.Note = "Not in drug master — choose the medicine";
            else if (line.Available == 0) line.Note = "Out of stock";
            else if (line.Available < line.SuggestedQuantity) line.Note = $"Only {line.Available:0.###} in stock";
            return line;
        }).ToList();
    }

    /// <summary>Tablets per day × days, e.g. "1-0-1" for "5 days" = 10. Liquids, creams and injections: 1.</summary>
    public static decimal SuggestQuantity(string? frequency, string? duration, string? form)
    {
        var countable = form == null || Regex.IsMatch(form, "tab|cap", RegexOptions.IgnoreCase);
        if (!countable) return 1;
        decimal perDay;
        var f = (frequency ?? "").Trim().ToUpperInvariant();
        var dashed = Regex.Match(f, @"^(\d+(?:\.\d+)?|½)(?:\s*-\s*(\d+(?:\.\d+)?|½)){2,3}$");
        if (dashed.Success)
            perDay = f.Split('-').Sum(p => p.Trim() == "½" ? 0.5m : decimal.Parse(p.Trim(), System.Globalization.CultureInfo.InvariantCulture));
        else perDay = f switch
        {
            "OD" or "HS" or "ONCE DAILY" or "QD" or "STAT" => 1,
            "BD" or "BID" or "TWICE DAILY" => 2,
            "TDS" or "TID" or "THRICE DAILY" => 3,
            "QID" or "QDS" => 4,
            _ => 0
        };
        if (perDay == 0) return 1;
        var d = (duration ?? "").Trim().ToLowerInvariant();
        var m = Regex.Match(d, @"(\d+)\s*(d|day|days|w|wk|week|weeks|m|month|months)?\b");
        if (!m.Success) return Math.Ceiling(perDay);
        var n = int.Parse(m.Groups[1].Value);
        var unit = m.Groups[2].Value;
        var days = unit.StartsWith("w") ? n * 7 : unit.StartsWith("m") ? n * 30 : n;
        return Math.Ceiling(perDay * days);
    }

    // ================================================================ registers

    public async Task<List<ScheduleRegisterRow>> ScheduleRegisterAsync(DateOnly from, DateOnly to, DrugSchedule? schedule)
    {
        var f = _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var t = _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var query = _db.Bills.AsNoTracking().Include(b => b.Patient).Include(b => b.Items).ThenInclude(i => i.DrugBatch!).ThenInclude(d => d.Drug)
            .Where(b => b.BillType == BillType.Pharmacy && b.Status == BillStatus.Finalized && b.BillDate >= f && b.BillDate < t);
        var bills = await query.OrderBy(b => b.BillDate).ToListAsync();
        var wanted = schedule is { } s ? new[] { s } : new[] { DrugSchedule.H1, DrugSchedule.X };
        return bills.SelectMany(b => b.Items
                .Where(i => i.DrugBatch != null && wanted.Contains(i.DrugBatch.Drug.Schedule))
                .Select(i => new ScheduleRegisterRow
                {
                    Date = _clock.ToLocal(b.BillDate), BillNo = b.BillNo, PatientName = b.Patient.FullName, Uhid = b.Patient.Uhid,
                    PrescriberName = b.PrescriberName, PrescriptionRef = b.PrescriptionRef, DrugName = i.Description,
                    Schedule = i.DrugBatch!.Drug.Schedule, BatchNo = i.DrugBatch.BatchNo, Quantity = i.Quantity - i.ReturnedQuantity,
                    SoldBy = b.CreatedBy
                }))
            .ToList();
    }
}
