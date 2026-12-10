namespace MediVista.Shared;

// ---------------- masters ----------------

public class StoreDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public StoreType Type { get; set; }
    public int? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
    public string Display => $"{Name} ({Code})";
}

public class VendorDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Gstin { get; set; }
    public string? DrugLicenseNo { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public int CreditDays { get; set; }
    public bool IsActive { get; set; } = true;
    public string Display => $"{Name} ({Code})";
}

// ---------------- stock ----------------

public class StockBatchDto
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public string StoreName { get; set; } = "";
    public int DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? GenericName { get; set; }
    public string Unit { get; set; } = "";
    public DrugSchedule Schedule { get; set; }
    public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal PurchaseRate { get; set; }
    public decimal Mrp { get; set; }
    public decimal GstPercent { get; set; }
    public decimal Quantity { get; set; }
    public int DaysToExpiry { get; set; }
    /// <summary>The vendor the batch was bought from, if known.</summary>
    public int? VendorId { get; set; }
    public bool IsExpired => DaysToExpiry < 0;
    public string ExpiryText => ExpiryDate.ToString("MM/yyyy");
}

/// <summary>One drug's stock in a store (all batches together).</summary>
public class StockSummaryDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? GenericName { get; set; }
    public string Unit { get; set; } = "";
    public DrugSchedule Schedule { get; set; }
    public bool IsConsumable { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Quantity that can be sold now (not expired).</summary>
    public decimal SaleableQuantity { get; set; }
    public decimal ReorderLevel { get; set; }
    public decimal StockValue { get; set; }
    /// <summary>Rate on the latest goods receipt of this medicine (any store), for purchase orders.</summary>
    public decimal? LastPurchaseRate { get; set; }
    public DateOnly? NearestExpiry { get; set; }
    public decimal? Mrp { get; set; }
    public int Batches { get; set; }
    public bool BelowReorder => ReorderLevel > 0 && SaleableQuantity < ReorderLevel;
    public string ScheduleText => Schedule == DrugSchedule.None ? "" : "Sch " + Schedule;
}

public class StockMovementDto
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string? Username { get; set; }
    public string StoreName { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public StockMovementType Type { get; set; }
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? RefNo { get; set; }
    public string? Remarks { get; set; }
}

public class StockAdjustmentRequest
{
    public int DrugBatchId { get; set; }
    /// <summary>Signed change: −5 = five units removed (damaged, expired, count short).</summary>
    public decimal QuantityChange { get; set; }
    public string Reason { get; set; } = "";
}

// ---------------- purchase ----------------

