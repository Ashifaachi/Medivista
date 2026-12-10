namespace MediVista.Shared;

public class BillDto
{
    public int Id { get; set; }
    public string BillNo { get; set; } = "";
    public BillType BillType { get; set; }
    public BillStatus Status { get; set; }
    public int PatientId { get; set; }
    public string Uhid { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string? PatientCategoryName { get; set; }
    public int? OpVisitId { get; set; }
    public string? VisitNo { get; set; }
    public DateTime BillDate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RefundedAmount { get; set; }
    public decimal ReturnedAmount { get; set; }
    public decimal Balance { get; set; }
    public int? StoreId { get; set; }
    public string? PrescriberName { get; set; }
    public string? PrescriptionRef { get; set; }
    public string? DiscountReason { get; set; }
    public string? CreatedBy { get; set; }
    public string? CancelReason { get; set; }
    public string? CancelledBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public List<BillItemDto> Items { get; set; } = new();
    public List<PaymentDto> Payments { get; set; } = new();
}

public class BillListItem
{
    public int Id { get; set; }
    public string BillNo { get; set; } = "";
    public BillType BillType { get; set; }
    public BillStatus Status { get; set; }
    public string Uhid { get; set; } = "";
    public string PatientName { get; set; } = "";
    public DateTime BillDate { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
    public string? CreatedBy { get; set; }
}

public class BillItemDto
{
    public int Id { get; set; }
    public int? ServiceItemId { get; set; }
    public string? ServiceCode { get; set; }
    public string Description { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public int? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    public int? DrugBatchId { get; set; }
    public string? BatchNo { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal ReturnableQuantity => DrugBatchId == null ? 0 : Quantity - ReturnedQuantity;
}

public class BillItemInput
{
    public int? ServiceItemId { get; set; }
    /// <summary>Free-text item (no service master entry). Needs Rate.</summary>
    public string? Description { get; set; }
    public ServiceCategory? Category { get; set; }
    public decimal Quantity { get; set; } = 1;
    /// <summary>Override rate. Empty = tariff rate for the patient's category.</summary>
    public decimal? Rate { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public int? DoctorId { get; set; }
    /// <summary>Bills a test the doctor ordered (lab / radiology). Empty for walk-in tests.</summary>
    public int? OrderItemId { get; set; }
}

public class CreateBillRequest
{
    public int PatientId { get; set; }
    public int? OpVisitId { get; set; }
    public BillType BillType { get; set; } = BillType.OP;
    public List<BillItemInput> Items { get; set; } = new();
    public string? DiscountReason { get; set; }
    public bool Finalize { get; set; } = true;
    public List<PaymentInput> Payments { get; set; } = new();
}

public class PaymentInput
{
    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public string? Remarks { get; set; }
}

public class RefundRequest
{
    public decimal Amount { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public string Reason { get; set; } = "";
}

public class AdvanceDepositRequest
{
    public int PatientId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public string? Reference { get; set; }
    public string? Remarks { get; set; }
}

public class PaymentDto
{
    public int Id { get; set; }
    public string ReceiptNo { get; set; } = "";
    public PaymentType Type { get; set; }
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public string? Remarks { get; set; }
    public int? BillId { get; set; }
    public string? BillNo { get; set; }
    public int PatientId { get; set; }
    public string? Uhid { get; set; }
    public string? PatientName { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string? ReceivedBy { get; set; }
}

public class PatientAccountDto
{
    public int PatientId { get; set; }
    public decimal AdvanceBalance { get; set; }
    public decimal OutstandingDue { get; set; }
    public List<BillListItem> OpenBills { get; set; } = new();
    public List<PaymentDto> RecentPayments { get; set; } = new();
}

// ---------- Reports ----------
public class DashboardDto
{
    public DateOnly Date { get; set; }
    public int NewRegistrations { get; set; }
    public int OpVisits { get; set; }
    public int OpWaiting { get; set; }
    public int OpCompleted { get; set; }
    public int AppointmentsToday { get; set; }
    public int AppointmentsPending { get; set; }
    public decimal CollectionToday { get; set; }
    public decimal RefundsToday { get; set; }
    public decimal OutstandingDues { get; set; }
    public decimal PharmacySalesToday { get; set; }
    public int PharmacyBillsToday { get; set; }
    /// <summary>Batches with stock expiring within 90 days (not yet expired).</summary>
    public int BatchesNearExpiry { get; set; }
    public int BatchesExpired { get; set; }
    /// <summary>Medicines in the pharmacy below their reorder level.</summary>
    public int BelowReorder { get; set; }
    public int IndentsPending { get; set; }
    public int PurchaseOrdersToApprove { get; set; }
    // in-patients
    public int BedsTotal { get; set; }
    public int BedsOccupied { get; set; }
    public int BedsCleaning { get; set; }
    public int InPatients { get; set; }
    public int AdmissionsToday { get; set; }
    public int DischargesToday { get; set; }
    public int DischargeAdvised { get; set; }
    public decimal OccupancyPercent => BedsTotal == 0 ? 0 : Math.Round(BedsOccupied * 100m / BedsTotal, 0);
    public List<NameValue> VisitsByDepartment { get; set; } = new();
    public List<NameValue> CollectionByMode { get; set; } = new();
}

public class NameValue
{
    public string Name { get; set; } = "";
    public decimal Value { get; set; }
    public NameValue() { }
    public NameValue(string name, decimal value) { Name = name; Value = value; }
}

public class CollectionReport
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal TotalReceipts { get; set; }
    public decimal TotalRefunds { get; set; }
    public decimal AdvanceDeposits { get; set; }
    public decimal AdvanceRefunds { get; set; }
    public decimal NetCollection { get; set; }
    public List<NameValue> ByMode { get; set; } = new();
    public List<NameValue> ByUser { get; set; } = new();
    public List<PaymentDto> Transactions { get; set; } = new();
}

public class OpCensusRow
{
    public string Department { get; set; } = "";
    public string Doctor { get; set; } = "";
    public int NewVisits { get; set; }
    public int FollowUps { get; set; }
    public int FreeFollowUps { get; set; }
    public int Emergency { get; set; }
    public int Total { get; set; }
}

public class RevenueRow
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public decimal Gross { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Net { get; set; }
}
