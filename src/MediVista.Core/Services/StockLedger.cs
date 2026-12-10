using MediVista.Core.Data;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>
/// The only place stock quantities change. Every change writes a ledger row, and stock is never allowed
/// to go below zero. Callers run inside a transaction; batches are locked (FOR UPDATE) while allocated.
/// </summary>
public class StockLedger
{
    private readonly AppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    public StockLedger(AppDbContext db, IClock clock, ICurrentUser user)
    {
        _db = db; _clock = clock; _user = user;
    }

    /// <summary>Strips print an expiry month (MM/YYYY): the medicine is good until the end of that month.</summary>
    public static DateOnly MonthEnd(DateOnly d) => new(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));

    public void Move(DrugBatch batch, StockMovementType type, decimal quantity, string? refNo, string? remarks = null)
    {
        if (quantity == 0) return;
        var after = batch.Quantity + quantity;
        if (after < 0)
            throw new BusinessException($"Not enough stock of batch {batch.BatchNo} (available {batch.Quantity:0.###}).");
        batch.Quantity = after;
        _db.StockMovements.Add(new StockMovement
        {
            At = _clock.UtcNow, Username = _user.Username, StoreId = batch.StoreId, DrugBatch = batch,
            Type = type, Quantity = quantity, BalanceAfter = after, RefNo = refNo, Remarks = remarks
        });
    }

    /// <summary>Locks and returns all batches of a drug in a store.</summary>
    public async Task<List<DrugBatch>> LockBatchesAsync(int storeId, int drugId) =>
        await _db.DrugBatches
            .FromSqlInterpolated($"SELECT *, xmin FROM \"DrugBatches\" WHERE \"StoreId\" = {storeId} AND \"DrugId\" = {drugId} FOR UPDATE")
            .ToListAsync();

    /// <summary>
    /// Picks batches for an issue: the batch asked for, or earliest expiry first (FEFO). Expired stock is never issued.
    /// </summary>
    public async Task<List<(DrugBatch Batch, decimal Qty)>> AllocateAsync(int storeId, Drug drug, decimal quantity, int? batchId)
    {
        if (quantity <= 0) throw new BusinessException($"Quantity of '{drug.Name}' must be more than zero.");
        var today = _clock.Today;
        var batches = await LockBatchesAsync(storeId, drug.Id);
        if (batchId is { } bid)
        {
            var b = batches.FirstOrDefault(x => x.Id == bid)
                    ?? throw new BusinessException($"Batch not found in this store for '{drug.Name}'.");
            if (b.ExpiryDate < today) throw new BusinessException($"Batch {b.BatchNo} of '{drug.Name}' has expired ({b.ExpiryDate:MM/yyyy}).");
            if (b.Quantity < quantity)
                throw new BusinessException($"Batch {b.BatchNo} of '{drug.Name}' has only {b.Quantity:0.###} {drug.Unit}.");
            return new() { (b, quantity) };
        }
        var usable = batches.Where(b => b.Quantity > 0 && b.ExpiryDate >= today)
            .OrderBy(b => b.ExpiryDate).ThenBy(b => b.Id).ToList();
        var available = usable.Sum(b => b.Quantity);
        if (available < quantity)
        {
            var expired = batches.Where(b => b.Quantity > 0 && b.ExpiryDate < today).Sum(b => b.Quantity);
            throw new BusinessException($"Only {available:0.###} {drug.Unit} of '{drug.Name}' in stock" +
                                        (expired > 0 ? $" ({expired:0.###} more have expired)." : "."));
        }
        var result = new List<(DrugBatch, decimal)>();
        var left = quantity;
        foreach (var b in usable)
        {
            if (left <= 0) break;
            var take = Math.Min(left, b.Quantity);
            result.Add((b, take));
            left -= take;
        }
        return result;
    }

    /// <summary>Finds (locked) or creates the batch in a store, checking the batch details agree.</summary>
    public async Task<DrugBatch> GetOrCreateBatchAsync(int storeId, int drugId, string batchNo, DateOnly expiry,
        decimal purchaseRate, decimal mrp, decimal gstPercent, int? vendorId)
    {
        var existing = (await LockBatchesAsync(storeId, drugId))
            .FirstOrDefault(b => string.Equals(b.BatchNo, batchNo, StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            // also look at batches added earlier in this same unit of work
            existing = _db.DrugBatches.Local.FirstOrDefault(b => b.StoreId == storeId && b.DrugId == drugId &&
                                                                 string.Equals(b.BatchNo, batchNo, StringComparison.OrdinalIgnoreCase));
        }
        if (existing != null)
        {
            if (existing.ExpiryDate != expiry)
                throw new BusinessException($"Batch {batchNo} is already in stock with expiry {existing.ExpiryDate:MM/yyyy}. Check the expiry.");
            if (existing.Mrp != mrp)
                throw new BusinessException($"Batch {batchNo} is already in stock with MRP {existing.Mrp:0.00}. The same batch cannot have two MRPs.");
            existing.PurchaseRate = purchaseRate;
            return existing;
        }
        var batch = new DrugBatch
        {
            StoreId = storeId, DrugId = drugId, BatchNo = batchNo, ExpiryDate = expiry, PurchaseRate = purchaseRate,
            Mrp = mrp, GstPercent = gstPercent, VendorId = vendorId
        };
        _db.DrugBatches.Add(batch);
        return batch;
    }
}
