using System.Globalization;
using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>
/// Doctor orders for lab / radiology tests, the lab workflow (sample, results, validation)
/// and the radiology workflow (performed, report, sign-off).
/// </summary>
public class InvestigationService
{
    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly BillingService _billing;

    public InvestigationService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock,
        ICurrentUser user, BillingService billing)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock; _user = user; _billing = billing;
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.Now);

    private IQueryable<InvestigationOrderItem> ItemQuery() => _db.InvestigationOrderItems
        .Include(i => i.Order).ThenInclude(o => o.Patient)
        .Include(i => i.Order).ThenInclude(o => o.Doctor)
        .Include(i => i.ServiceItem)
        .Include(i => i.Bill)
        .Include(i => i.Results);

    private async Task<int?> OwnDoctorIdAsync() =>
        await _db.Doctors.Where(x => x.UserId == _user.UserId).Select(x => (int?)x.Id).FirstOrDefaultAsync();

    // ================================================================== orders

    /// <summary>Creates one order per type (lab tests in one, radiology in another).</summary>
    public Task<List<OrderDto>> CreateOrderAsync(CreateOrderRequest r) => _db.InTransactionAsync(async () =>
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId)) throw new NotFoundException("Patient");
        var ids = r.ServiceItemIds.Distinct().ToList();
        if (ids.Count == 0) throw new BusinessException("Select at least one test.");
        if (r.OpVisitId != null && r.AdmissionId != null) throw new BusinessException("An order is for an OP visit or for an admission, not both.");

        int? doctorId = r.DoctorId;
        if (r.OpVisitId is { } vid)
        {
            var visit = await _db.OpVisits.FirstOrDefaultAsync(v => v.Id == vid && v.PatientId == r.PatientId)
                        ?? throw new BusinessException("The OP visit does not belong to this patient.");
            if (visit.Status == VisitStatus.Cancelled) throw new BusinessException("The OP visit is cancelled.");
            doctorId ??= visit.DoctorId;
        }
        if (_user.Role == Roles.Doctor)
        {
            var own = await OwnDoctorIdAsync()
                      ?? throw new BusinessException("Your login is not linked to a doctor profile. Ask the administrator.");
            if (r.OpVisitId is { } v2 && await _db.OpVisits.Where(v => v.Id == v2).Select(v => v.DoctorId).FirstAsync() != own)
                throw new BusinessException("This patient is in another doctor's queue.");
            doctorId = own;
        }
        Admission? adm = null;
        if (r.AdmissionId is { } aid)
        {
            adm = await _db.Admissions.Include(a => a.Patient).FirstOrDefaultAsync(a => a.Id == aid && a.PatientId == r.PatientId)
                  ?? throw new BusinessException("The admission does not belong to this patient.");
            if (adm.Status is not (AdmissionStatus.Admitted or AdmissionStatus.DischargeAdvised)) throw new BusinessException("The patient is not admitted now.");
            if (adm.FinalBillId is { } fb && await _db.Bills.AnyAsync(b => b.Id == fb && b.Status != BillStatus.Cancelled))
                throw new BusinessException("The final bill is ready. Cancel it before ordering more tests.");
            if (_user.Role != Roles.Doctor) doctorId ??= adm.DoctorId;
        }
        if (doctorId is { } did && !await _db.Doctors.AnyAsync(d => d.Id == did)) throw new NotFoundException("Doctor");

        var services = await _db.ServiceItems.Include(s => s.Tariffs).Where(s => ids.Contains(s.Id)).ToListAsync();
        if (services.Count != ids.Count) throw new NotFoundException("Test");
        foreach (var s in services)
        {
            if (s.Category is not (ServiceCategory.Laboratory or ServiceCategory.Radiology))
                throw new BusinessException($"'{s.Name}' is not a lab or radiology test.");
            if (!s.IsActive) throw new BusinessException($"'{s.Name}' is inactive.");
        }
        if (r.OpVisitId is { } v3)
        {
            var open = await _db.InvestigationOrderItems.Include(i => i.ServiceItem)
                .Where(i => i.Order.OpVisitId == v3 && ids.Contains(i.ServiceItemId) && i.Status != OrderItemStatus.Cancelled)
                .Select(i => i.ServiceItem.Name).FirstOrDefaultAsync();
            if (open != null) throw new BusinessException($"'{open}' is already ordered for this visit.");
        }

        var created = new List<InvestigationOrder>();
        foreach (var group in services.GroupBy(s => s.Category == ServiceCategory.Laboratory
                     ? InvestigationType.Laboratory : InvestigationType.Radiology))
        {
            var order = new InvestigationOrder
            {
                Type = group.Key, PatientId = r.PatientId, OpVisitId = r.OpVisitId, AdmissionId = adm?.Id, DoctorId = doctorId,
                Priority = r.Priority, ClinicalNotes = r.ClinicalNotes?.Trim(), OrderedAt = _clock.UtcNow,
                OrderNo = await InvestigationNumbers.NextOrderNoAsync(_numbers, _clock)
            };
            // ward orders are charged to the IP account, so the lab can go ahead without a counter bill
            foreach (var s in group) order.Items.Add(new InvestigationOrderItem { ServiceItemId = s.Id, Status = adm != null ? OrderItemStatus.Billed : OrderItemStatus.Ordered });
            _db.InvestigationOrders.Add(order);
            created.Add(order);
        }
        await _db.SaveChangesAsync();
        if (adm != null)
            foreach (var i in created.SelectMany(o => o.Items))
            {
                var s = services.First(x => x.Id == i.ServiceItemId);
                _db.IpCharges.Add(new IpCharge
                {
                    AdmissionId = adm.Id, ChargedAt = _clock.UtcNow, ServiceItemId = s.Id, Description = s.Name, Category = s.Category, DoctorId = doctorId,
                    Quantity = 1, Rate = await _billing.ResolveRateAsync(s, adm.Patient.PatientCategoryId), TaxPercent = s.TaxPercent, OrderItemId = i.Id
                });
            }
        foreach (var o in created) _audit.Log("Order", "Investigation", o.Id, $"{o.OrderNo}: {o.Items.Count} test(s){(adm != null ? $" for {adm.IpNo}" : "")}");
        await _db.SaveChangesAsync();

        var result = new List<OrderDto>();
        foreach (var o in created) result.Add(await GetOrderAsync(o.Id));
        return result;
    });

    public async Task<OrderDto> GetOrderAsync(int id)
    {
        var o = await _db.InvestigationOrders.AsNoTracking().AsSplitQuery()
                    .Include(x => x.Patient).Include(x => x.Doctor)
                    .Include(x => x.Items).ThenInclude(i => i.ServiceItem)
                    .Include(x => x.Items).ThenInclude(i => i.Bill)
                    .Include(x => x.Items).ThenInclude(i => i.Results)
                    .FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Order");
        return ToDto(o);
    }

    public async Task<List<OrderDto>> ListOrdersAsync(int? patientId, int? opVisitId)
    {
        if (patientId is null && opVisitId is null) throw new BusinessException("Give a patient or an OP visit.");
        var q = _db.InvestigationOrders.AsNoTracking().AsSplitQuery()
            .Include(x => x.Patient).Include(x => x.Doctor)
            .Include(x => x.Items).ThenInclude(i => i.ServiceItem)
            .Include(x => x.Items).ThenInclude(i => i.Bill)
            .Include(x => x.Items).ThenInclude(i => i.Results)
            .AsQueryable();
        if (patientId is { } pid) q = q.Where(o => o.PatientId == pid);
        if (opVisitId is { } vid) q = q.Where(o => o.OpVisitId == vid);
        var list = await q.OrderByDescending(o => o.Id).Take(200).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    /// <summary>Tests the doctor ordered that have not been billed yet.</summary>
    public async Task<List<OrderItemDto>> PendingBillingAsync(int patientId)
    {
        var items = await ItemQuery().AsNoTracking()
            .Where(i => i.Order.PatientId == patientId && i.Status == OrderItemStatus.Ordered)
            .OrderBy(i => i.Id).ToListAsync();
        return items.Select(ToDto).ToList();
    }

    /// <summary>Bills ordered tests in one finalized OP bill (with an optional payment).</summary>
    public Task<BillDto> BillOrderItemsAsync(BillOrdersRequest r) => _db.InTransactionAsync(async () =>
    {
        var ids = r.OrderItemIds.Distinct().ToList();
        if (ids.Count == 0) throw new BusinessException("Select the tests to bill.");
        var items = await _db.InvestigationOrderItems.Include(i => i.Order).Include(i => i.ServiceItem)
            .Where(i => ids.Contains(i.Id)).ToListAsync();
        if (items.Count != ids.Count) throw new NotFoundException("Ordered test");
        if (items.Select(i => i.Order.PatientId).Distinct().Count() > 1)
            throw new BusinessException("All tests in one bill must be for the same patient.");
        if (items.FirstOrDefault(i => i.Status != OrderItemStatus.Ordered) is { } done)
            throw new BusinessException($"'{done.ServiceItem.Name}' is already billed or cancelled.");

        var visitIds = items.Select(i => i.Order.OpVisitId).Distinct().ToList();
        var bill = await _billing.CreateEntityAsync(new CreateBillRequest
        {
            PatientId = items[0].Order.PatientId, BillType = BillType.OP, Finalize = true,
            OpVisitId = visitIds.Count == 1 ? visitIds[0] : null,
            Items = items.Select(i => new BillItemInput
            {
                ServiceItemId = i.ServiceItemId, Quantity = 1, DoctorId = i.Order.DoctorId, OrderItemId = i.Id
            }).ToList(),
            Payments = r.Payment is { Amount: > 0 } p ? new List<PaymentInput> { p } : new()
        });
        return await _billing.GetAsync(bill.Id);
    });

    /// <summary>A doctor withdraws a test that has not been billed.</summary>
    public async Task<OrderItemDto> CancelOrderItemAsync(int itemId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for cancelling.");
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId) ?? throw new NotFoundException("Ordered test");
        var ipCharge = item.Order.AdmissionId != null ? await _db.IpCharges.FirstOrDefaultAsync(c => c.OrderItemId == item.Id && !c.IsCancelled) : null;
        if (ipCharge != null && item.Status != OrderItemStatus.Billed)
            throw new BusinessException("The sample is already taken or the test is done, so it stays on the IP account.");
        if (ipCharge == null && item.Status != OrderItemStatus.Ordered)
            throw new BusinessException("Only tests that are not billed yet can be cancelled here. For a billed test, cancel or refund the bill.");
        if (ipCharge != null)
        {
            var fb = await _db.Admissions.Where(a => a.Id == item.Order.AdmissionId).Select(a => a.FinalBillId).FirstAsync();
            if (fb != null && await _db.Bills.AnyAsync(b => b.Id == fb && b.Status != BillStatus.Cancelled))
                throw new BusinessException("The final bill is ready. Cancel it first.");
            ipCharge.IsCancelled = true; ipCharge.CancelReason = "Test cancelled: " + reason.Trim();
        }
        item.Status = OrderItemStatus.Cancelled;
        item.Remarks = "Cancelled: " + reason.Trim();
        _audit.Log("Cancel", "OrderItem", itemId, reason);
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    public async Task<OrderItemDto> GetItemAsync(int itemId)
    {
        var i = await ItemQuery().AsNoTracking().FirstOrDefaultAsync(x => x.Id == itemId) ?? throw new NotFoundException("Test");
        return ToDto(i);
    }

    // ================================================================== worklists

    public async Task<List<OrderItemDto>> WorklistAsync(InvestigationType type, DateOnly? from, DateOnly? to,
        OrderItemStatus? status, string? q, bool pendingOnly)
    {
        var query = ItemQuery().AsNoTracking().Where(i => i.Order.Type == type &&
                                                         i.Status != OrderItemStatus.Ordered && i.Status != OrderItemStatus.Cancelled);
        if (pendingOnly) query = query.Where(i => i.Status != OrderItemStatus.Validated);
        else
        {
            var f = from ?? Today; var t = to ?? f;
            var fu = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue));
            var tu = _clock.ToUtc(t.AddDays(1).ToDateTime(TimeOnly.MinValue));
            query = query.Where(i => (i.Order.OrderedAt >= fu && i.Order.OrderedAt < tu) ||
                                     (i.ScheduledAt != null && i.ScheduledAt >= fu && i.ScheduledAt < tu));
        }
        if (status is { } s) query = query.Where(i => i.Status == s);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var up = term.ToUpper();
            query = query.Where(i => i.Order.Patient.Uhid == up || i.Order.OrderNo == up || i.Order.SampleNo == up ||
                                     EF.Functions.ILike(i.Order.Patient.FirstName + " " + (i.Order.Patient.LastName ?? ""), $"%{term}%"));
        }
        var list = await query.OrderByDescending(i => i.Order.Priority).ThenBy(i => i.ScheduledAt == null).ThenBy(i => i.ScheduledAt)
            .ThenBy(i => i.Order.OrderedAt).ThenBy(i => i.Id)
            .Take(500).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    // ================================================================== lab

    /// <summary>Collects samples for billed lab tests of one order and gives the order its sample number.</summary>
    public Task<OrderDto> CollectSamplesAsync(int orderId, CollectSampleRequest r) => _db.InTransactionAsync(async () =>
    {
        var order = await _db.InvestigationOrders.Include(o => o.Items).ThenInclude(i => i.ServiceItem)
                        .FirstOrDefaultAsync(o => o.Id == orderId) ?? throw new NotFoundException("Order");
        if (order.Type != InvestigationType.Laboratory) throw new BusinessException("This is not a lab order.");
        var targets = r.OrderItemIds.Count == 0
            ? order.Items.Where(i => i.Status == OrderItemStatus.Billed).ToList()
            : order.Items.Where(i => r.OrderItemIds.Contains(i.Id)).ToList();
        if (targets.Count == 0) throw new BusinessException("There is no billed test waiting for sample collection.");
        foreach (var i in targets)
        {
            if (i.Status == OrderItemStatus.Ordered) throw new BusinessException($"'{i.ServiceItem.Name}' is not billed yet.");
            if (i.Status != OrderItemStatus.Billed) throw new BusinessException($"The sample for '{i.ServiceItem.Name}' is already collected.");
            i.Status = OrderItemStatus.SampleCollected;
            i.CollectedAt = _clock.UtcNow;
            i.CollectedBy = _user.Username;
            i.RejectionReason = null;
        }
        order.SampleNo ??= await InvestigationNumbers.NextSampleNoAsync(_numbers, _clock);
        _audit.Log("Collect", "Investigation", order.Id, $"{order.SampleNo}: {string.Join(", ", targets.Select(t => t.ServiceItem.Code))}");
        await _db.SaveChangesAsync();
        return await GetOrderAsync(order.Id);
    });

    /// <summary>Sample not usable (haemolysed, clotted, too little...) — the test goes back for recollection.</summary>
    public async Task<OrderItemDto> RejectSampleAsync(int itemId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter why the sample is rejected.");
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Laboratory || item.Status != OrderItemStatus.SampleCollected)
            throw new BusinessException("Only a collected sample that has no results yet can be rejected.");
        item.Status = OrderItemStatus.Billed;
        item.RejectionReason = reason.Trim();
        item.CollectedAt = null; item.CollectedBy = null;
        _audit.Log("RejectSample", "OrderItem", itemId, reason);
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    public async Task<LabItemResultsDto> GetLabResultsAsync(int itemId)
    {
        var item = await ItemQuery().AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId) ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Laboratory) throw new BusinessException("This is not a lab test.");
        var parameters = await _db.LabParameters.AsNoTracking().Include(p => p.Ranges)
            .Where(p => p.ServiceItemId == item.ServiceItemId && (p.IsActive || item.Results.Select(r => r.LabParameterId).Contains(p.Id)))
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();
        var patient = item.Order.Patient;
        return new LabItemResultsDto
        {
            Item = ToDto(item),
            Results = parameters.Select(p =>
            {
                var saved = item.Results.FirstOrDefault(r => r.LabParameterId == p.Id);
                var range = LabRanges.Pick(p, patient, ReferenceDate(item));
                return new LabResultDto
                {
                    ParameterId = p.Id, Name = p.Name, Section = p.Section, Unit = p.Unit, ResultType = p.ResultType,
                    Options = p.Options, SortOrder = p.SortOrder, Value = saved?.Value, Flag = saved?.Flag ?? ResultFlag.None,
                    ReferenceText = saved?.ReferenceText ?? LabRanges.Text(p, range)
                };
            }).ToList()
        };
    }

    private DateOnly ReferenceDate(InvestigationOrderItem i) =>
        DateOnly.FromDateTime(_clock.ToLocal(i.CollectedAt ?? i.Order.OrderedAt));

    public Task<LabItemResultsDto> SaveLabResultsAsync(int itemId, SaveLabResultsRequest r) => _db.InTransactionAsync(async () =>
    {
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).ThenInclude(o => o.Patient)
                       .Include(i => i.Results).Include(i => i.ServiceItem)
                       .FirstOrDefaultAsync(i => i.Id == itemId) ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Laboratory) throw new BusinessException("This is not a lab test.");
        if (item.Status is OrderItemStatus.Ordered or OrderItemStatus.Billed)
            throw new BusinessException("Collect the sample before entering results.");
        if (item.Status == OrderItemStatus.Validated)
            throw new BusinessException("Results are already validated. Use 'Amend' (with a reason) to change them.");
        if (item.Status == OrderItemStatus.Cancelled) throw new BusinessException("This test is cancelled.");

        var parameters = await _db.LabParameters.Include(p => p.Ranges)
            .Where(p => p.ServiceItemId == item.ServiceItemId).ToDictionaryAsync(p => p.Id);
        if (parameters.Count == 0)
            throw new BusinessException($"No result parameters are set up for '{item.ServiceItem.Name}'. Add them in Masters > Lab tests.");

        int filled = 0;
        foreach (var input in r.Results)
        {
            if (!parameters.TryGetValue(input.ParameterId, out var p))
                throw new BusinessException("A result does not belong to this test.");
            var value = input.Value?.Trim();
            var existing = item.Results.FirstOrDefault(x => x.LabParameterId == p.Id);
            if (string.IsNullOrEmpty(value))
            {
                if (existing != null) _db.LabResults.Remove(existing);
                continue;
            }
            decimal? numeric = null;
            if (p.ResultType == LabResultType.Numeric)
            {
                if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
                    throw new BusinessException($"'{p.Name}' must be a number.");
                numeric = n;
                value = n.ToString(CultureInfo.InvariantCulture);
            }
            else if (p.ResultType == LabResultType.Option && !string.IsNullOrWhiteSpace(p.Options))
            {
                var match = LabRanges.Split(p.Options).FirstOrDefault(o => string.Equals(o, value, StringComparison.OrdinalIgnoreCase))
                            ?? throw new BusinessException($"'{value}' is not a valid choice for '{p.Name}'.");
                value = match;
            }
            var range = LabRanges.Pick(p, item.Order.Patient, ReferenceDate(item));
            var row = existing ?? new LabResult { LabParameterId = p.Id };
            row.Value = value;
            row.NumericValue = numeric;
            row.Flag = LabRanges.Flag(p, range, value, numeric);
            row.ReferenceText = LabRanges.Text(p, range);
            if (existing == null) item.Results.Add(row);
            filled++;
        }
        if (filled == 0) throw new BusinessException("Enter at least one result.");

        item.Remarks = r.Remarks?.Trim();
        item.Status = OrderItemStatus.ResultEntered;
        item.ResultEnteredAt = _clock.UtcNow;
        item.ResultEnteredBy = _user.Username;
        _audit.Log("Results", "OrderItem", itemId, item.ServiceItem.Code);
        await _db.SaveChangesAsync();
        return await GetLabResultsAsync(itemId);
    });

    /// <summary>Second check before the report is released. The person who entered the results cannot validate them.</summary>
    public async Task<OrderItemDto> ValidateAsync(int itemId)
    {
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Laboratory) throw new BusinessException("This is not a lab test.");
        if (item.Status != OrderItemStatus.ResultEntered) throw new BusinessException("Enter the results before validating.");
        if (string.Equals(item.ResultEnteredBy, _user.Username, StringComparison.OrdinalIgnoreCase) && _user.Role != Roles.Admin)
            throw new BusinessException("Results must be validated by another person, not the one who entered them.");
        item.Status = OrderItemStatus.Validated;
        item.ValidatedAt = _clock.UtcNow;
        item.ValidatedBy = _user.Username;
        _audit.Log("Validate", "OrderItem", itemId);
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    /// <summary>Reopens a validated lab result or a final radiology report for correction.</summary>
    public async Task<OrderItemDto> AmendAsync(int itemId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for the correction.");
        var item = await _db.InvestigationOrderItems.FindAsync(itemId) ?? throw new NotFoundException("Test");
        if (item.Status != OrderItemStatus.Validated) throw new BusinessException("Only a validated / final report can be amended.");
        item.Status = OrderItemStatus.ResultEntered;
        item.ValidatedAt = null; item.ValidatedBy = null;
        item.Remarks = string.IsNullOrWhiteSpace(item.Remarks) ? $"Amended: {reason.Trim()}" : $"{item.Remarks} | Amended: {reason.Trim()}";
        _audit.Log("Amend", "OrderItem", itemId, reason);
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    // ================================================================== radiology

    public async Task<OrderItemDto> MarkPerformedAsync(int itemId)
    {
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Radiology) throw new BusinessException("This is not a radiology test.");
        if (item.Status == OrderItemStatus.Ordered) throw new BusinessException("The scan is not billed yet.");
        if (item.Status != OrderItemStatus.Billed) throw new BusinessException("The scan is already marked as done.");
        item.Status = OrderItemStatus.Performed;
        item.PerformedAt = _clock.UtcNow;
        item.PerformedBy = _user.Username;
        _audit.Log("Performed", "OrderItem", itemId);
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    /// <summary>Books a time for the scan. Two studies of the same kind cannot share a 15-minute slot.</summary>
    public async Task<OrderItemDto> ScheduleScanAsync(int itemId, DateTime localTime)
    {
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).Include(i => i.ServiceItem).FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Radiology) throw new BusinessException("Only radiology studies are booked.");
        if (item.Status == OrderItemStatus.Ordered) throw new BusinessException("Bill the scan before booking a time.");
        if (item.Status != OrderItemStatus.Billed) throw new BusinessException("The scan is already done.");
        var utc = _clock.ToUtc(localTime);
        if (utc < _clock.UtcNow.AddMinutes(-5)) throw new BusinessException("Choose a time in the future.");
        var from = utc.AddMinutes(-14); var to = utc.AddMinutes(14);
        var clash = await _db.InvestigationOrderItems.Include(i => i.Order).ThenInclude(o => o.Patient)
            .Where(i => i.Id != itemId && i.ServiceItemId == item.ServiceItemId && i.Status == OrderItemStatus.Billed &&
                        i.ScheduledAt != null && i.ScheduledAt > from && i.ScheduledAt < to)
            .FirstOrDefaultAsync();
        if (clash != null)
            throw new BusinessException($"{item.ServiceItem.Name} is already booked at {_clock.ToLocal(clash.ScheduledAt!.Value):HH:mm} for {clash.Order.Patient.FirstName}. Choose another time.");
        item.ScheduledAt = utc;
        item.ScheduledBy = _user.Username;
        _audit.Log("Schedule", "OrderItem", itemId, localTime.ToString("dd-MM-yyyy HH:mm"));
        await _db.SaveChangesAsync();
        return await GetItemAsync(itemId);
    }

    public async Task<RadiologyReportDto> GetRadiologyReportAsync(int itemId)
    {
        var item = await ItemQuery().AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId) ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Radiology) throw new BusinessException("This is not a radiology test.");
        return new RadiologyReportDto { Item = ToDto(item), Technique = item.Technique, Findings = item.Findings, Impression = item.Impression };
    }

    public async Task<RadiologyReportDto> SaveRadiologyReportAsync(int itemId, SaveRadiologyReportRequest r)
    {
        var item = await _db.InvestigationOrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new NotFoundException("Test");
        if (item.Order.Type != InvestigationType.Radiology) throw new BusinessException("This is not a radiology test.");
        if (item.Status is OrderItemStatus.Ordered or OrderItemStatus.Billed)
            throw new BusinessException("Mark the scan as done before writing the report.");
        if (item.Status == OrderItemStatus.Validated)
            throw new BusinessException("The report is already final. Use 'Amend' (with a reason) to change it.");
        if (item.Status == OrderItemStatus.Cancelled) throw new BusinessException("This test is cancelled.");
        if (string.IsNullOrWhiteSpace(r.Findings) && string.IsNullOrWhiteSpace(r.Impression))
            throw new BusinessException("Write the findings or the impression.");
        if (r.Finalize && string.IsNullOrWhiteSpace(r.Impression))
            throw new BusinessException("Write the impression before finalizing the report.");
        if (r.Finalize && !Policies.Allows(Policies.RadiologyReport, _user.Role))
            throw new BusinessException("Only a doctor (radiologist) can finalize the report.");

        item.Technique = r.Technique?.Trim();
        item.Findings = r.Findings?.Trim();
        item.Impression = r.Impression?.Trim();
        item.Status = OrderItemStatus.ResultEntered;
        item.ResultEnteredAt = _clock.UtcNow;
        item.ResultEnteredBy = _user.Username;
        if (r.Finalize)
        {
            item.Status = OrderItemStatus.Validated;
            item.ValidatedAt = _clock.UtcNow;
            item.ValidatedBy = _user.Username;
        }
        _audit.Log(r.Finalize ? "ReportFinal" : "ReportDraft", "OrderItem", itemId);
        await _db.SaveChangesAsync();
        return await GetRadiologyReportAsync(itemId);
    }

    public async Task<List<RadiologyTemplateDto>> ListTemplatesAsync(int? serviceItemId)
    {
        var q = _db.RadiologyTemplates.AsNoTracking().Where(t => t.IsActive);
        if (serviceItemId is { } sid) q = q.Where(t => t.ServiceItemId == sid || t.ServiceItemId == null);
        return await q.OrderBy(t => t.ServiceItemId == null).ThenBy(t => t.Name)
            .Select(t => new RadiologyTemplateDto
            {
                Id = t.Id, ServiceItemId = t.ServiceItemId, Name = t.Name, Technique = t.Technique,
                Findings = t.Findings, Impression = t.Impression
            }).ToListAsync();
    }

    public async Task<RadiologyTemplateDto> SaveTemplateAsync(RadiologyTemplateDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Name)) throw new BusinessException("Enter the template name.");
        if (d.ServiceItemId is { } sid && !await _db.ServiceItems.AnyAsync(s => s.Id == sid && s.Category == ServiceCategory.Radiology))
            throw new BusinessException("Choose a radiology service.");
        var t = d.Id == 0 ? new RadiologyTemplate() : await _db.RadiologyTemplates.FindAsync(d.Id) ?? throw new NotFoundException("Template");
        t.Name = d.Name.Trim(); t.ServiceItemId = d.ServiceItemId; t.Technique = d.Technique;
        t.Findings = d.Findings; t.Impression = d.Impression;
        if (d.Id == 0) _db.RadiologyTemplates.Add(t);
        await _db.SaveChangesAsync();
        d.Id = t.Id;
        return d;
    }

    // ================================================================== lab test master

    public async Task<List<LabTestDto>> ListLabTestsAsync()
    {
        var tests = await _db.ServiceItems.AsNoTracking()
            .Include(s => s.LabParameters.Where(p => p.IsActive)).ThenInclude(p => p.Ranges)
            .Where(s => s.Category == ServiceCategory.Laboratory)
            .OrderBy(s => s.Name).ToListAsync();
        return tests.Select(ToLabTestDto).ToList();
    }

    public async Task<LabTestDto> GetLabTestAsync(int serviceItemId)
    {
        var s = await _db.ServiceItems.AsNoTracking()
                    .Include(x => x.LabParameters.Where(p => p.IsActive)).ThenInclude(p => p.Ranges)
                    .FirstOrDefaultAsync(x => x.Id == serviceItemId && x.Category == ServiceCategory.Laboratory)
                ?? throw new NotFoundException("Lab test");
        return ToLabTestDto(s);
    }

    /// <summary>Replaces the test's parameter list. Parameters left out are made inactive (old results keep them).</summary>
    public Task<LabTestDto> SaveLabTestAsync(int serviceItemId, LabTestDto d) => _db.InTransactionAsync(async () =>
    {
        var s = await _db.ServiceItems.Include(x => x.LabParameters).ThenInclude(p => p.Ranges)
                    .FirstOrDefaultAsync(x => x.Id == serviceItemId && x.Category == ServiceCategory.Laboratory)
                ?? throw new NotFoundException("Lab test");
        s.SampleType = d.SampleType?.Trim();
        s.TurnaroundHours = d.TurnaroundHours;
        var keep = new HashSet<int>();
        int order = 0;
        foreach (var pd in d.Parameters)
        {
            if (string.IsNullOrWhiteSpace(pd.Name)) throw new BusinessException("Every parameter needs a name.");
            if (pd.ResultType == LabResultType.Option && string.IsNullOrWhiteSpace(pd.Options))
                throw new BusinessException($"Enter the choices for '{pd.Name}'.");
            foreach (var rg in pd.Ranges)
            {
                if (rg.AgeFromYears < 0 || rg.AgeToYears <= rg.AgeFromYears) throw new BusinessException($"Check the age band of '{pd.Name}'.");
                if (rg.Low is { } lo && rg.High is { } hi && lo > hi) throw new BusinessException($"Low is above high for '{pd.Name}'.");
            }
            var p = pd.Id == 0 ? null : s.LabParameters.FirstOrDefault(x => x.Id == pd.Id)
                    ?? throw new BusinessException($"Parameter '{pd.Name}' does not belong to this test.");
            if (p == null) { p = new LabParameter(); s.LabParameters.Add(p); }
            p.Name = pd.Name.Trim(); p.Unit = pd.Unit?.Trim(); p.ResultType = pd.ResultType; p.Options = pd.Options?.Trim();
            p.NormalValues = pd.NormalValues?.Trim(); p.DecimalPlaces = Math.Clamp(pd.DecimalPlaces, 0, 4);
            p.Section = pd.Section?.Trim(); p.SortOrder = ++order; p.IsActive = true;
            _db.LabReferenceRanges.RemoveRange(p.Ranges);
            p.Ranges = pd.Ranges.Select(rg => new LabReferenceRange
            {
                Gender = rg.Gender, AgeFromYears = rg.AgeFromYears, AgeToYears = rg.AgeToYears, Low = rg.Low, High = rg.High,
                CriticalLow = rg.CriticalLow, CriticalHigh = rg.CriticalHigh, NormalText = rg.NormalText?.Trim()
            }).ToList();
            if (pd.Id != 0) keep.Add(pd.Id);
        }
        foreach (var p in s.LabParameters.Where(x => x.Id != 0 && !keep.Contains(x.Id))) p.IsActive = false;
        _audit.Log("Update", "LabTest", s.Id, $"{s.Code}: {d.Parameters.Count} parameter(s)");
        await _db.SaveChangesAsync();
        return await GetLabTestAsync(serviceItemId);
    });

    // ================================================================== mapping

    private OrderItemDto ToDto(InvestigationOrderItem i)
    {
        var o = i.Order;
        return new OrderItemDto
        {
            Id = i.Id, OrderId = o.Id, OrderNo = o.OrderNo, Type = o.Type, ServiceItemId = i.ServiceItemId,
            TestCode = i.ServiceItem.Code, TestName = i.ServiceItem.Name, SampleType = i.ServiceItem.SampleType,
            Status = i.Status, Priority = o.Priority, BillId = i.BillId, BillNo = i.Bill?.BillNo ?? (i.Order.AdmissionId != null ? "IP account" : null), SampleNo = o.SampleNo,
            CollectedAt = Local(i.CollectedAt), CollectedBy = i.CollectedBy, PerformedAt = Local(i.PerformedAt), PerformedBy = i.PerformedBy, ScheduledAt = Local(i.ScheduledAt),
            ResultEnteredAt = Local(i.ResultEnteredAt), ResultEnteredBy = i.ResultEnteredBy,
            ValidatedAt = Local(i.ValidatedAt), ValidatedBy = i.ValidatedBy, RejectionReason = i.RejectionReason, Remarks = i.Remarks,
            HasCritical = i.Results.Any(r => r.Flag is ResultFlag.CriticalLow or ResultFlag.CriticalHigh),
            HasAbnormal = i.Results.Any(r => r.Flag != ResultFlag.None),
            PatientId = o.PatientId, Uhid = o.Patient.Uhid, PatientName = o.Patient.FullName,
            PatientAgeGender = $"{Mapping.AgeText(o.Patient.DateOfBirth, Today)} / {Mapping.GenderShort(o.Patient.Gender)}",
            DoctorName = o.Doctor?.FullName, ClinicalNotes = o.ClinicalNotes, OrderedAt = _clock.ToLocal(o.OrderedAt)
        };
    }

    private OrderDto ToDto(InvestigationOrder o)
    {
        foreach (var i in o.Items) i.Order = o;
        return new OrderDto
        {
            Id = o.Id, OrderNo = o.OrderNo, Type = o.Type, PatientId = o.PatientId, Uhid = o.Patient.Uhid,
            PatientName = o.Patient.FullName,
            PatientAgeGender = $"{Mapping.AgeText(o.Patient.DateOfBirth, Today)} / {Mapping.GenderShort(o.Patient.Gender)}",
            OpVisitId = o.OpVisitId, DoctorId = o.DoctorId, DoctorName = o.Doctor?.FullName, Priority = o.Priority,
            ClinicalNotes = o.ClinicalNotes, OrderedAt = _clock.ToLocal(o.OrderedAt), OrderedBy = o.CreatedBy,
            Items = o.Items.OrderBy(i => i.Id).Select(ToDto).ToList()
        };
    }

    private DateTime? Local(DateTime? utc) => utc is { } u ? _clock.ToLocal(u) : null;

    private static LabTestDto ToLabTestDto(ServiceItem s) => new()
    {
        ServiceItemId = s.Id, Code = s.Code, Name = s.Name, SampleType = s.SampleType, TurnaroundHours = s.TurnaroundHours,
        Parameters = s.LabParameters.OrderBy(p => p.SortOrder).Select(p => new LabParameterDto
        {
            Id = p.Id, ServiceItemId = s.Id, Name = p.Name, Unit = p.Unit, SortOrder = p.SortOrder, ResultType = p.ResultType,
            Options = p.Options, NormalValues = p.NormalValues, DecimalPlaces = p.DecimalPlaces, Section = p.Section, IsActive = p.IsActive,
            Ranges = p.Ranges.Select(r => new LabReferenceRangeDto
            {
                Id = r.Id, Gender = r.Gender, AgeFromYears = r.AgeFromYears, AgeToYears = r.AgeToYears, Low = r.Low, High = r.High,
                CriticalLow = r.CriticalLow, CriticalHigh = r.CriticalHigh, NormalText = r.NormalText
            }).ToList()
        }).ToList()
    };
}

