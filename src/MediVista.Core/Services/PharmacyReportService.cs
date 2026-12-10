using MediVista.Core.Data;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Services;

/// <summary>Pharmacy and store reports: sales with GST by rate, purchase register, stock valuation.</summary>
public class PharmacyReportService
{
    private readonly AppDbContext _db;
    private readonly IClock _clock;

    public PharmacyReportService(AppDbContext db, IClock clock) { _db = db; _clock = clock; }

    private (DateTime From, DateTime To) Range(DateOnly from, DateOnly to)
    {
        if (to < from) throw new BusinessException("The 'to' date is before the 'from' date.");
        if (to.DayNumber - from.DayNumber > 366) throw new BusinessException("Choose a period of one year or less.");
        return (_clock.ToUtc(from.ToDateTime(TimeOnly.MinValue)), _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)));
    }

    /// <summary>Taxable value and GST inside a GST-inclusive amount.</summary>
    private static (decimal Taxable, decimal Tax) Split(decimal amount, decimal gst)
    {
        var tax = Money.R(amount * gst / (100 + gst));
        return (amount - tax, tax);
    }

    public async Task<PharmacySalesReport> SalesAsync(DateOnly from, DateOnly to, int? storeId)
    {
        var (f, t) = Range(from, to);
        var bills = await _db.Bills.AsNoTracking().Include(b => b.Items)
            .Where(b => b.BillType == BillType.Pharmacy && b.Status == BillStatus.Finalized && b.BillDate >= f && b.BillDate < t)
            .Where(b => storeId == null || b.StoreId == storeId)
            .ToListAsync();

        // Returns are counted in the period they came back (stock ledger), whatever the bill date.
        var returns = await _db.StockMovements.AsNoTracking().Include(m => m.DrugBatch)
            .Where(m => m.Type == StockMovementType.SaleReturn && m.At >= f && m.At < t)
            .Where(m => storeId == null || m.StoreId == storeId)
            .ToListAsync();
        var returnBillNos = returns.Select(m => m.RefNo!.Replace("RET-", "")).Distinct().ToList();
        var returnBills = await _db.Bills.AsNoTracking().Include(b => b.Items)
            .Where(b => returnBillNos.Contains(b.BillNo)).ToDictionaryAsync(b => b.BillNo);

        var gst = new Dictionary<decimal, GstRateRow>();
        GstRateRow Rate(decimal p) => gst.TryGetValue(p, out var r) ? r : gst[p] = new GstRateRow { GstPercent = p };
        var drugs = new Dictionary<string, DrugSalesRow>();
        DrugSalesRow Drug(string n) => drugs.TryGetValue(n, out var r) ? r : drugs[n] = new DrugSalesRow { DrugName = n };

        var report = new PharmacySalesReport { Bills = bills.Count };
        foreach (var i in bills.SelectMany(b => b.Items))
        {
            report.Gross += i.Rate * i.Quantity;
            report.Discount += i.DiscountAmount;
            report.Sales += i.Amount;
            var (taxable, tax) = Split(i.Amount, i.TaxPercent);
            var row = Rate(i.TaxPercent);
            row.SalesTaxable += taxable; row.SalesTax += tax;
            var d = Drug(i.Description);
            d.QuantitySold += i.Quantity; d.Amount += i.Amount;
        }
        foreach (var m in returns)
        {
            if (!returnBills.TryGetValue(m.RefNo!.Replace("RET-", ""), out var bill)) continue;
            var item = bill.Items.FirstOrDefault(i => i.DrugBatchId == m.DrugBatchId);
            if (item == null || item.Quantity == 0) continue;
            var value = Money.R(item.Amount * m.Quantity / item.Quantity);
            report.Returns += value;
            var (taxable, tax) = Split(value, item.TaxPercent);
            var row = Rate(item.TaxPercent);
            row.ReturnTaxable += taxable; row.ReturnTax += tax;
            var d = Drug(item.Description);
            d.QuantityReturned += m.Quantity; d.Amount -= value;
        }
        report.Gross = Money.R(report.Gross);
        report.ByGst = gst.Values.OrderBy(r => r.GstPercent).ToList();
        report.ByDrug = drugs.Values.OrderByDescending(r => r.Amount).ThenBy(r => r.DrugName).ToList();
        return report;
    }

    public async Task<PurchaseRegister> PurchaseRegisterAsync(DateOnly from, DateOnly to, int? vendorId)
    {
        var (f, t) = Range(from, to);
        var grns = await _db.Grns.AsNoTracking().Include(g => g.Vendor).Include(g => g.Store).Include(g => g.Items)
            .Where(g => g.ReceivedAt >= f && g.ReceivedAt < t && (vendorId == null || g.VendorId == vendorId))
            .OrderBy(g => g.ReceivedAt).ToListAsync();
        var returns = await _db.PurchaseReturns.AsNoTracking().Include(r => r.Vendor).Include(r => r.Store).Include(r => r.Items)
            .Where(r => r.ReturnedAt >= f && r.ReturnedAt < t && (vendorId == null || r.VendorId == vendorId))
            .OrderBy(r => r.ReturnedAt).ToListAsync();
        var byGst = grns.SelectMany(g => g.Items).GroupBy(i => i.GstPercent)
            .ToDictionary(x => x.Key, x => new GstRateRow { GstPercent = x.Key, SalesTaxable = x.Sum(i => i.TaxableAmount), SalesTax = x.Sum(i => i.GstAmount) });
        foreach (var i in returns.SelectMany(r => r.Items))
        {
            if (!byGst.TryGetValue(i.GstPercent, out var row)) byGst[i.GstPercent] = row = new GstRateRow { GstPercent = i.GstPercent };
            row.ReturnTaxable += i.TaxableAmount; row.ReturnTax += i.GstAmount;
        }
        return new PurchaseRegister
        {
            Returns = returns.Select(r => new PurchaseRegisterRow
            {
                GrnNo = r.ReturnNo, ReceivedAt = _clock.ToLocal(r.ReturnedAt), InvoiceNo = r.Reason, InvoiceDate = DateOnly.FromDateTime(_clock.ToLocal(r.ReturnedAt)),
                VendorName = r.Vendor.Name, VendorGstin = r.Vendor.Gstin, StoreName = r.Store.Name,
                Taxable = r.TaxableAmount, Gst = r.GstAmount, Total = r.TotalAmount
            }).ToList(),
            Rows = grns.Select(g => new PurchaseRegisterRow
            {
                GrnNo = g.GrnNo, ReceivedAt = _clock.ToLocal(g.ReceivedAt), InvoiceNo = g.InvoiceNo, InvoiceDate = g.InvoiceDate,
                VendorName = g.Vendor.Name, VendorGstin = g.Vendor.Gstin, StoreName = g.Store.Name,
                Taxable = g.TaxableAmount, Gst = g.GstAmount, Total = g.TotalAmount
            }).ToList(),
            ByGst = byGst.Values.OrderBy(r => r.GstPercent).ToList()
        };
    }

    public async Task<List<StockValuationRow>> StockValuationAsync(int? storeId)
    {
        var today = _clock.Today;
        var batches = await _db.DrugBatches.AsNoTracking().Include(b => b.Drug).Include(b => b.Store)
            .Where(b => b.Quantity > 0 && (storeId == null || b.StoreId == storeId)).ToListAsync();
        return batches.GroupBy(b => (b.Store.Name, b.Drug.Name, b.Drug.Unit))
            .Select(g => new StockValuationRow
            {
                StoreName = g.Key.Item1, DrugName = g.Key.Item2, Unit = g.Key.Item3,
                Quantity = g.Sum(b => b.Quantity),
                ExpiredQuantity = g.Where(b => b.ExpiryDate < today).Sum(b => b.Quantity),
                CostValue = Money.R(g.Sum(b => b.Quantity * b.PurchaseRate)),
                MrpValue = Money.R(g.Sum(b => b.Quantity * b.Mrp))
            })
            .OrderBy(r => r.StoreName).ThenBy(r => r.DrugName).ToList();
    }
}