public class PurchaseOrderItemDto
{
    public int Id { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GstPercent { get; set; }
    public decimal Amount { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal PendingQuantity => Math.Max(0, Quantity - ReceivedQuantity);
}

public class PurchaseOrderDto
{
    public int Id { get; set; }
    public string PoNo { get; set; } = "";
    public int VendorId { get; set; }
    public string VendorName { get; set; } = "";
    public int StoreId { get; set; }
    public string StoreName { get; set; } = "";
    public PurchaseOrderStatus Status { get; set; }
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public string? Remarks { get; set; }
    public decimal TotalAmount { get; set; }
    public string? CreatedBy { get; set; }
    public string? ApprovedBy { get; set; }
    public List<PurchaseOrderItemDto> Items { get; set; } = new();
}

public class SavePurchaseOrderRequest
{
    public int VendorId { get; set; }
    public int StoreId { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public string? Remarks { get; set; }
    public List<PurchaseOrderItemDto> Items { get; set; } = new();
}

public class GrnItemInput
{
    public int DrugId { get; set; }
    public int? PurchaseOrderItemId { get; set; }
    public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public decimal FreeQuantity { get; set; }
    /// <summary>Per unit, before GST.</summary>
    public decimal PurchaseRate { get; set; }
    /// <summary>Per unit, GST included (printed on the strip).</summary>
    public decimal Mrp { get; set; }
    public decimal? GstPercent { get; set; }
}

public class CreateGrnRequest
{
    public int VendorId { get; set; }
    public int StoreId { get; set; }
    public int? PurchaseOrderId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public string? Remarks { get; set; }
    public List<GrnItemInput> Items { get; set; } = new();
}

public class GrnItemDto : GrnItemInput
{
    public int Id { get; set; }
    public string DrugName { get; set; } = "";
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
}

public class GrnDto
{
    public int Id { get; set; }
    public string GrnNo { get; set; } = "";
    public int VendorId { get; set; }
    public string VendorName { get; set; } = "";
    public int StoreId { get; set; }
    public string StoreName { get; set; } = "";
    public string? PoNo { get; set; }
    public string InvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public DateTime ReceivedAt { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Remarks { get; set; }
    public string? CreatedBy { get; set; }
    public List<GrnItemDto> Items { get; set; } = new();
}

// ---------------- transfers and indents ----------------

public class StockQtyInput
{
    public int DrugId { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Optional: take from this batch instead of earliest-expiry-first.</summary>
    public int? DrugBatchId { get; set; }
}

public class CreateTransferRequest
{
    public int FromStoreId { get; set; }
    public int ToStoreId { get; set; }
    public int? IndentId { get; set; }
    public string? Remarks { get; set; }
    public List<StockQtyInput> Items { get; set; } = new();
}

public class StockTransferItemDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public decimal PurchaseRate { get; set; }
}

public class StockTransferDto
{
    public int Id { get; set; }
    public string TransferNo { get; set; } = "";
    public int FromStoreId { get; set; }
    public string FromStoreName { get; set; } = "";
    public int ToStoreId { get; set; }
    public string ToStoreName { get; set; } = "";
    public string? IndentNo { get; set; }
    public string Route => $"{FromStoreName} → {ToStoreName}";
    public DateTime TransferredAt { get; set; }
    public string? Remarks { get; set; }
    public decimal TotalValue { get; set; }
    public string? CreatedBy { get; set; }
    public List<StockTransferItemDto> Items { get; set; } = new();
}

public class IndentItemDto
{
    public int Id { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal IssuedQuantity { get; set; }
    public decimal PendingQuantity => Math.Max(0, Quantity - IssuedQuantity);
}

public class IndentDto
{
    public int Id { get; set; }
    public string IndentNo { get; set; } = "";
    public int FromStoreId { get; set; }
    public string FromStoreName { get; set; } = "";
    public int ToStoreId { get; set; }
    public string ToStoreName { get; set; } = "";
    public IndentStatus Status { get; set; }
    public string? Remarks { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public List<IndentItemDto> Items { get; set; } = new();
}

public class CreateIndentRequest
{
    public int FromStoreId { get; set; }
    public int ToStoreId { get; set; }
    public string? Remarks { get; set; }
    public List<StockQtyInput> Items { get; set; } = new();
}

// ---------------- sales ----------------

public class PharmacySaleItemInput
{
    public int DrugId { get; set; }
    public decimal Quantity { get; set; }
    public int? DrugBatchId { get; set; }
    public decimal DiscountPercent { get; set; }
}

public class PharmacySaleRequest
{
    public int PatientId { get; set; }
    public int StoreId { get; set; }
    public int? OpVisitId { get; set; }
    /// <summary>In-patient issue: the bill goes on the admission's account (no payment at the counter; settled at discharge).</summary>
    public int? AdmissionId { get; set; }
    /// <summary>Needed for Schedule H / H1 / X medicines not prescribed in the linked OP visit.</summary>
    public string? PrescriberName { get; set; }
    public string? PrescriptionRef { get; set; }
    public string? DiscountReason { get; set; }
    /// <summary>The pharmacist has seen the allergy warning and the doctor confirmed the medicine.</summary>
    public bool AllergyOverride { get; set; }
    public List<PharmacySaleItemInput> Items { get; set; } = new();
    public List<PaymentInput> Payments { get; set; } = new();
}

public class PharmacyReturnLine
{
    public int BillItemId { get; set; }
    public decimal Quantity { get; set; }
}

public class PharmacyReturnRequest
{
    public string Reason { get; set; } = "";
    /// <summary>How any money due back is paid out.</summary>
    public PaymentMode RefundMode { get; set; } = PaymentMode.Cash;
    public List<PharmacyReturnLine> Items { get; set; } = new();
}

/// <summary>Consumables used on a patient (dressing, IV set, gloves) — taken from a store and charged on a bill.</summary>
public class PatientIssueRequest
{
    public int PatientId { get; set; }
    public int StoreId { get; set; }
    public int? OpVisitId { get; set; }
    public string? Remarks { get; set; }
    public List<StockQtyInput> Items { get; set; } = new();
}

/// <summary>Schedule H1 / X register line (Drugs and Cosmetics Rules).</summary>
public class ScheduleRegisterRow
{
    public DateTime Date { get; set; }
    public string BillNo { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string Uhid { get; set; } = "";
    public string? PrescriberName { get; set; }
    public string? PrescriptionRef { get; set; }
    public string DrugName { get; set; } = "";
    public DrugSchedule Schedule { get; set; }
    public string BatchNo { get; set; } = "";
    public decimal Quantity { get; set; }
    public string? SoldBy { get; set; }
}

/// <summary>Medicines prescribed in an OP visit, matched to stock in the chosen store.</summary>
public class PrescriptionFillLine
{
    public int? DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? Dose { get; set; }
    public string? Frequency { get; set; }
    public string? Duration { get; set; }
    /// <summary>Quantity worked out from frequency × duration when possible (e.g. 1-0-1 × 5 days = 10).</summary>
    public decimal SuggestedQuantity { get; set; }
    public decimal Available { get; set; }
    public decimal? Mrp { get; set; }
    public string? Note { get; set; }
}

/// <summary>A recent OP visit of the patient that has a prescription to fill.</summary>
public class PrescriptionVisitDto
{
    public int OpVisitId { get; set; }
    public string VisitNo { get; set; } = "";
    public DateOnly VisitDate { get; set; }
    public string DoctorName { get; set; } = "";
    public int Medicines { get; set; }
    public bool AlreadySold { get; set; }
    public string Display => $"{VisitDate:dd-MM-yyyy} · Dr. {DoctorName} · {Medicines} medicine(s){(AlreadySold ? " · already sold" : "")}";
}

// ---------- Pharmacy reports ----------

/// <summary>One GST rate in the pharmacy sales summary (for GSTR-1 / GSTR-3B). Returns are counted on the day they came back.</summary>
public class GstRateRow
{
    public decimal GstPercent { get; set; }
    public decimal SalesTaxable { get; set; }
    public decimal SalesTax { get; set; }
    public decimal ReturnTaxable { get; set; }
    public decimal ReturnTax { get; set; }
    public decimal NetTaxable => SalesTaxable - ReturnTaxable;
    public decimal NetTax => SalesTax - ReturnTax;
    public decimal NetTotal => NetTaxable + NetTax;
}

public class DrugSalesRow
{
    public string DrugName { get; set; } = "";
    public decimal QuantitySold { get; set; }
    public decimal QuantityReturned { get; set; }
    public decimal Amount { get; set; }
}

public class PharmacySalesReport
{
    public int Bills { get; set; }
    public decimal Gross { get; set; }
    public decimal Discount { get; set; }
    public decimal Sales { get; set; }
    public decimal Returns { get; set; }
    public decimal NetSales => Sales - Returns;
    public List<GstRateRow> ByGst { get; set; } = new();
    public List<DrugSalesRow> ByDrug { get; set; } = new();
}

public class PurchaseRegisterRow
{
    public string GrnNo { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    public string InvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public string VendorName { get; set; } = "";
    public string? VendorGstin { get; set; }
    public string StoreName { get; set; } = "";
    public decimal Taxable { get; set; }
    public decimal Gst { get; set; }
    public decimal Total { get; set; }
}

public class PurchaseRegister
{
    public List<PurchaseRegisterRow> Rows { get; set; } = new();
    /// <summary>Debit notes (stock returned to vendors) in the period; Taxable / Gst / Total are the amounts sent back.</summary>
    public List<PurchaseRegisterRow> Returns { get; set; } = new();
    /// <summary>Input GST by rate.</summary>
    public List<GstRateRow> ByGst { get; set; } = new();
}

public class StockValuationRow
{
    public string StoreName { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal ExpiredQuantity { get; set; }
    /// <summary>At purchase rate, without GST.</summary>
    public decimal CostValue { get; set; }
    public decimal MrpValue { get; set; }
}

// ---------- Purchase returns (debit notes) ----------

public class PurchaseReturnRequest
{
    public int VendorId { get; set; }
    public int StoreId { get; set; }
    public string Reason { get; set; } = "";
    public List<PurchaseReturnLineInput> Items { get; set; } = new();
}

public class PurchaseReturnLineInput
{
    public int DrugBatchId { get; set; }
    public decimal Quantity { get; set; }
}

public class PurchaseReturnItemDto
{
    public int DrugBatchId { get; set; }
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GstPercent { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
}

public class PurchaseReturnDto
{
    public int Id { get; set; }
    public string ReturnNo { get; set; } = "";
    public int VendorId { get; set; }
    public string VendorName { get; set; } = "";
    public int StoreId { get; set; }
    public string StoreName { get; set; } = "";
    public DateTime ReturnedAt { get; set; }
    public string Reason { get; set; } = "";
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? CreatedBy { get; set; }
    public List<PurchaseReturnItemDto> Items { get; set; } = new();
}
