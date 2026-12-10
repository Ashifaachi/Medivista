using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Stores, vendors, purchase orders, goods receipt, transfers, indents and stock adjustments.</summary>
public class InventoryService
{
    /// <summary>Stock expiring sooner than this needs a Manager to accept it at goods receipt.</summary>
    public const int ShortExpiryDays = 90;

    private readonly AppDbContext _db;
    private readonly NumberingService _numbers;
    private readonly AuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly StockLedger _ledger;

    public InventoryService(AppDbContext db, NumberingService numbers, AuditService audit, IClock clock, ICurrentUser user, StockLedger ledger)
    {
        _db = db; _numbers = numbers; _audit = audit; _clock = clock; _user = user; _ledger = ledger;
    }

    private async Task<string> NextNoAsync(string prefix)
    {
        var ym = _clock.Now.ToString("yyMM");
        var n = await _numbers.NextAsync($"INV-{prefix}-{ym}");
        return $"{prefix}{ym}{n:D5}";
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ================================================================ stores and vendors

    public async Task<List<StoreDto>> ListStoresAsync(bool includeInactive = false) =>
        (await _db.Stores.AsNoTracking().Where(s => includeInactive || s.IsActive).OrderBy(s => s.Type).ThenBy(s => s.Name).ToListAsync())
        .Select(ToDto).ToList();

    public async Task<StoreDto> SaveStoreAsync(int? id, StoreDto d)
    {
        var code = d.Code?.Trim().ToUpperInvariant();
        var name = d.Name?.Trim();
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) throw new BusinessException("Enter the store code and name.");
        if (await _db.Stores.AnyAsync(x => x.Id != id && x.Code == code)) throw new BusinessException($"Store code '{code}' is already used.");
        Store s;
        if (id is { } sid) s = await _db.Stores.FindAsync(sid) ?? throw new NotFoundException("Store");
        else { s = new Store(); _db.Stores.Add(s); }
        if (id != null && !d.IsActive && s.IsActive && await _db.DrugBatches.AnyAsync(b => b.StoreId == s.Id && b.Quantity > 0))
            throw new BusinessException("This store still has stock. Transfer or adjust it before closing the store.");
        s.Code = code; s.Name = name; s.Type = d.Type; s.DepartmentId = d.DepartmentId; s.IsActive = d.IsActive;
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : "Update", "Store", s.Id, $"{code} {name}");
        await _db.SaveChangesAsync();
        return ToDto(s);
    }

    public async Task<List<VendorDto>> ListVendorsAsync(string? q, bool includeInactive = false)
    {
        var query = _db.Vendors.AsNoTracking().Where(v => includeInactive || v.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(v => EF.Functions.ILike(v.Name, like) || EF.Functions.ILike(v.Code, like));
        }
        return (await query.OrderBy(v => v.Name).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<VendorDto> SaveVendorAsync(int? id, VendorDto d)
    {
        var code = d.Code?.Trim().ToUpperInvariant();
        var name = d.Name?.Trim();
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) throw new BusinessException("Enter the vendor code and name.");
        var gstin = Clean(d.Gstin)?.ToUpperInvariant();
        if (gstin != null && !System.Text.RegularExpressions.Regex.IsMatch(gstin, "^[0-9]{2}[A-Z0-9]{13}$"))
            throw new BusinessException("GSTIN must be 15 characters (2 digits for the state, then 13 letters / digits).");
        if (d.CreditDays is < 0 or > 365) throw new BusinessException("Credit days must be between 0 and 365.");
        if (await _db.Vendors.AnyAsync(x => x.Id != id && x.Code == code)) throw new BusinessException($"Vendor code '{code}' is already used.");
        Vendor v;
        if (id is { } vid) v = await _db.Vendors.FindAsync(vid) ?? throw new NotFoundException("Vendor");
        else { v = new Vendor(); _db.Vendors.Add(v); }
        v.Code = code; v.Name = name; v.Gstin = gstin; v.DrugLicenseNo = Clean(d.DrugLicenseNo); v.ContactPerson = Clean(d.ContactPerson);
        v.Phone = Clean(d.Phone); v.Email = Clean(d.Email); v.Address = Clean(d.Address); v.CreditDays = d.CreditDays; v.IsActive = d.IsActive;
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : "Update", "Vendor", v.Id, $"{code} {name}");
        await _db.SaveChangesAsync();
        return ToDto(v);
    }

    private async Task<Store> ActiveStoreAsync(int id)
    {
        var s = await _db.Stores.FindAsync(id) ?? throw new NotFoundException("Store");
        if (!s.IsActive) throw new BusinessException($"Store '{s.Name}' is closed.");
        return s;
    }

    // ================================================================ stock queries

    public async Task<List<StockSummaryDto>> GetStockAsync(int storeId, string? q, bool belowReorderOnly = false, bool includeZero = false)
    {
        var today = _clock.Today;
        var drugs = _db.Drugs.AsNoTracking().Where(d => d.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            drugs = drugs.Where(d => EF.Functions.ILike(d.Name, like) || (d.GenericName != null && EF.Functions.ILike(d.GenericName, like)));
        }
        var batches = await _db.DrugBatches.AsNoTracking().Where(b => b.StoreId == storeId && b.Quantity > 0)
            .Where(b => drugs.Any(d => d.Id == b.DrugId)).ToListAsync();
        var byDrug = batches.GroupBy(b => b.DrugId).ToDictionary(g => g.Key, g => g.ToList());
        var drugList = includeZero || belowReorderOnly
            ? await drugs.OrderBy(d => d.Name).ToListAsync()
            : await drugs.Where(d => byDrug.Keys.Contains(d.Id)).OrderBy(d => d.Name).ToListAsync();

        var ids = drugList.Select(d => d.Id).ToList();
        var lastRates = (await _db.GrnItems.AsNoTracking().Where(i => ids.Contains(i.DrugId))
                .GroupBy(i => i.DrugId).Select(g => g.OrderByDescending(i => i.Id).Select(i => new { i.DrugId, i.PurchaseRate }).First())
                .ToListAsync())
            .ToDictionary(x => x.DrugId, x => x.PurchaseRate);
        var rows = drugList.Select(d =>
        {
            var bs = byDrug.GetValueOrDefault(d.Id) ?? new();
            var good = bs.Where(b => b.ExpiryDate >= today).OrderBy(b => b.ExpiryDate).ToList();
            return new StockSummaryDto
            {
                DrugId = d.Id, DrugName = d.Name, GenericName = d.GenericName, Unit = d.Unit, Schedule = d.Schedule,
                IsConsumable = d.IsConsumable, Quantity = bs.Sum(b => b.Quantity), SaleableQuantity = good.Sum(b => b.Quantity),
                ReorderLevel = d.ReorderLevel, StockValue = Money.R(bs.Sum(b => b.Quantity * b.PurchaseRate)),
                NearestExpiry = bs.Count == 0 ? null : bs.Min(b => b.ExpiryDate), Mrp = good.FirstOrDefault()?.Mrp,
                Batches = bs.Count, LastPurchaseRate = lastRates.TryGetValue(d.Id, out var lr) ? lr : null
            };
        });
        if (belowReorderOnly) rows = rows.Where(r => r.BelowReorder);
        return rows.ToList();
    }

    public async Task<List<StockBatchDto>> GetBatchesAsync(int? storeId, int? drugId, bool includeEmpty = false)
    {
        var query = _db.DrugBatches.AsNoTracking().Include(b => b.Drug).Include(b => b.Store).AsQueryable();
        if (storeId is { } s) query = query.Where(b => b.StoreId == s);
        if (drugId is { } d) query = query.Where(b => b.DrugId == d);
        if (!includeEmpty) query = query.Where(b => b.Quantity > 0);
        var list = await query.OrderBy(b => b.Drug.Name).ThenBy(b => b.ExpiryDate).Take(2000).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    /// <summary>Batches with stock that expire within the given days (already expired ones first).</summary>
    public async Task<List<StockBatchDto>> ExpiryAlertsAsync(int days, int? storeId)
    {
        var limit = _clock.Today.AddDays(Math.Clamp(days, 0, 730));
        var query = _db.DrugBatches.AsNoTracking().Include(b => b.Drug).Include(b => b.Store)
            .Where(b => b.Quantity > 0 && b.ExpiryDate <= limit);
        if (storeId is { } s) query = query.Where(b => b.StoreId == s);
        return (await query.OrderBy(b => b.ExpiryDate).ThenBy(b => b.Drug.Name).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<List<StockMovementDto>> MovementsAsync(int? storeId, int? drugId, int? batchId, DateOnly? from, DateOnly? to, int take = 500)
    {
        var query = _db.StockMovements.AsNoTracking().Include(m => m.DrugBatch).ThenInclude(b => b.Drug)
            .Include(m => m.DrugBatch).ThenInclude(b => b.Store).AsQueryable();
        if (storeId is { } s) query = query.Where(m => m.StoreId == s);
        if (drugId is { } d) query = query.Where(m => m.DrugBatch.DrugId == d);
        if (batchId is { } b) query = query.Where(m => m.DrugBatchId == b);
        if (from is { } f) { var u = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue)); query = query.Where(m => m.At >= u); }
        if (to is { } t) { var u = _clock.ToUtc(t.AddDays(1).ToDateTime(TimeOnly.MinValue)); query = query.Where(m => m.At < u); }
        var rows = await query.OrderByDescending(m => m.Id).Take(Math.Clamp(take, 1, 5000)).ToListAsync();
        return rows.Select(m => new StockMovementDto
        {
            Id = m.Id, At = _clock.ToLocal(m.At), Username = m.Username, StoreName = m.DrugBatch.Store.Name,
            DrugName = m.DrugBatch.Drug.Name, BatchNo = m.DrugBatch.BatchNo, Type = m.Type, Quantity = m.Quantity,
            BalanceAfter = m.BalanceAfter, RefNo = m.RefNo, Remarks = m.Remarks
        }).ToList();
    }

    // ================================================================ adjustments

    public Task<StockBatchDto> AdjustAsync(StockAdjustmentRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for the stock adjustment.");
        if (r.QuantityChange == 0) throw new BusinessException("Enter the quantity to add or remove.");
        var batch = await _db.DrugBatches
            .FromSqlInterpolated($"SELECT *, xmin FROM \"DrugBatches\" WHERE \"Id\" = {r.DrugBatchId} FOR UPDATE")
            .FirstOrDefaultAsync() ?? throw new NotFoundException("Batch");
        var no = await NextNoAsync("ADJ");
        _ledger.Move(batch, StockMovementType.Adjustment, r.QuantityChange, no, r.Reason.Trim());
        _db.StockAdjustments.Add(new StockAdjustment
        {
            AdjustmentNo = no, DrugBatch = batch, QuantityChange = r.QuantityChange, Reason = r.Reason.Trim()
        });
        _audit.Log("StockAdjust", "DrugBatch", batch.Id, $"{no} {r.QuantityChange:+0.###;-0.###}: {r.Reason.Trim()}");
        await _db.SaveChangesAsync();
        return (await GetBatchesAsync(null, null, includeEmpty: true)).First(b => b.Id == batch.Id);
    });

    // ================================================================ purchase returns

    private IQueryable<PurchaseReturn> ReturnQuery() => _db.PurchaseReturns
        .Include(r => r.Vendor).Include(r => r.Store).Include(r => r.Items).ThenInclude(i => i.DrugBatch).ThenInclude(b => b.Drug);

    public async Task<PurchaseReturnDto> GetPurchaseReturnAsync(int id) =>
        ToDto(await ReturnQuery().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id) ?? throw new NotFoundException("Purchase return"));

    public async Task<List<PurchaseReturnDto>> ListPurchaseReturnsAsync(DateOnly from, DateOnly to)
    {
        var f = _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var t = _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        return (await ReturnQuery().AsNoTracking().Where(r => r.ReturnedAt >= f && r.ReturnedAt < t)
            .OrderByDescending(r => r.Id).ToListAsync()).Select(ToDto).ToList();
    }

    /// <summary>Sends stock back to the vendor at the purchase rate; the vendor owes the amount (debit note).</summary>
    public Task<PurchaseReturnDto> ReturnToVendorAsync(PurchaseReturnRequest r) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new BusinessException("Enter the reason for returning the stock.");
        var vendor = await _db.Vendors.FindAsync(r.VendorId) ?? throw new NotFoundException("Vendor");
        var store = await _db.Stores.FindAsync(r.StoreId) ?? throw new NotFoundException("Store");
        var lines = r.Items.Where(i => i.Quantity > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Enter the quantity to return.");
        if (lines.GroupBy(i => i.DrugBatchId).Any(g => g.Count() > 1)) throw new BusinessException("A batch is listed twice. Combine the quantities.");

        var no = await NextNoAsync("PRT");
        var ret = new PurchaseReturn { ReturnNo = no, VendorId = vendor.Id, StoreId = store.Id, ReturnedAt = _clock.UtcNow, Reason = r.Reason.Trim() };
        foreach (var l in lines)
        {
            var batch = await _db.DrugBatches
                .FromSqlInterpolated($"SELECT *, xmin FROM \"DrugBatches\" WHERE \"Id\" = {l.DrugBatchId} FOR UPDATE")
                .FirstOrDefaultAsync() ?? throw new NotFoundException("Batch");
            await _db.Entry(batch).Reference(b => b.Drug).LoadAsync();
            if (batch.StoreId != store.Id) throw new BusinessException($"Batch {batch.BatchNo} is not in {store.Name}.");
            if (batch.VendorId is { } bv && bv != vendor.Id)
                throw new BusinessException($"Batch {batch.BatchNo} of '{batch.Drug.Name}' was bought from another vendor.");
            if (l.Quantity > batch.Quantity)
                throw new BusinessException($"Only {batch.Quantity:0.###} of '{batch.Drug.Name}' batch {batch.BatchNo} is in stock.");
            _ledger.Move(batch, StockMovementType.PurchaseReturn, -l.Quantity, no, ret.Reason);
            var taxable = Money.R(l.Quantity * batch.PurchaseRate);
            var gst = Money.R(taxable * batch.GstPercent / 100);
            ret.Items.Add(new PurchaseReturnItem
            {
                DrugBatch = batch, Quantity = l.Quantity, Rate = batch.PurchaseRate, GstPercent = batch.GstPercent,
                TaxableAmount = taxable, GstAmount = gst
            });
        }
        ret.TaxableAmount = ret.Items.Sum(i => i.TaxableAmount);
        ret.GstAmount = ret.Items.Sum(i => i.GstAmount);
        ret.TotalAmount = ret.TaxableAmount + ret.GstAmount;
        _db.PurchaseReturns.Add(ret);
        _audit.Log("PurchaseReturn", "Vendor", vendor.Id, $"{no} ₹{ret.TotalAmount}: {ret.Reason}");
        await _db.SaveChangesAsync();
        return await GetPurchaseReturnAsync(ret.Id);
    });

    private PurchaseReturnDto ToDto(PurchaseReturn r) => new()
    {
        Id = r.Id, ReturnNo = r.ReturnNo, VendorId = r.VendorId, VendorName = r.Vendor?.Name ?? "", StoreId = r.StoreId,
        StoreName = r.Store?.Name ?? "", ReturnedAt = _clock.ToLocal(r.ReturnedAt), Reason = r.Reason,
        TaxableAmount = r.TaxableAmount, GstAmount = r.GstAmount, TotalAmount = r.TotalAmount, CreatedBy = r.CreatedBy,
        Items = r.Items.Select(i => new PurchaseReturnItemDto
        {
            DrugBatchId = i.DrugBatchId, DrugName = i.DrugBatch?.Drug?.Name ?? "", BatchNo = i.DrugBatch?.BatchNo ?? "",
            ExpiryDate = i.DrugBatch?.ExpiryDate ?? default, Quantity = i.Quantity, Rate = i.Rate, GstPercent = i.GstPercent,
            TaxableAmount = i.TaxableAmount, GstAmount = i.GstAmount
        }).ToList()
    };

    // ================================================================ purchase orders

    private IQueryable<PurchaseOrder> PoQuery() => _db.PurchaseOrders
        .Include(p => p.Vendor).Include(p => p.Store).Include(p => p.Items).ThenInclude(i => i.Drug);

    public async Task<PurchaseOrderDto> GetPoAsync(int id) =>
        ToDto(await PoQuery().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException("Purchase order"));

    public async Task<List<PurchaseOrderDto>> ListPosAsync(PurchaseOrderStatus? status, int? vendorId, bool openOnly = false)
    {
        var query = PoQuery().AsNoTracking().AsQueryable();
        if (status is { } s) query = query.Where(p => p.Status == s);
        if (vendorId is { } v) query = query.Where(p => p.VendorId == v);
        if (openOnly) query = query.Where(p => p.Status == PurchaseOrderStatus.Approved || p.Status == PurchaseOrderStatus.PartlyReceived);
        return (await query.OrderByDescending(p => p.Id).Take(300).ToListAsync()).Select(ToDto).ToList();
    }

    public Task<PurchaseOrderDto> SavePoAsync(int? id, SavePurchaseOrderRequest r) => _db.InTransactionAsync(async () =>
    {
        var vendor = await _db.Vendors.FindAsync(r.VendorId) ?? throw new NotFoundException("Vendor");
        if (!vendor.IsActive) throw new BusinessException($"Vendor '{vendor.Name}' is inactive.");
        await ActiveStoreAsync(r.StoreId);
        var lines = r.Items.Where(i => i.DrugId > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Add at least one medicine to the purchase order.");
        if (lines.GroupBy(i => i.DrugId).Any(g => g.Count() > 1)) throw new BusinessException("A medicine is listed twice. Combine the quantities.");
        if (r.ExpectedDate is { } ed && ed < _clock.Today) throw new BusinessException("Expected date cannot be in the past.");

        PurchaseOrder po;
        if (id is { } pid)
        {
            po = await _db.PurchaseOrders.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == pid) ?? throw new NotFoundException("Purchase order");
            if (po.Status != PurchaseOrderStatus.Draft) throw new BusinessException("Only a draft purchase order can be changed.");
            _db.PurchaseOrderItems.RemoveRange(po.Items);
            po.Items.Clear();
        }
        else
        {
            po = new PurchaseOrder { PoNo = await NextNoAsync("PO"), Status = PurchaseOrderStatus.Draft, OrderDate = _clock.Today };
            _db.PurchaseOrders.Add(po);
        }
        po.VendorId = vendor.Id; po.StoreId = r.StoreId; po.ExpectedDate = r.ExpectedDate; po.Remarks = Clean(r.Remarks);
        var drugIds = lines.Select(l => l.DrugId).ToList();
        var drugs = await _db.Drugs.Where(d => drugIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        foreach (var l in lines)
        {
            var drug = drugs.GetValueOrDefault(l.DrugId) ?? throw new NotFoundException("Drug");
            if (l.Quantity <= 0) throw new BusinessException($"Quantity of '{drug.Name}' must be more than zero.");
            if (l.Rate < 0) throw new BusinessException($"Rate of '{drug.Name}' cannot be negative.");
            var gst = l.GstPercent > 0 ? l.GstPercent : drug.GstPercent;
            po.Items.Add(new PurchaseOrderItem
            {
                DrugId = drug.Id, Quantity = l.Quantity, Rate = l.Rate, GstPercent = gst,
                Amount = Money.R(l.Quantity * l.Rate * (1 + gst / 100m))
            });
        }
        po.TotalAmount = po.Items.Sum(i => i.Amount);
        await _db.SaveChangesAsync();
        _audit.Log(id == null ? "Create" : "Update", "PurchaseOrder", po.Id, $"{po.PoNo} {vendor.Name} {po.TotalAmount}");
        await _db.SaveChangesAsync();
        return await GetPoAsync(po.Id);
    });

    public Task<PurchaseOrderDto> ApprovePoAsync(int id) => _db.InTransactionAsync(async () =>
    {
        var po = await _db.PurchaseOrders.FindAsync(id) ?? throw new NotFoundException("Purchase order");
        if (po.Status != PurchaseOrderStatus.Draft) throw new BusinessException("Only a draft purchase order can be approved.");
        if (po.CreatedBy != null && po.CreatedBy == _user.Username && _user.Role != Roles.Admin)
            throw new BusinessException("A purchase order must be approved by someone other than the person who made it.");
        po.Status = PurchaseOrderStatus.Approved;
        po.ApprovedBy = _user.Username;
        po.ApprovedAt = _clock.UtcNow;
        _audit.Log("Approve", "PurchaseOrder", po.Id, po.PoNo);
        await _db.SaveChangesAsync();
        return await GetPoAsync(id);
    });

    public Task<PurchaseOrderDto> CancelPoAsync(int id, string? reason) => _db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for cancelling.");
        var po = await _db.PurchaseOrders.FindAsync(id) ?? throw new NotFoundException("Purchase order");
        if (po.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
            throw new BusinessException($"This purchase order is already {po.Status.ToString().ToLower()}.");
        po.Status = PurchaseOrderStatus.Cancelled;   // a partly received PO is closed: nothing more will come
        po.Remarks = string.Join(" | ", new[] { po.Remarks, "Cancelled: " + reason.Trim() }.Where(x => x != null));
        _audit.Log("Cancel", "PurchaseOrder", po.Id, $"{po.PoNo}: {reason}");
        await _db.SaveChangesAsync();
        return await GetPoAsync(id);
    });

    // ================================================================ goods receipt

    private IQueryable<Grn> GrnQuery() => _db.Grns.Include(g => g.Vendor).Include(g => g.Store).Include(g => g.PurchaseOrder)
        .Include(g => g.Items).ThenInclude(i => i.Drug);

    public async Task<GrnDto> GetGrnAsync(int id) =>
        ToDto(await GrnQuery().AsNoTracking().FirstOrDefaultAsync(g => g.Id == id) ?? throw new NotFoundException("GRN"));

    public async Task<List<GrnDto>> ListGrnsAsync(DateOnly? from, DateOnly? to, int? vendorId)
    {
        var query = GrnQuery().AsNoTracking().AsQueryable();
        if (from is { } f) { var u = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue)); query = query.Where(g => g.ReceivedAt >= u); }
        if (to is { } t) { var u = _clock.ToUtc(t.AddDays(1).ToDateTime(TimeOnly.MinValue)); query = query.Where(g => g.ReceivedAt < u); }
        if (vendorId is { } v) query = query.Where(g => g.VendorId == v);
        return (await query.OrderByDescending(g => g.Id).Take(300).ToListAsync()).Select(ToDto).ToList();
    }

    public Task<GrnDto> CreateGrnAsync(CreateGrnRequest r) => _db.InTransactionAsync(async () =>
    {
        var vendor = await _db.Vendors.FindAsync(r.VendorId) ?? throw new NotFoundException("Vendor");
        if (!vendor.IsActive) throw new BusinessException($"Vendor '{vendor.Name}' is inactive.");
        var store = await ActiveStoreAsync(r.StoreId);
        var invoiceNo = r.InvoiceNo?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(invoiceNo)) throw new BusinessException("Enter the vendor's invoice number.");
        if (r.InvoiceDate > _clock.Today) throw new BusinessException("Invoice date cannot be in the future.");
        if (await _db.Grns.AnyAsync(g => g.VendorId == vendor.Id && g.InvoiceNo == invoiceNo))
            throw new BusinessException($"Invoice {invoiceNo} of {vendor.Name} is already entered.");
        if (r.Items.Count == 0) throw new BusinessException("Add the medicines received.");

        PurchaseOrder? po = null;
        if (r.PurchaseOrderId is { } poId)
        {
            po = await _db.PurchaseOrders.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == poId) ?? throw new NotFoundException("Purchase order");
            if (po.Status is not (PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartlyReceived))
                throw new BusinessException($"Purchase order {po.PoNo} is {po.Status} — goods can be received only on an approved order.");
            if (po.VendorId != vendor.Id || po.StoreId != store.Id)
                throw new BusinessException($"Purchase order {po.PoNo} is for a different vendor or store.");
        }

        var grn = new Grn
        {
            GrnNo = await NextNoAsync("GRN"), VendorId = vendor.Id, StoreId = store.Id, PurchaseOrderId = po?.Id,
            InvoiceNo = invoiceNo, InvoiceDate = r.InvoiceDate, ReceivedAt = _clock.UtcNow, Remarks = Clean(r.Remarks)
        };
        _db.Grns.Add(grn);

        var canApprove = Policies.Allows(Policies.PurchaseApproval, _user.Role);
        var today = _clock.Today;
        var drugIds = r.Items.Select(i => i.DrugId).Distinct().ToList();
        var drugs = await _db.Drugs.Where(d => drugIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        var batches = new List<(DrugBatch Batch, decimal Qty, GrnItem Item)>();
        foreach (var i in r.Items)
        {
            var drug = drugs.GetValueOrDefault(i.DrugId) ?? throw new NotFoundException("Drug");
            var batchNo = i.BatchNo?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(batchNo)) throw new BusinessException($"Enter the batch number of '{drug.Name}'.");
            if (i.Quantity <= 0) throw new BusinessException($"Quantity of '{drug.Name}' must be more than zero.");
            if (i.FreeQuantity < 0) throw new BusinessException($"Free quantity of '{drug.Name}' cannot be negative.");
            if (i.PurchaseRate < 0 || i.Mrp <= 0) throw new BusinessException($"Enter the purchase rate and MRP of '{drug.Name}'.");
            var gst = i.GstPercent ?? drug.GstPercent;
            if (gst is not (0 or 5 or 12 or 18 or 28)) throw new BusinessException($"GST of '{drug.Name}' must be 0, 5, 12, 18 or 28 %.");
            var expiry = StockLedger.MonthEnd(i.ExpiryDate);
            if (expiry < today) throw new BusinessException($"Batch {batchNo} of '{drug.Name}' has already expired. Do not accept it.");
            if (expiry < today.AddDays(ShortExpiryDays) && !canApprove)
                throw new BusinessException($"Batch {batchNo} of '{drug.Name}' expires on {expiry:MM/yyyy} (within {ShortExpiryDays} days). A Manager must accept short-expiry stock.");
            var landed = i.PurchaseRate * (1 + gst / 100m);
            if (i.Mrp < Math.Round(landed, 2))
                throw new BusinessException($"MRP of '{drug.Name}' ({i.Mrp:0.00}) is less than its cost with GST ({landed:0.00}). Check the rate and MRP.");

            if (po != null)
            {
                var poi = i.PurchaseOrderItemId is { } poiId
                    ? po.Items.FirstOrDefault(x => x.Id == poiId) ?? throw new BusinessException($"'{drug.Name}' is not on purchase order {po.PoNo}.")
                    : po.Items.FirstOrDefault(x => x.DrugId == drug.Id) ?? throw new BusinessException($"'{drug.Name}' is not on purchase order {po.PoNo}.");
                if (poi.DrugId != drug.Id) throw new BusinessException($"'{drug.Name}' does not match the purchase order line.");
                var pending = poi.Quantity - poi.ReceivedQuantity;
                if (i.Quantity > pending)
                    throw new BusinessException($"Only {pending:0.###} of '{drug.Name}' is pending on {po.PoNo}; {i.Quantity:0.###} received. Extra stock needs a new order.");
                poi.ReceivedQuantity += i.Quantity;
                i.PurchaseOrderItemId = poi.Id;
            }

            var batch = await _ledger.GetOrCreateBatchAsync(store.Id, drug.Id, batchNo, expiry, i.PurchaseRate, i.Mrp, gst, vendor.Id);
            var taxable = Money.R(i.Quantity * i.PurchaseRate);
            var item = new GrnItem
            {
                DrugId = drug.Id, PurchaseOrderItemId = i.PurchaseOrderItemId, BatchNo = batchNo, ExpiryDate = expiry,
                Quantity = i.Quantity, FreeQuantity = i.FreeQuantity, PurchaseRate = i.PurchaseRate, Mrp = i.Mrp, GstPercent = gst,
                TaxableAmount = taxable, GstAmount = Money.R(taxable * gst / 100m)
            };
            grn.Items.Add(item);
            batches.Add((batch, i.Quantity + i.FreeQuantity, item));
        }
        grn.TaxableAmount = grn.Items.Sum(x => x.TaxableAmount);
        grn.GstAmount = grn.Items.Sum(x => x.GstAmount);
        grn.TotalAmount = grn.TaxableAmount + grn.GstAmount;

        foreach (var (batch, qty, _) in batches)
            _ledger.Move(batch, StockMovementType.Receipt, qty, grn.GrnNo, $"{vendor.Name} inv {invoiceNo}");
        await _db.SaveChangesAsync();
        foreach (var (batch, _, item) in batches) item.DrugBatchId = batch.Id;

        if (po != null)
            po.Status = po.Items.All(x => x.ReceivedQuantity >= x.Quantity) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartlyReceived;
        _audit.Log("Create", "Grn", grn.Id, $"{grn.GrnNo} {vendor.Name} inv {invoiceNo} total {grn.TotalAmount}");
        await _db.SaveChangesAsync();
        return await GetGrnAsync(grn.Id);
    });

    // ================================================================ transfers

    public async Task<StockTransferDto> GetTransferAsync(int id)
    {
        var t = await _db.StockTransfers.AsNoTracking().Include(x => x.FromStore).Include(x => x.ToStore)
                    .Include(x => x.Items).ThenInclude(i => i.Drug).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NotFoundException("Transfer");
        var indentNo = t.IndentId is { } iid ? await _db.Indents.Where(x => x.Id == iid).Select(x => x.IndentNo).FirstOrDefaultAsync() : null;
        return ToDto(t, indentNo);
    }

    public async Task<List<StockTransferDto>> ListTransfersAsync(int? storeId, DateOnly? from, DateOnly? to)
    {
        var query = _db.StockTransfers.AsNoTracking().Include(x => x.FromStore).Include(x => x.ToStore)
            .Include(x => x.Items).ThenInclude(i => i.Drug).AsQueryable();
        if (storeId is { } s) query = query.Where(x => x.FromStoreId == s || x.ToStoreId == s);
        if (from is { } f) { var u = _clock.ToUtc(f.ToDateTime(TimeOnly.MinValue)); query = query.Where(x => x.TransferredAt >= u); }
        if (to is { } tt) { var u = _clock.ToUtc(tt.AddDays(1).ToDateTime(TimeOnly.MinValue)); query = query.Where(x => x.TransferredAt < u); }
        return (await query.OrderByDescending(x => x.Id).Take(300).ToListAsync()).Select(x => ToDto(x, null)).ToList();
    }

    public Task<StockTransferDto> TransferAsync(CreateTransferRequest r) => _db.InTransactionAsync(async () =>
    {
        if (r.FromStoreId == r.ToStoreId) throw new BusinessException("Choose two different stores.");
        var from = await ActiveStoreAsync(r.FromStoreId);
        var to = await ActiveStoreAsync(r.ToStoreId);
        var lines = r.Items.Where(i => i.Quantity > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Add the medicines to transfer.");

        Indent? indent = null;
        if (r.IndentId is { } iid)
        {
            indent = await _db.Indents.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == iid) ?? throw new NotFoundException("Indent");
            if (indent.Status is not (IndentStatus.Pending or IndentStatus.PartlyIssued))
                throw new BusinessException($"Indent {indent.IndentNo} is {indent.Status}.");
            if (indent.ToStoreId != from.Id || indent.FromStoreId != to.Id)
                throw new BusinessException($"Indent {indent.IndentNo} is not between these two stores.");
        }

        var t = new StockTransfer
        {
            TransferNo = await NextNoAsync("STN"), FromStoreId = from.Id, ToStoreId = to.Id, IndentId = indent?.Id,
            TransferredAt = _clock.UtcNow, Remarks = Clean(r.Remarks)
        };
        _db.StockTransfers.Add(t);
        var moves = new List<(DrugBatch Src, DrugBatch Dst, decimal Qty, StockTransferItem Item)>();
        foreach (var line in lines)
        {
            var drug = await _db.Drugs.FindAsync(line.DrugId) ?? throw new NotFoundException("Drug");
            if (indent != null)
            {
                var ii = indent.Items.FirstOrDefault(x => x.DrugId == drug.Id)
                         ?? throw new BusinessException($"'{drug.Name}' was not asked for in indent {indent.IndentNo}.");
                var pending = ii.Quantity - ii.IssuedQuantity;
                if (line.Quantity > pending) throw new BusinessException($"Only {pending:0.###} of '{drug.Name}' is pending on the indent.");
                ii.IssuedQuantity += line.Quantity;
            }
            foreach (var (src, qty) in await _ledger.AllocateAsync(from.Id, drug, line.Quantity, line.DrugBatchId))
            {
                var dst = await _ledger.GetOrCreateBatchAsync(to.Id, drug.Id, src.BatchNo, src.ExpiryDate, src.PurchaseRate, src.Mrp, src.GstPercent, src.VendorId);
                var item = new StockTransferItem
                {
                    DrugId = drug.Id, FromBatchId = src.Id, BatchNo = src.BatchNo, ExpiryDate = src.ExpiryDate,
                    Quantity = qty, PurchaseRate = src.PurchaseRate
                };
                t.Items.Add(item);
                moves.Add((src, dst, qty, item));
            }
        }
        t.TotalValue = Money.R(t.Items.Sum(i => i.Quantity * i.PurchaseRate));
        foreach (var (src, dst, qty, _) in moves)
        {
            _ledger.Move(src, StockMovementType.TransferOut, -qty, t.TransferNo, "To " + to.Name);
            _ledger.Move(dst, StockMovementType.TransferIn, qty, t.TransferNo, "From " + from.Name);
        }
        await _db.SaveChangesAsync();
        foreach (var (_, dst, _, item) in moves) item.ToBatchId = dst.Id;
        if (indent != null)
            indent.Status = indent.Items.All(x => x.IssuedQuantity >= x.Quantity) ? IndentStatus.Issued : IndentStatus.PartlyIssued;
        _audit.Log("Create", "StockTransfer", t.Id, $"{t.TransferNo} {from.Code} → {to.Code} value {t.TotalValue}");
        await _db.SaveChangesAsync();
        return await GetTransferAsync(t.Id);
    });

    // ================================================================ indents

    private IQueryable<Indent> IndentQuery() => _db.Indents.Include(x => x.FromStore).Include(x => x.ToStore).Include(x => x.Items).ThenInclude(i => i.Drug);

    public async Task<IndentDto> GetIndentAsync(int id) =>
        ToDto(await IndentQuery().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("Indent"));

    public async Task<List<IndentDto>> ListIndentsAsync(int? storeId, bool openOnly)
    {
        var query = IndentQuery().AsNoTracking().AsQueryable();
        if (storeId is { } s) query = query.Where(x => x.FromStoreId == s || x.ToStoreId == s);
        if (openOnly) query = query.Where(x => x.Status == IndentStatus.Pending || x.Status == IndentStatus.PartlyIssued);
        return (await query.OrderByDescending(x => x.Id).Take(300).ToListAsync()).Select(ToDto).ToList();
    }

    public Task<IndentDto> CreateIndentAsync(CreateIndentRequest r) => _db.InTransactionAsync(async () =>
    {
        if (r.FromStoreId == r.ToStoreId) throw new BusinessException("Choose two different stores.");
        await ActiveStoreAsync(r.FromStoreId);
        await ActiveStoreAsync(r.ToStoreId);
        var lines = r.Items.Where(i => i.DrugId > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Add the medicines needed.");
        if (lines.GroupBy(i => i.DrugId).Any(g => g.Count() > 1)) throw new BusinessException("A medicine is listed twice. Combine the quantities.");
        var indent = new Indent
        {
            IndentNo = await NextNoAsync("IND"), FromStoreId = r.FromStoreId, ToStoreId = r.ToStoreId,
            Status = IndentStatus.Pending, Remarks = Clean(r.Remarks)
        };
        foreach (var l in lines)
        {
            var drug = await _db.Drugs.FindAsync(l.DrugId) ?? throw new NotFoundException("Drug");
            if (l.Quantity <= 0) throw new BusinessException($"Quantity of '{drug.Name}' must be more than zero.");
            indent.Items.Add(new IndentItem { DrugId = drug.Id, Quantity = l.Quantity });
        }
        _db.Indents.Add(indent);
        await _db.SaveChangesAsync();
        _audit.Log("Create", "Indent", indent.Id, indent.IndentNo);
        await _db.SaveChangesAsync();
        return await GetIndentAsync(indent.Id);
    });

    public Task<IndentDto> CloseIndentAsync(int id, bool reject, string? reason) => _db.InTransactionAsync(async () =>
    {
        var indent = await _db.Indents.FindAsync(id) ?? throw new NotFoundException("Indent");
        if (indent.Status is not (IndentStatus.Pending or IndentStatus.PartlyIssued))
            throw new BusinessException($"Indent {indent.IndentNo} is already {indent.Status}.");
        if (reject && string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Enter the reason for rejecting the indent.");
        indent.Status = reject ? IndentStatus.Rejected : IndentStatus.Cancelled;
        indent.RejectReason = Clean(reason);
        _audit.Log(reject ? "Reject" : "Cancel", "Indent", indent.Id, $"{indent.IndentNo}: {reason}");
        await _db.SaveChangesAsync();
        return await GetIndentAsync(id);
    });

    // ================================================================ mapping

    private static StoreDto ToDto(Store s) => new()
    {
        Id = s.Id, Code = s.Code, Name = s.Name, Type = s.Type, DepartmentId = s.DepartmentId, IsActive = s.IsActive
    };

    private static VendorDto ToDto(Vendor v) => new()
    {
        Id = v.Id, Code = v.Code, Name = v.Name, Gstin = v.Gstin, DrugLicenseNo = v.DrugLicenseNo, ContactPerson = v.ContactPerson,
        Phone = v.Phone, Email = v.Email, Address = v.Address, CreditDays = v.CreditDays, IsActive = v.IsActive
    };

    private StockBatchDto ToDto(DrugBatch b) => new()
    {
        Id = b.Id, StoreId = b.StoreId, StoreName = b.Store?.Name ?? "", DrugId = b.DrugId, DrugName = b.Drug?.Name ?? "",
        GenericName = b.Drug?.GenericName, Unit = b.Drug?.Unit ?? "", Schedule = b.Drug?.Schedule ?? DrugSchedule.None,
        BatchNo = b.BatchNo, ExpiryDate = b.ExpiryDate, PurchaseRate = b.PurchaseRate, Mrp = b.Mrp, GstPercent = b.GstPercent,
        Quantity = b.Quantity, DaysToExpiry = b.ExpiryDate.DayNumber - _clock.Today.DayNumber, VendorId = b.VendorId
    };

    private static PurchaseOrderDto ToDto(PurchaseOrder p) => new()
    {
        Id = p.Id, PoNo = p.PoNo, VendorId = p.VendorId, VendorName = p.Vendor?.Name ?? "", StoreId = p.StoreId,
        StoreName = p.Store?.Name ?? "", Status = p.Status, OrderDate = p.OrderDate, ExpectedDate = p.ExpectedDate,
        Remarks = p.Remarks, TotalAmount = p.TotalAmount, CreatedBy = p.CreatedBy, ApprovedBy = p.ApprovedBy,
        Items = p.Items.OrderBy(i => i.Id).Select(i => new PurchaseOrderItemDto
        {
            Id = i.Id, DrugId = i.DrugId, DrugName = i.Drug?.Name ?? "", Quantity = i.Quantity, Rate = i.Rate,
            GstPercent = i.GstPercent, Amount = i.Amount, ReceivedQuantity = i.ReceivedQuantity
        }).ToList()
    };

    private GrnDto ToDto(Grn g) => new()
    {
        Id = g.Id, GrnNo = g.GrnNo, VendorId = g.VendorId, VendorName = g.Vendor?.Name ?? "", StoreId = g.StoreId,
        StoreName = g.Store?.Name ?? "", PoNo = g.PurchaseOrder?.PoNo, InvoiceNo = g.InvoiceNo, InvoiceDate = g.InvoiceDate,
        ReceivedAt = _clock.ToLocal(g.ReceivedAt), TaxableAmount = g.TaxableAmount, GstAmount = g.GstAmount,
        TotalAmount = g.TotalAmount, Remarks = g.Remarks, CreatedBy = g.CreatedBy,
        Items = g.Items.OrderBy(i => i.Id).Select(i => new GrnItemDto
        {
            Id = i.Id, DrugId = i.DrugId, DrugName = i.Drug?.Name ?? "", PurchaseOrderItemId = i.PurchaseOrderItemId,
            BatchNo = i.BatchNo, ExpiryDate = i.ExpiryDate, Quantity = i.Quantity, FreeQuantity = i.FreeQuantity,
            PurchaseRate = i.PurchaseRate, Mrp = i.Mrp, GstPercent = i.GstPercent, TaxableAmount = i.TaxableAmount, GstAmount = i.GstAmount
        }).ToList()
    };

    private StockTransferDto ToDto(StockTransfer t, string? indentNo) => new()
    {
        Id = t.Id, TransferNo = t.TransferNo, FromStoreId = t.FromStoreId, FromStoreName = t.FromStore?.Name ?? "",
        ToStoreId = t.ToStoreId, ToStoreName = t.ToStore?.Name ?? "", IndentNo = indentNo,
        TransferredAt = _clock.ToLocal(t.TransferredAt), Remarks = t.Remarks, TotalValue = t.TotalValue, CreatedBy = t.CreatedBy,
        Items = t.Items.OrderBy(i => i.Id).Select(i => new StockTransferItemDto
        {
            DrugId = i.DrugId, DrugName = i.Drug?.Name ?? "", BatchNo = i.BatchNo, ExpiryDate = i.ExpiryDate,
            Quantity = i.Quantity, PurchaseRate = i.PurchaseRate
        }).ToList()
    };

    private IndentDto ToDto(Indent x) => new()
    {
        Id = x.Id, IndentNo = x.IndentNo, FromStoreId = x.FromStoreId, FromStoreName = x.FromStore?.Name ?? "",
        ToStoreId = x.ToStoreId, ToStoreName = x.ToStore?.Name ?? "", Status = x.Status, Remarks = x.Remarks,
        RejectReason = x.RejectReason, CreatedAt = _clock.ToLocal(x.CreatedAt), CreatedBy = x.CreatedBy,
        Items = x.Items.OrderBy(i => i.Id).Select(i => new IndentItemDto
        {
            Id = i.Id, DrugId = i.DrugId, DrugName = i.Drug?.Name ?? "", Quantity = i.Quantity, IssuedQuantity = i.IssuedQuantity
        }).ToList()
    };
}
