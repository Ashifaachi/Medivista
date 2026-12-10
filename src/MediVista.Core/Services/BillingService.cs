using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

public class BillingService
{
    /// <summary>Manual discounts above this share of the bill need a Manager or Admin.</summary>
    public const decimal DiscountApprovalPercent = 20m;

    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly StockLedger _ledger;

    public BillingService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock, ICurrentUser user, StockLedger ledger)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock; _user = user; _ledger = ledger;
    }

    // ------------------------------------------------------------------ queries

    private IQueryable<Bill> FullQuery() => _db.Bills
        .Include(b => b.Patient).Include(b => b.PatientCategory).Include(b => b.OpVisit)
        .Include(b => b.Items).ThenInclude(i => i.ServiceItem)
        .Include(b => b.Items).ThenInclude(i => i.Doctor)
        .Include(b => b.Items).ThenInclude(i => i.DrugBatch)
        .Include(b => b.Payments).ThenInclude(p => p.Patient);

    public async Task<BillDto> GetAsync(int id)
    {
        var b = await FullQuery().AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NotFoundException("Bill");
        return b.ToDto(_clock);
    }

    public async Task<PagedResult<BillListItem>> ListAsync(DateOnly? from, DateOnly? to, BillStatus? status,
        BillType? type, int? patientId, string? q, bool dueOnly, int page = 1, int pageSize = 50)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);
        var query = _db.Bills.AsNoTracking().Include(b => b.Patient).AsQueryable();
        if (from is { } f) { var u = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue)); query = query.Where(b => b.BillDate >= u); }
        if (to is { } t) { var u = _clock.ToUtc(t.AddDays(1).ToDateTime(TimeOnly.MinValue)); query = query.Where(b => b.BillDate < u); }
        if (status is { } s) query = query.Where(b => b.Status == s);
        if (type is { } bt) query = query.Where(b => b.BillType == bt);
        if (patientId is { } pid) query = query.Where(b => b.PatientId == pid);
        if (dueOnly) query = query.Where(b => b.Status == BillStatus.Finalized && b.NetAmount - b.ReturnedAmount - (b.PaidAmount - b.RefundedAmount) > 0);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(b => b.BillNo == term.ToUpper() || b.Patient.Uhid == term.ToUpper() ||
                                     EF.Functions.ILike(b.Patient.FirstName + " " + (b.Patient.LastName ?? ""), $"%{term}%"));
        }
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(b => b.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<BillListItem>
        {
            Items = items.Select(b => b.ToListItem(_clock)).ToList(), Total = total, Page = page, PageSize = pageSize
        };
    }

    public async Task<decimal> GetAdvanceBalanceAsync(int patientId)
    {
        var rows = await _db.Payments.Where(p => p.PatientId == patientId)
            .GroupBy(p => new { p.Type, p.Mode }).Select(g => new { g.Key.Type, g.Key.Mode, Sum = g.Sum(x => x.Amount) })
            .ToListAsync();
        decimal Sum(PaymentType t, PaymentMode? m = null) =>
            rows.Where(r => r.Type == t && (m == null || r.Mode == m)).Sum(r => r.Sum);
        return Sum(PaymentType.AdvanceDeposit) - Sum(PaymentType.AdvanceRefund)
               - Sum(PaymentType.Receipt, PaymentMode.Advance) + Sum(PaymentType.Refund, PaymentMode.Advance);
    }

    public async Task<PatientAccountDto> GetPatientAccountAsync(int patientId)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId)) throw new NotFoundException("Patient");
        var open = await ListAsync(null, null, null, null, patientId, null, dueOnly: true, 1, 100);
        var payments = await _db.Payments.AsNoTracking().Include(p => p.Bill).Include(p => p.Patient)
            .Where(p => p.PatientId == patientId).OrderByDescending(p => p.Id).Take(30).ToListAsync();
        return new PatientAccountDto
        {
            PatientId = patientId,
            AdvanceBalance = await GetAdvanceBalanceAsync(patientId),
            OutstandingDue = open.Items.Sum(b => b.Balance),
            OpenBills = open.Items,
            RecentPayments = payments.Select(p => p.ToDto(_clock)).ToList()
        };
    }

    // ------------------------------------------------------------------ rates

    public async Task<decimal> ResolveRateAsync(ServiceItem s, int patientCategoryId)
    {
        var tariff = s.Tariffs.FirstOrDefault(t => t.PatientCategoryId == patientCategoryId)
                     ?? await _db.ServiceTariffs.FirstOrDefaultAsync(t => t.ServiceItemId == s.Id && t.PatientCategoryId == patientCategoryId);
        return tariff?.Rate ?? s.Rate;
    }

    // ------------------------------------------------------------------ create / edit

    public Task<BillDto> CreateAsync(CreateBillRequest r) => _db.InTransactionAsync(async () =>
    {
        var bill = await CreateEntityAsync(r);
        return await GetAsync(bill.Id);
    });

    /// <summary>Creates and saves the bill (and any payments) — caller may be inside a transaction.</summary>
    public async Task<Bill> CreateEntityAsync(CreateBillRequest r)
    {
        var patient = await _db.Patients.Include(p => p.PatientCategory).FirstOrDefaultAsync(p => p.Id == r.PatientId)
                      ?? throw new NotFoundException("Patient");
        if (r.Items.Count == 0) throw new BusinessException("Add at least one item to the bill.");
        if (r.OpVisitId is { } vid && !await _db.OpVisits.AnyAsync(v => v.Id == vid && v.PatientId == patient.Id))
            throw new BusinessException("The OP visit does not belong to this patient.");

        var bill = new Bill
        {
            BillType = r.BillType, Status = BillStatus.Draft, PatientId = patient.Id,
            PatientCategoryId = patient.PatientCategoryId, OpVisitId = r.OpVisitId,
            BillDate = _clock.UtcNow, DiscountReason = r.DiscountReason?.Trim()
        };
        await BuildItemsAsync(bill, r.Items, patient.PatientCategory);
        bill.BillNo = await NextBillNoAsync(r.BillType);
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Bill", bill.Id, $"{bill.BillNo} net {bill.NetAmount}");

        if (r.Finalize) await FinalizeEntityAsync(bill);
        if (r.Payments.Count > 0)
        {
            if (!r.Finalize) throw new BusinessException("Finalize the bill before taking payment.");
            foreach (var p in r.Payments.Where(p => p.Amount > 0)) await AddPaymentEntityAsync(bill, p);
        }
        await _db.SaveChangesAsync();
        return bill;
    }

    public Task<BillDto> UpdateDraftAsync(int billId, CreateBillRequest r) => _db.InTransactionAsync(async () =>
    {
        var bill = await _db.Bills.Include(b => b.Items).Include(b => b.PatientCategory)
                       .FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        if (bill.Status != BillStatus.Draft) throw new BusinessException("Only draft bills can be edited.");
        if (r.Items.Count == 0) throw new BusinessException("Add at least one item to the bill.");
        _db.BillItems.RemoveRange(bill.Items);
        bill.Items.Clear();
        bill.DiscountReason = r.DiscountReason?.Trim();
        await BuildItemsAsync(bill, r.Items, bill.PatientCategory);
        _audit.Log("Update", "Bill", bill.Id, $"{bill.BillNo} net {bill.NetAmount}");
        await _db.SaveChangesAsync();   // bill items need ids before finalize links them to test orders
        if (r.Finalize) await FinalizeEntityAsync(bill);
        await _db.SaveChangesAsync();
        return await GetAsync(bill.Id);
    });

    private async Task BuildItemsAsync(Bill bill, List<BillItemInput> inputs, PatientCategory category)
    {
        bool manualDiscount = false;
        foreach (var i in inputs)
        {
            if (i.Quantity <= 0) throw new BusinessException("Quantity must be more than zero.");
            var item = new BillItem { Quantity = i.Quantity, DoctorId = i.DoctorId, OrderItemId = i.OrderItemId };
            bool discountAllowed = true;
            if (i.ServiceItemId is { } sid)
            {
                var s = await _db.ServiceItems.Include(x => x.Tariffs).FirstOrDefaultAsync(x => x.Id == sid)
                        ?? throw new NotFoundException("Service");
                if (!s.IsActive) throw new BusinessException($"Service '{s.Name}' is inactive.");
                item.ServiceItemId = s.Id;
                item.Description = string.IsNullOrWhiteSpace(i.Description) ? s.Name : i.Description.Trim();
                item.Category = s.Category;
                item.Rate = i.Rate ?? await ResolveRateAsync(s, category.Id);
                item.TaxPercent = s.TaxPercent;
                discountAllowed = s.DiscountAllowed;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(i.Description) || i.Rate is null)
                    throw new BusinessException("A manual bill item needs a description and a rate.");
                item.Description = i.Description.Trim();
                item.Category = i.Category ?? ServiceCategory.Miscellaneous;
                item.Rate = i.Rate.Value;
            }
            if (item.Rate < 0) throw new BusinessException("Rate cannot be negative.");

            item.GrossAmount = Money.R(item.Quantity * item.Rate);
            decimal discount;
            if (i.DiscountPercent > 0 || i.DiscountAmount > 0)
            {
                if (i.DiscountPercent is < 0 or > 100 || i.DiscountAmount < 0)
                    throw new BusinessException("Invalid discount.");
                if (!discountAllowed) throw new BusinessException($"Discount is not allowed on '{item.Description}'.");
                discount = Money.R(item.GrossAmount * i.DiscountPercent / 100m) + i.DiscountAmount;
                manualDiscount = true;
            }
            else
            {
                discount = discountAllowed ? Money.R(item.GrossAmount * category.DefaultDiscountPercent / 100m) : 0;
            }
            if (discount > item.GrossAmount) throw new BusinessException($"Discount is more than the amount for '{item.Description}'.");
            item.DiscountAmount = Money.R(discount);
            item.TaxAmount = Money.R((item.GrossAmount - item.DiscountAmount) * item.TaxPercent / 100m);
            item.Amount = item.GrossAmount - item.DiscountAmount + item.TaxAmount;
            bill.Items.Add(item);
        }

        bill.GrossAmount = bill.Items.Sum(x => x.GrossAmount);
        bill.DiscountAmount = bill.Items.Sum(x => x.DiscountAmount);
        bill.TaxAmount = bill.Items.Sum(x => x.TaxAmount);
        bill.NetAmount = bill.Items.Sum(x => x.Amount);

        if (manualDiscount)
        {
            if (string.IsNullOrWhiteSpace(bill.DiscountReason))
                throw new BusinessException("Enter the reason for the discount.");
            var pct = bill.GrossAmount == 0 ? 0 : bill.DiscountAmount * 100m / bill.GrossAmount;
            if (pct > DiscountApprovalPercent && !Policies.Allows(Policies.BillApproval, _user.Role))
                throw new BusinessException($"Discount above {DiscountApprovalPercent}% needs Manager approval.");
        }
    }

    public async Task<string> NextBillNoAsync(BillType type)
    {
        var prefix = type switch { BillType.IP => "IPB", BillType.Pharmacy => "PHB", BillType.Hospitality => "HSB", _ => "OPB" };
        var ym = _clock.Now.ToString("yyMM");
        var n = await _numbers.NextAsync($"BILL-{prefix}-{ym}");
        return $"{prefix}{ym}{n:D5}";
    }

    // ------------------------------------------------------------------ lifecycle

    public Task<BillDto> FinalizeAsync(int billId) => _db.InTransactionAsync(async () =>
    {
        var bill = await _db.Bills.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        await FinalizeEntityAsync(bill);
        await _db.SaveChangesAsync();
        return await GetAsync(billId);
    });

    private async Task FinalizeEntityAsync(Bill bill)
    {
        if (bill.Status != BillStatus.Draft) throw new BusinessException("Only draft bills can be finalized.");
        bill.Status = BillStatus.Finalized;
        bill.BillDate = _clock.UtcNow;
        await LinkInvestigationOrdersAsync(bill);
        _audit.Log("Finalize", "Bill", bill.Id, bill.BillNo);
    }

    /// <summary>
    /// Lab / radiology lines of a finalized bill: mark the doctor's ordered test as billed, or (walk-in,
    /// no order) create the order so the test appears on the lab / radiology worklist.
    /// </summary>
    private async Task LinkInvestigationOrdersAsync(Bill bill)
    {
        var lines = bill.Items.Where(i => i.ServiceItemId != null &&
                                          i.Category is ServiceCategory.Laboratory or ServiceCategory.Radiology).ToList();
        if (lines.Count == 0) return;
        if (lines.Any(l => l.Id == 0)) throw new InvalidOperationException("Save bill items before finalizing.");

        var newOrders = new Dictionary<InvestigationType, InvestigationOrder>();
        int? visitDoctorId = bill.OpVisitId is { } vid
            ? await _db.OpVisits.Where(v => v.Id == vid).Select(v => (int?)v.DoctorId).FirstOrDefaultAsync() : null;

        foreach (var line in lines)
        {
            if (line.OrderItemId is { } oid)
            {
                var oi = await _db.InvestigationOrderItems.Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == oid)
                         ?? throw new NotFoundException("Ordered test");
                if (oi.Order.PatientId != bill.PatientId || oi.ServiceItemId != line.ServiceItemId)
                    throw new BusinessException($"'{line.Description}' does not match the doctor's order.");
                if (oi.Status != OrderItemStatus.Ordered)
                    throw new BusinessException($"'{line.Description}' is already billed or cancelled.");
                oi.Status = OrderItemStatus.Billed;
                oi.BillId = bill.Id;
                oi.BillItemId = line.Id;
                continue;
            }
            var type = line.Category == ServiceCategory.Laboratory ? InvestigationType.Laboratory : InvestigationType.Radiology;
            if (!newOrders.TryGetValue(type, out var order))
            {
                order = new InvestigationOrder
                {
                    Type = type, PatientId = bill.PatientId, OpVisitId = bill.OpVisitId,
                    DoctorId = line.DoctorId ?? visitDoctorId, OrderedAt = _clock.UtcNow,
                    OrderNo = await InvestigationNumbers.NextOrderNoAsync(_numbers, _clock)
                };
                newOrders[type] = order;
                _db.InvestigationOrders.Add(order);
            }
            order.Items.Add(new InvestigationOrderItem
            {
                ServiceItemId = line.ServiceItemId!.Value, Status = OrderItemStatus.Billed,
                BillId = bill.Id, BillItemId = line.Id, CreatedFromBill = true
            });
        }
    }

    public Task<BillDto> AddPaymentAsync(int billId, PaymentInput input) => _db.InTransactionAsync(async () =>
    {
        var bill = await _db.Bills.FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        await AddPaymentEntityAsync(bill, input);
        await _db.SaveChangesAsync();
        return await GetAsync(billId);
    });

    public async Task<Payment> AddPaymentEntityAsync(Bill bill, PaymentInput input)
    {
        if (bill.Status != BillStatus.Finalized) throw new BusinessException("Payment can be taken only on a finalized bill.");
        var amount = Money.R(input.Amount);
        if (amount <= 0) throw new BusinessException("Payment amount must be more than zero.");
        if (amount > bill.Balance) throw new BusinessException($"Amount is more than the balance due ({bill.Balance:0.00}).");
        if (input.Mode is PaymentMode.Card or PaymentMode.UPI or PaymentMode.Cheque or PaymentMode.BankTransfer
            && string.IsNullOrWhiteSpace(input.Reference))
            throw new BusinessException($"Enter the transaction / reference number for {input.Mode} payment.");
        if (input.Mode == PaymentMode.Advance)
        {
            var adv = await GetAdvanceBalanceAsync(bill.PatientId);
            if (amount > adv) throw new BusinessException($"Advance balance is only {adv:0.00}.");
        }
        var p = new Payment
        {
            Type = PaymentType.Receipt, Mode = input.Mode, Amount = amount, Reference = input.Reference?.Trim(),
            Remarks = input.Remarks, BillId = bill.Id, PatientId = bill.PatientId, ReceivedAt = _clock.UtcNow,
            ReceiptNo = await NextReceiptNoAsync("RCP")
        };
        _db.Payments.Add(p);
        bill.PaidAmount += amount;
        _audit.Log("Payment", "Bill", bill.Id, $"{p.ReceiptNo} {input.Mode} {amount}");
        return p;
    }

    public Task<BillDto> RefundAsync(int billId, RefundRequest r) => _db.InTransactionAsync(async () =>
    {
        var bill = await _db.Bills.FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for the refund.");
        var amount = Money.R(r.Amount);
        var refundable = bill.PaidAmount - bill.RefundedAmount;
        if (amount <= 0) throw new BusinessException("Refund amount must be more than zero.");
        if (amount > refundable) throw new BusinessException($"Only {refundable:0.00} can be refunded.");
        var p = new Payment
        {
            Type = PaymentType.Refund, Mode = r.Mode, Amount = amount, Remarks = r.Reason.Trim(),
            BillId = bill.Id, PatientId = bill.PatientId, ReceivedAt = _clock.UtcNow,
            ReceiptNo = await NextReceiptNoAsync("RFD")
        };
        _db.Payments.Add(p);
        bill.RefundedAmount += amount;
        _audit.Log("Refund", "Bill", bill.Id, $"{p.ReceiptNo} {amount}: {r.Reason}");
        await _db.SaveChangesAsync();
        return await GetAsync(billId);
    });

    public Task<BillDto> CancelAsync(int billId, string? reason) => _db.InTransactionAsync(async () =>
    {
        var bill = await _db.Bills.FirstOrDefaultAsync(b => b.Id == billId) ?? throw new NotFoundException("Bill");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for cancelling.");
        if (bill.Status == BillStatus.Cancelled) throw new BusinessException("Bill is already cancelled.");
        if (bill.PaidAmount - bill.RefundedAmount != 0)
            throw new BusinessException("Refund the amount paid before cancelling this bill.");
        var tests = await _db.InvestigationOrderItems.Include(x => x.ServiceItem)
            .Where(x => x.BillId == bill.Id && x.Status != OrderItemStatus.Cancelled).ToListAsync();
        if (tests.FirstOrDefault(x => x.Status != OrderItemStatus.Billed) is { } started)
            throw new BusinessException($"Work has already started on '{started.ServiceItem.Name}' in the lab / radiology. It cannot be cancelled now.");
        foreach (var t in tests)
        {
            if (t.CreatedFromBill) t.Status = OrderItemStatus.Cancelled;
            else t.Status = OrderItemStatus.Ordered;   // the doctor's order stays open for billing again
            t.BillId = null; t.BillItemId = null;
        }
        // medicines / consumables on the bill go back into the batch they came from
        var drugLines = await _db.BillItems.Include(i => i.DrugBatch)
            .Where(i => i.BillId == bill.Id && i.DrugBatchId != null).ToListAsync();
        foreach (var line in drugLines.Where(l => l.Quantity > l.ReturnedQuantity))
        {
            var batch = (await _ledger.LockBatchesAsync(line.DrugBatch!.StoreId, line.DrugBatch.DrugId)).First(b => b.Id == line.DrugBatchId);
            _ledger.Move(batch, StockMovementType.SaleReturn, line.Quantity - line.ReturnedQuantity, bill.BillNo, "Bill cancelled");
        }
        bill.Status = BillStatus.Cancelled;
        bill.CancelReason = reason.Trim();
        bill.CancelledBy = _user.Username;
        bill.CancelledAt = _clock.UtcNow;
        _audit.Log("Cancel", "Bill", bill.Id, $"{bill.BillNo}: {reason}");
        await _db.SaveChangesAsync();
        return await GetAsync(billId);
    });

    // ------------------------------------------------------------------ advances

    public Task<PaymentDto> DepositAdvanceAsync(AdvanceDepositRequest r) => _db.InTransactionAsync(async () =>
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId)) throw new NotFoundException("Patient");
        var amount = Money.R(r.Amount);
        if (amount <= 0) throw new BusinessException("Amount must be more than zero.");
        if (r.Mode == PaymentMode.Advance) throw new BusinessException("Choose how the advance was paid.");
        var p = new Payment
        {
            Type = PaymentType.AdvanceDeposit, Mode = r.Mode, Amount = amount, Reference = r.Reference,
            Remarks = r.Remarks, PatientId = r.PatientId, ReceivedAt = _clock.UtcNow,
            ReceiptNo = await NextReceiptNoAsync("ADV")
        };
        _db.Payments.Add(p);
        _audit.Log("AdvanceDeposit", "Patient", r.PatientId, $"{p.ReceiptNo} {amount}");
        await _db.SaveChangesAsync();
        return await GetPaymentAsync(p.Id);
    });

    public Task<PaymentDto> RefundAdvanceAsync(int patientId, RefundRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for the refund.");
        var amount = Money.R(r.Amount);
        var balance = await GetAdvanceBalanceAsync(patientId);
        if (amount <= 0 || amount > balance) throw new BusinessException($"Advance balance is {balance:0.00}.");
        if (r.Mode == PaymentMode.Advance) throw new BusinessException("Choose how the money is returned.");
        var p = new Payment
        {
            Type = PaymentType.AdvanceRefund, Mode = r.Mode, Amount = amount, Remarks = r.Reason,
            PatientId = patientId, ReceivedAt = _clock.UtcNow, ReceiptNo = await NextReceiptNoAsync("ARF")
        };
        _db.Payments.Add(p);
        _audit.Log("AdvanceRefund", "Patient", patientId, $"{p.ReceiptNo} {amount}");
        await _db.SaveChangesAsync();
        return await GetPaymentAsync(p.Id);
    });

    public async Task<PaymentDto> GetPaymentAsync(int id)
    {
        var p = await _db.Payments.AsNoTracking().Include(x => x.Bill).Include(x => x.Patient)
                    .FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Receipt");
        return p.ToDto(_clock);
    }

    public async Task<string> NextReceiptNoAsync(string prefix)
    {
        var ym = _clock.Now.ToString("yyMM");
        var n = await _numbers.NextAsync($"RCPT-{prefix}-{ym}");
        return $"{prefix}{ym}{n:D6}";
    }
}