/// <summary>Reference range selection and result flagging.</summary>
public static class LabRanges
{
    public static IEnumerable<string> Split(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The most specific range for the patient's gender and age (gender-specific beats "all").</summary>
    public static LabReferenceRange? Pick(LabParameter p, Patient patient, DateOnly onDate)
    {
        decimal? age = patient.DateOfBirth is { } dob ? (onDate.DayNumber - dob.DayNumber) / 365.25m : null;
        return p.Ranges
            .Where(r => r.Gender == null || r.Gender == patient.Gender)
            .Where(r => age is null ? r.AgeFromYears <= 18 && r.AgeToYears > 18 || r.AgeFromYears == 0 && r.AgeToYears >= 200
                                    : age >= r.AgeFromYears && age < r.AgeToYears)
            .OrderByDescending(r => r.Gender != null)
            .ThenBy(r => r.AgeToYears - r.AgeFromYears)
            .FirstOrDefault();
    }

    public static string? Text(LabParameter p, LabReferenceRange? r)
    {
        if (r == null) return p.ResultType == LabResultType.Numeric ? null : p.NormalValues;
        if (!string.IsNullOrWhiteSpace(r.NormalText)) return r.NormalText;
        string F(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        return (r.Low, r.High) switch
        {
            ({ } lo, { } hi) => $"{F(lo)} - {F(hi)}",
            (null, { } hi) => $"< {F(hi)}",
            ({ } lo, null) => $"> {F(lo)}",
            _ => null
        };
    }

    public static ResultFlag Flag(LabParameter p, LabReferenceRange? r, string? value, decimal? numeric)
    {
        if (p.ResultType == LabResultType.Numeric)
        {
            if (numeric is not { } v || r == null) return ResultFlag.None;
            if (r.CriticalLow is { } cl && v < cl) return ResultFlag.CriticalLow;
            if (r.CriticalHigh is { } ch && v > ch) return ResultFlag.CriticalHigh;
            if (r.Low is { } lo && v < lo) return ResultFlag.Low;
            if (r.High is { } hi && v > hi) return ResultFlag.High;
            return ResultFlag.None;
        }
        var normals = Split(p.NormalValues).ToList();
        if (normals.Count == 0 || string.IsNullOrWhiteSpace(value)) return ResultFlag.None;
        return normals.Any(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase)) ? ResultFlag.None : ResultFlag.Abnormal;
    }
}
