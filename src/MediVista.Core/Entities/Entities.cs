using System.ComponentModel.DataAnnotations;
using MediVista.Shared;

namespace MediVista.Core.Entities;

public abstract class Entity
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    [MaxLength(60)] public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    [MaxLength(60)] public string? UpdatedBy { get; set; }
}

public class HospitalSetting : Entity
{
    [MaxLength(200)] public string Name { get; set; } = "MediVista Multi-Speciality Hospital";
    [MaxLength(200)] public string? Tagline { get; set; }
    [MaxLength(500)] public string? Address { get; set; }
    [MaxLength(50)] public string? Phone { get; set; }
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(120)] public string? Website { get; set; }
    [MaxLength(20)] public string? Gstin { get; set; }
    [MaxLength(60)] public string? RegistrationNo { get; set; }
    /// <summary>Retail drug licence numbers (Form 20/21), printed on pharmacy bills.</summary>
    [MaxLength(120)] public string? DrugLicenseNo { get; set; }
    [MaxLength(6)] public string UhidPrefix { get; set; } = "MV";
    [MaxLength(500)] public string? ReceiptFooter { get; set; }
}

public class Department : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(120)] public string Name { get; set; } = "";
    public DepartmentType Type { get; set; }
    [MaxLength(500)] public string? Description { get; set; }
    [MaxLength(120)] public string? Location { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AppUser : Entity
{
    [MaxLength(60)] public string Username { get; set; } = "";
    [MaxLength(100)] public string PasswordHash { get; set; } = "";
    [MaxLength(120)] public string FullName { get; set; } = "";
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    [MaxLength(30)] public string Role { get; set; } = Roles.Receptionist;
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutUntil { get; set; }
}

public class PatientCategory : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(80)] public string Name { get; set; } = "";
    public decimal DefaultDiscountPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Doctor : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(120)] public string FullName { get; set; } = "";
    [MaxLength(200)] public string? Qualification { get; set; }
    [MaxLength(120)] public string? Specialization { get; set; }
    [MaxLength(60)] public string? RegistrationNo { get; set; }
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public decimal ConsultationFee { get; set; }
    public decimal FollowUpFee { get; set; }
    public int FreeFollowUpDays { get; set; } = 7;
    public int FollowUpValidDays { get; set; } = 30;
    [MaxLength(30)] public string? Phone { get; set; }
    [MaxLength(120)] public string? Email { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public bool IsActive { get; set; } = true;
    public List<DoctorSchedule> Schedules { get; set; } = new();
}

public class DoctorSchedule : Entity
{
    public int DoctorId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotMinutes { get; set; } = 10;
    public int MaxPatients { get; set; } = 30;
    [MaxLength(40)] public string? Room { get; set; }
}

public class DoctorLeave : Entity
{
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    [MaxLength(300)] public string? Reason { get; set; }
}

public class Patient : Entity
{
    [MaxLength(20)] public string Uhid { get; set; } = "";
    [MaxLength(10)] public string? Title { get; set; }
    [MaxLength(80)] public string FirstName { get; set; } = "";
    [MaxLength(80)] public string? LastName { get; set; }
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public bool IsDobEstimated { get; set; }
    [MaxLength(5)] public string? BloodGroup { get; set; }
    [MaxLength(20)] public string? MaritalStatus { get; set; }
    [MaxLength(20)] public string Phone { get; set; } = "";
    [MaxLength(20)] public string? AltPhone { get; set; }
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    [MaxLength(80)] public string? City { get; set; }
    [MaxLength(80)] public string? District { get; set; }
    [MaxLength(80)] public string? State { get; set; }
    [MaxLength(10)] public string? Pincode { get; set; }
    [MaxLength(60)] public string? Nationality { get; set; }
    [MaxLength(80)] public string? Occupation { get; set; }
    [MaxLength(40)] public string? IdProofType { get; set; }
    [MaxLength(40)] public string? IdProofNumber { get; set; }
    [MaxLength(120)] public string? GuardianName { get; set; }
    [MaxLength(40)] public string? GuardianRelation { get; set; }
    [MaxLength(120)] public string? EmergencyContactName { get; set; }
    [MaxLength(20)] public string? EmergencyContactPhone { get; set; }
    [MaxLength(500)] public string? Allergies { get; set; }
    [MaxLength(1000)] public string? Notes { get; set; }
    public int PatientCategoryId { get; set; }
    public PatientCategory PatientCategory { get; set; } = null!;
    public bool IsVip { get; set; }
    [MaxLength(40)] public string? PreferredLanguage { get; set; }
    [MaxLength(60)] public string? DietPreference { get; set; }
    public bool IsActive { get; set; } = true;

    public string FullName => string.Join(" ", new[] { Title, FirstName, LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public class Appointment : Entity
{
    [MaxLength(30)] public string AppointmentNo { get; set; } = "";
    public int? PatientId { get; set; }
    public Patient? Patient { get; set; }
    [MaxLength(160)] public string PatientName { get; set; } = "";
    [MaxLength(20)] public string Phone { get; set; } = "";
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly SlotTime { get; set; }
    public AppointmentStatus Status { get; set; }
    public AppointmentSource Source { get; set; }
    [MaxLength(500)] public string? Remarks { get; set; }
    public int? OpVisitId { get; set; }
}

public class OpVisit : Entity
{
    [MaxLength(30)] public string VisitNo { get; set; } = "";
    public int TokenNo { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public DateOnly VisitDate { get; set; }
    public DateTime VisitTime { get; set; }
    public VisitType VisitType { get; set; }
    public VisitStatus Status { get; set; }
    [MaxLength(500)] public string? ChiefComplaint { get; set; }
    [MaxLength(160)] public string? ReferredBy { get; set; }
    public int? AppointmentId { get; set; }
    public int? BillId { get; set; }
    public Bill? Bill { get; set; }

    // Vitals (nursing station)
    public decimal? TemperatureF { get; set; }
    public int? Pulse { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? SpO2 { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? BloodSugar { get; set; }
    [MaxLength(10)] public string? PainScore { get; set; }
    [MaxLength(60)] public string? VitalsRecordedBy { get; set; }
    public DateTime? VitalsRecordedAt { get; set; }

    // Consultation (doctor)
    [MaxLength(1000)] public string? Diagnosis { get; set; }
    public string? ClinicalNotes { get; set; }
    [MaxLength(2000)] public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public DateTime? ConsultStartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class ServiceItem : Entity
{
    [MaxLength(30)] public string Code { get; set; } = "";
    [MaxLength(200)] public string Name { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public decimal Rate { get; set; }
    public decimal TaxPercent { get; set; }
    [MaxLength(20)] public string? HsnSac { get; set; }
    public bool DiscountAllowed { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public List<ServiceTariff> Tariffs { get; set; } = new();
    /// <summary>Laboratory tests: e.g. "Blood (EDTA)", "Serum", "Urine".</summary>
    [MaxLength(40)] public string? SampleType { get; set; }
    public int? TurnaroundHours { get; set; }
    public List<LabParameter> LabParameters { get; set; } = new();
}

// ===================================================================== Investigations

/// <summary>One reported value of a lab test (e.g. Haemoglobin in CBC).</summary>
public class LabParameter : Entity
{
    public int ServiceItemId { get; set; }
    public ServiceItem ServiceItem { get; set; } = null!;
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(30)] public string? Unit { get; set; }
    public int SortOrder { get; set; }
    public LabResultType ResultType { get; set; }
    [MaxLength(300)] public string? Options { get; set; }
    [MaxLength(300)] public string? NormalValues { get; set; }
    public int DecimalPlaces { get; set; } = 1;
    [MaxLength(60)] public string? Section { get; set; }
    public bool IsActive { get; set; } = true;
    public List<LabReferenceRange> Ranges { get; set; } = new();
}

public class LabReferenceRange
{
    public int Id { get; set; }
    public int LabParameterId { get; set; }
    public Gender? Gender { get; set; }
    public decimal AgeFromYears { get; set; }
    public decimal AgeToYears { get; set; } = 200;
    public decimal? Low { get; set; }
    public decimal? High { get; set; }
    public decimal? CriticalLow { get; set; }
    public decimal? CriticalHigh { get; set; }
    [MaxLength(100)] public string? NormalText { get; set; }
}

/// <summary>A request for lab or radiology tests (from a doctor, or created by billing for walk-ins).</summary>
public class InvestigationOrder : Entity
{
    [MaxLength(30)] public string OrderNo { get; set; } = "";
    public InvestigationType Type { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public int? OpVisitId { get; set; }
    public OpVisit? OpVisit { get; set; }
    /// <summary>Ward order: the tests go on this admission's IP account instead of a counter bill.</summary>
    public int? AdmissionId { get; set; }
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public OrderPriority Priority { get; set; }
    [MaxLength(1000)] public string? ClinicalNotes { get; set; }
    public DateTime OrderedAt { get; set; }
    /// <summary>Lab accession number, given when samples are collected.</summary>
    [MaxLength(30)] public string? SampleNo { get; set; }
    public List<InvestigationOrderItem> Items { get; set; } = new();
}

public class InvestigationOrderItem : Entity
{
    public int OrderId { get; set; }
    public InvestigationOrder Order { get; set; } = null!;
    public int ServiceItemId { get; set; }
    public ServiceItem ServiceItem { get; set; } = null!;
    public OrderItemStatus Status { get; set; }
    public int? BillId { get; set; }
    public Bill? Bill { get; set; }
    public int? BillItemId { get; set; }
    /// <summary>True when billing created this test (walk-in), false when a doctor ordered it.</summary>
    public bool CreatedFromBill { get; set; }
    /// <summary>Radiology appointment slot (UTC).</summary>
    public DateTime? ScheduledAt { get; set; }
    [MaxLength(60)] public string? ScheduledBy { get; set; }
    public DateTime? CollectedAt { get; set; }
    [MaxLength(60)] public string? CollectedBy { get; set; }
    public DateTime? PerformedAt { get; set; }
    [MaxLength(60)] public string? PerformedBy { get; set; }
    public DateTime? ResultEnteredAt { get; set; }
    [MaxLength(60)] public string? ResultEnteredBy { get; set; }
    public DateTime? ValidatedAt { get; set; }
    [MaxLength(60)] public string? ValidatedBy { get; set; }
    [MaxLength(300)] public string? RejectionReason { get; set; }
    [MaxLength(1000)] public string? Remarks { get; set; }
    // Radiology report
    [MaxLength(1000)] public string? Technique { get; set; }
    public string? Findings { get; set; }
    [MaxLength(2000)] public string? Impression { get; set; }
    public List<LabResult> Results { get; set; } = new();
}

public class LabResult
{
    public int Id { get; set; }
    public int OrderItemId { get; set; }
    public int LabParameterId { get; set; }
    public LabParameter LabParameter { get; set; } = null!;
    [MaxLength(200)] public string? Value { get; set; }
    public decimal? NumericValue { get; set; }
    public ResultFlag Flag { get; set; }
    /// <summary>Reference range as it applied when the result was entered (kept for the report).</summary>
    [MaxLength(100)] public string? ReferenceText { get; set; }
}

public class RadiologyTemplate : Entity
{
    public int? ServiceItemId { get; set; }
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(1000)] public string? Technique { get; set; }
    public string? Findings { get; set; }
    [MaxLength(2000)] public string? Impression { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ServiceTariff
{
    public int Id { get; set; }
    public int ServiceItemId { get; set; }
    public int PatientCategoryId { get; set; }
    public PatientCategory PatientCategory { get; set; } = null!;
    public decimal Rate { get; set; }
}

public class Bill : Entity
{
    [MaxLength(30)] public string BillNo { get; set; } = "";
    public BillType BillType { get; set; }
    public BillStatus Status { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public int PatientCategoryId { get; set; }
    public PatientCategory PatientCategory { get; set; } = null!;
    public int? OpVisitId { get; set; }
    public OpVisit? OpVisit { get; set; }
    /// <summary>IP: the admission this final bill is for.</summary>
    public int? AdmissionId { get; set; }
    public DateTime BillDate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RefundedAmount { get; set; }
    /// <summary>Value of medicines returned (pharmacy returns) — reduces what the patient owes.</summary>
    public decimal ReturnedAmount { get; set; }
    /// <summary>Pharmacy: the store the medicines were sold from.</summary>
    public int? StoreId { get; set; }
    [MaxLength(120)] public string? PrescriberName { get; set; }
    [MaxLength(60)] public string? PrescriptionRef { get; set; }
    [MaxLength(300)] public string? DiscountReason { get; set; }
    [MaxLength(300)] public string? CancelReason { get; set; }
    [MaxLength(60)] public string? CancelledBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public List<BillItem> Items { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();

    /// <summary>Optimistic concurrency (PostgreSQL xmin).</summary>
    [Timestamp] public uint Version { get; set; }

    public decimal Balance => NetAmount - ReturnedAmount - (PaidAmount - RefundedAmount);
}

public class BillItem
{
    public int Id { get; set; }
    public int BillId { get; set; }
    public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [MaxLength(250)] public string Description { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The ordered test this line bills, when billed from a doctor's order.</summary>
    public int? OrderItemId { get; set; }
    /// <summary>Pharmacy / consumable line: the stock batch it was sold from.</summary>
    public int? DrugBatchId { get; set; }
    public DrugBatch? DrugBatch { get; set; }
    public decimal ReturnedQuantity { get; set; }
}

public class Payment : Entity
{
    [MaxLength(30)] public string ReceiptNo { get; set; } = "";
    public PaymentType Type { get; set; }
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(100)] public string? Reference { get; set; }
    [MaxLength(300)] public string? Remarks { get; set; }
    public int? BillId { get; set; }
    public Bill? Bill { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public DateTime ReceivedAt { get; set; }
}

public class NumberSequence
{
    [Key, MaxLength(60)] public string Key { get; set; } = "";
    public long LastValue { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    [MaxLength(60)] public string? Username { get; set; }
    [MaxLength(40)] public string Action { get; set; } = "";
    [MaxLength(60)] public string Entity { get; set; } = "";
    [MaxLength(40)] public string? EntityId { get; set; }
    [MaxLength(2000)] public string? Details { get; set; }
}

// ---------------- Phase 2: EMR ----------------

public class PatientAllergy : Entity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public AllergyType Type { get; set; }
    [MaxLength(120)] public string Allergen { get; set; } = "";
    [MaxLength(200)] public string? Reaction { get; set; }
    public AllergySeverity Severity { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PatientProblem : Entity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    [MaxLength(200)] public string Problem { get; set; } = "";
    [MaxLength(20)] public string? IcdCode { get; set; }
    public DateOnly? OnsetDate { get; set; }
    public bool IsResolved { get; set; }
    public DateOnly? ResolvedOn { get; set; }
    [MaxLength(500)] public string? Notes { get; set; }
}

/// <summary>Drug master used for structured prescriptions (pharmacy stock comes in Phase 3).</summary>
public class Drug : Entity
{
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(160)] public string? GenericName { get; set; }
    [MaxLength(40)] public string? Form { get; set; }
    [MaxLength(40)] public string? Strength { get; set; }
    [MaxLength(60)] public string? DefaultDose { get; set; }
    [MaxLength(40)] public string? DefaultFrequency { get; set; }
    [MaxLength(40)] public string? DefaultDuration { get; set; }
    [MaxLength(30)] public string? Route { get; set; }
    public bool IsActive { get; set; } = true;

    // ---- Phase 3: pharmacy
    [MaxLength(120)] public string? Manufacturer { get; set; }
    public DrugSchedule Schedule { get; set; }
    [MaxLength(20)] public string? HsnCode { get; set; }
    public decimal GstPercent { get; set; } = 12;
    /// <summary>Selling / stock unit, e.g. Tablet, Capsule, Bottle, Vial, Tube.</summary>
    [MaxLength(20)] public string Unit { get; set; } = "Unit";
    /// <summary>Total stock (all stores) below this shows on the reorder list.</summary>
    public decimal ReorderLevel { get; set; }
    /// <summary>Consumables (syringes, gloves, IV sets) are issued to patients and charged on their bill.</summary>
    public bool IsConsumable { get; set; }
}

public class PrescriptionItem : Entity
{
    public int OpVisitId { get; set; }
    public OpVisit OpVisit { get; set; } = null!;
    public int? DrugId { get; set; }
    public Drug? Drug { get; set; }
    [MaxLength(160)] public string DrugName { get; set; } = "";
    [MaxLength(60)] public string? Dose { get; set; }
    [MaxLength(40)] public string? Frequency { get; set; }
    [MaxLength(40)] public string? Duration { get; set; }
    [MaxLength(30)] public string? Route { get; set; }
    [MaxLength(200)] public string? Instructions { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>A saved set of medicines + advice a doctor can apply in one click. DoctorId null = shared with all doctors.</summary>
public class PrescriptionTemplate : Entity
{
    [MaxLength(120)] public string Name { get; set; } = "";
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    [MaxLength(2000)] public string? Advice { get; set; }
    /// <summary>JSON array of PrescriptionItemDto.</summary>
    public string ItemsJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;
}

// ---------------- Phase 3: Pharmacy and inventory ----------------

public class Store : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(120)] public string Name { get; set; } = "";
    public StoreType Type { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Vendor : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(160)] public string Name { get; set; } = "";
    [MaxLength(20)] public string? Gstin { get; set; }
    [MaxLength(60)] public string? DrugLicenseNo { get; set; }
    [MaxLength(80)] public string? ContactPerson { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(400)] public string? Address { get; set; }
    public int CreditDays { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Stock of one batch of one drug in one store. Rates are per unit; MRP includes GST.</summary>
public class DrugBatch : Entity
{
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public int DrugId { get; set; }
    public Drug Drug { get; set; } = null!;
    [MaxLength(40)] public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal PurchaseRate { get; set; }
    public decimal Mrp { get; set; }
    public decimal GstPercent { get; set; }
    public decimal Quantity { get; set; }
    public int? VendorId { get; set; }
    [Timestamp] public uint Version { get; set; }
}

/// <summary>Stock ledger: every change of quantity in a batch, with the document that caused it.</summary>
public class StockMovement
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    [MaxLength(60)] public string? Username { get; set; }
    public int StoreId { get; set; }
    public int DrugBatchId { get; set; }
    public DrugBatch DrugBatch { get; set; } = null!;
    public StockMovementType Type { get; set; }
    /// <summary>Signed: + into the store, − out of it.</summary>
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    [MaxLength(30)] public string? RefNo { get; set; }
    [MaxLength(300)] public string? Remarks { get; set; }
}

public class PurchaseOrder : Entity
{
    [MaxLength(30)] public string PoNo { get; set; } = "";
    public int VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public PurchaseOrderStatus Status { get; set; }
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    [MaxLength(500)] public string? Remarks { get; set; }
    public decimal TotalAmount { get; set; }
    [MaxLength(60)] public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public List<PurchaseOrderItem> Items { get; set; } = new();
}

public class PurchaseOrderItem
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public int DrugId { get; set; }
    public Drug Drug { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GstPercent { get; set; }
    public decimal Amount { get; set; }
    public decimal ReceivedQuantity { get; set; }
}

/// <summary>Goods receipt note: stock received against a vendor invoice (posted when saved).</summary>
public class Grn : Entity
{
    [MaxLength(30)] public string GrnNo { get; set; } = "";
    public int VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    [MaxLength(40)] public string InvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public DateTime ReceivedAt { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal TotalAmount { get; set; }
    [MaxLength(500)] public string? Remarks { get; set; }
    public List<GrnItem> Items { get; set; } = new();
}

public class GrnItem
{
    public int Id { get; set; }
    public int GrnId { get; set; }
    public int DrugId { get; set; }
    public Drug Drug { get; set; } = null!;
    public int? PurchaseOrderItemId { get; set; }
    public int DrugBatchId { get; set; }
    [MaxLength(40)] public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public decimal FreeQuantity { get; set; }
    public decimal PurchaseRate { get; set; }
    public decimal Mrp { get; set; }
    public decimal GstPercent { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
}

/// <summary>Movement of stock between stores (e.g. central store → ward), optionally against an indent.</summary>
public class StockTransfer : Entity
{
    [MaxLength(30)] public string TransferNo { get; set; } = "";
    public int FromStoreId { get; set; }
    public Store FromStore { get; set; } = null!;
    public int ToStoreId { get; set; }
    public Store ToStore { get; set; } = null!;
    public int? IndentId { get; set; }
    public DateTime TransferredAt { get; set; }
    [MaxLength(300)] public string? Remarks { get; set; }
    public decimal TotalValue { get; set; }
    public List<StockTransferItem> Items { get; set; } = new();
}

public class StockTransferItem
{
    public int Id { get; set; }
    public int StockTransferId { get; set; }
    public int DrugId { get; set; }
    public Drug Drug { get; set; } = null!;
    public int FromBatchId { get; set; }
    public int ToBatchId { get; set; }
    [MaxLength(40)] public string BatchNo { get; set; } = "";
    public DateOnly ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public decimal PurchaseRate { get; set; }
}

/// <summary>A ward / department asks a store for stock; the store issues it as a transfer.</summary>
public class Indent : Entity
{
    [MaxLength(30)] public string IndentNo { get; set; } = "";
    public int FromStoreId { get; set; }   // requesting store
    public Store FromStore { get; set; } = null!;
    public int ToStoreId { get; set; }     // supplying store
    public Store ToStore { get; set; } = null!;
    public IndentStatus Status { get; set; }
    [MaxLength(300)] public string? Remarks { get; set; }
    [MaxLength(300)] public string? RejectReason { get; set; }
    public List<IndentItem> Items { get; set; } = new();
}

public class IndentItem
{
    public int Id { get; set; }
    public int IndentId { get; set; }
    public int DrugId { get; set; }
    public Drug Drug { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal IssuedQuantity { get; set; }
}

/// <summary>Stock correction after physical count, damage, breakage or expiry write-off.</summary>
/// <summary>Stock sent back to the vendor (expired, damaged, short-expiry, wrong supply); the debit note.</summary>
public class PurchaseReturn : Entity
{
    [MaxLength(30)] public string ReturnNo { get; set; } = "";
    public int VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public DateTime ReturnedAt { get; set; }
    [MaxLength(300)] public string Reason { get; set; } = "";
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public List<PurchaseReturnItem> Items { get; set; } = new();
}

public class PurchaseReturnItem
{
    public int Id { get; set; }
    public int PurchaseReturnId { get; set; }
    public int DrugBatchId { get; set; }
    public DrugBatch DrugBatch { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal GstPercent { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
}

public class StockAdjustment : Entity
{
    [MaxLength(30)] public string AdjustmentNo { get; set; } = "";
    public int DrugBatchId { get; set; }
    public DrugBatch DrugBatch { get; set; } = null!;
    public decimal QuantityChange { get; set; }
    [MaxLength(300)] public string Reason { get; set; } = "";
}

// ======================================================================== Phase 4: Inpatient

/// <summary>Bed tariff: General ward, Semi-private, Private, ICU... charged per day (midnight census).</summary>
public class BedCategory : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(80)] public string Name { get; set; } = "";
    public decimal DailyRate { get; set; }
    public decimal NursingRate { get; set; }
    public bool IsIntensive { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Ward : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(40)] public string? Floor { get; set; }
    /// <summary>The ward's sub-store for medicines and consumables, if it has one.</summary>
    public int? StoreId { get; set; }
    public Store? Store { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Bed> Beds { get; set; } = new();
}

public class Bed : Entity
{
    public int WardId { get; set; }
    public Ward Ward { get; set; } = null!;
    [MaxLength(20)] public string BedNo { get; set; } = "";
    [MaxLength(20)] public string? RoomNo { get; set; }
    public int BedCategoryId { get; set; }
    public BedCategory BedCategory { get; set; } = null!;
    public BedStatus Status { get; set; }
    [MaxLength(200)] public string? StatusNote { get; set; }
    public bool IsActive { get; set; } = true;
    [Timestamp] public uint Version { get; set; }
}

public class Admission : Entity
{
    [MaxLength(30)] public string IpNo { get; set; } = "";
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public AdmissionType Type { get; set; }
    public AdmissionStatus Status { get; set; }
    public DateTime AdmittedAt { get; set; }
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public int? OpVisitId { get; set; }
    public int BedId { get; set; }
    public Bed Bed { get; set; } = null!;
    [MaxLength(500)] public string? ProvisionalDiagnosis { get; set; }
    [MaxLength(120)] public string? AttendantName { get; set; }
    [MaxLength(30)] public string? AttendantPhone { get; set; }
    [MaxLength(40)] public string? AttendantRelation { get; set; }
    public bool IsMlc { get; set; }
    [MaxLength(60)] public string? MlcNo { get; set; }
    public DateTime? DischargeAdvisedAt { get; set; }
    [MaxLength(60)] public string? DischargeAdvisedBy { get; set; }
    public DateTime? DischargedAt { get; set; }
    public DischargeType? DischargeType { get; set; }
    [MaxLength(500)] public string? DischargeNotes { get; set; }
    public int? FinalBillId { get; set; }
    [MaxLength(300)] public string? CancelReason { get; set; }
    /// <summary>Fixed-price package (if any); <see cref="PackageAmount"/> is the price agreed for this patient.</summary>
    public int? PackageId { get; set; }
    public IpPackage? Package { get; set; }
    public decimal? PackageAmount { get; set; }
    [MaxLength(60)] public string? PackageBy { get; set; }
    [MaxLength(300)] public string? PackageNote { get; set; }
    public List<BedStay> Stays { get; set; } = new();
    public List<IpCharge> Charges { get; set; } = new();
    [Timestamp] public uint Version { get; set; }
}

/// <summary>A fixed-price in-patient package (e.g. normal delivery, cataract, appendicectomy). Bed and nursing for
/// <see cref="StayDays"/> days and the ticked service groups are inside the price; implants, extra days and
/// anything else are billed on top.</summary>
public class IpPackage : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(150)] public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public int StayDays { get; set; }
    public bool IncludesConsultation { get; set; } = true;
    public bool IncludesProcedures { get; set; } = true;
    public bool IncludesLab { get; set; } = true;
    public bool IncludesRadiology { get; set; }
    [MaxLength(500)] public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Which bed the patient was in, and when (admission bed, then each transfer).</summary>
public class BedStay
{
    public int Id { get; set; }
    public int AdmissionId { get; set; }
    public int BedId { get; set; }
    public Bed Bed { get; set; } = null!;
    public int BedCategoryId { get; set; }
    public BedCategory BedCategory { get; set; } = null!;
    public DateTime FromAt { get; set; }
    public DateTime? ToAt { get; set; }
    [MaxLength(200)] public string? Reason { get; set; }
    [MaxLength(60)] public string? By { get; set; }
}

/// <summary>A service, procedure or visit posted to an in-patient's running account (bed charges are worked out, not posted).</summary>
public class IpCharge : Entity
{
    public int AdmissionId { get; set; }
    public DateTime ChargedAt { get; set; }
    public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [MaxLength(250)] public string Description { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal TaxPercent { get; set; }
    public bool IsCancelled { get; set; }
    [MaxLength(300)] public string? CancelReason { get; set; }
    /// <summary>The ward lab / radiology order item this charge is for.</summary>
    public int? OrderItemId { get; set; }
}

/// <summary>The doctor's discharge (or death) summary for an admission. Draft until finalised; then only Admin can reopen it.</summary>
public class DischargeSummary : Entity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = null!;
    [MaxLength(500)] public string? FinalDiagnosis { get; set; }
    [MaxLength(2000)] public string? PresentingComplaints { get; set; }
    [MaxLength(4000)] public string? Findings { get; set; }
    [MaxLength(8000)] public string? CourseInHospital { get; set; }
    [MaxLength(2000)] public string? Procedures { get; set; }
    [MaxLength(4000)] public string? KeyInvestigations { get; set; }
    [MaxLength(500)] public string? ConditionAtDischarge { get; set; }
    [MaxLength(2000)] public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    [MaxLength(300)] public string? FollowUpNote { get; set; }
    public bool IsFinal { get; set; }
    [MaxLength(60)] public string? FinalizedBy { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public List<DischargeMedication> Medications { get; set; } = new();
    [Timestamp] public uint Version { get; set; }
}

public class DischargeMedication : Entity
{
    public int DischargeSummaryId { get; set; }
    public int? DrugId { get; set; }
    public Drug? Drug { get; set; }
    [MaxLength(160)] public string DrugName { get; set; } = "";
    [MaxLength(60)] public string? Dose { get; set; }
    [MaxLength(40)] public string? Frequency { get; set; }
    [MaxLength(40)] public string? Duration { get; set; }
    [MaxLength(30)] public string? Route { get; set; }
    [MaxLength(200)] public string? Instructions { get; set; }
    public int SortOrder { get; set; }
}

// ---------------- nursing station ----------------

/// <summary>One set of vitals charted on the ward.</summary>
public class IpVital : Entity
{
    public int AdmissionId { get; set; }
    public DateTime RecordedAt { get; set; }
    public decimal? TemperatureF { get; set; }
    public int? Pulse { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? SpO2 { get; set; }
    public decimal? BloodSugar { get; set; }
    public int? PainScore { get; set; }
    public int? IntakeMl { get; set; }
    public int? OutputMl { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
}

/// <summary>Nursing note, doctor's progress note or shift handover. Never edited: the author can strike it out with a reason.</summary>
public class IpNote : Entity
{
    public int AdmissionId { get; set; }
    public IpNoteType Type { get; set; }
    public DateTime NotedAt { get; set; }
    [MaxLength(4000)] public string Text { get; set; } = "";
    [MaxLength(120)] public string? AuthorName { get; set; }
    public bool IsStruck { get; set; }
    [MaxLength(300)] public string? StruckReason { get; set; }
}

/// <summary>Doctor's medicine order for an in-patient (the drug chart).</summary>
public class IpMedicationOrder : Entity
{
    public int AdmissionId { get; set; }
    public int? DrugId { get; set; }
    public Drug? Drug { get; set; }
    [MaxLength(160)] public string DrugName { get; set; } = "";
    [MaxLength(60)] public string? Dose { get; set; }
    [MaxLength(30)] public string? Route { get; set; }
    [MaxLength(40)] public string Frequency { get; set; } = "";
    public bool IsPrn { get; set; }
    public bool IsStat { get; set; }
    [MaxLength(200)] public string? Instructions { get; set; }
    public DateTime StartAt { get; set; }
    public MedOrderStatus Status { get; set; }
    [MaxLength(120)] public string? OrderedByName { get; set; }
    public DateTime? StoppedAt { get; set; }
    [MaxLength(60)] public string? StoppedBy { get; set; }
    [MaxLength(300)] public string? StopReason { get; set; }
    public List<IpMedicationDose> Doses { get; set; } = new();
}

/// <summary>A dose given (or held / refused) by the nurse: the MAR.</summary>
public class IpMedicationDose : Entity
{
    public int OrderId { get; set; }
    public int AdmissionId { get; set; }
    public DateTime GivenAt { get; set; }
    public DoseStatus Status { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
    [MaxLength(120)] public string? GivenByName { get; set; }
}

// ---------------- operation theatre ----------------

public class OperationTheatre : Entity
{
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(80)] public string Name { get; set; } = "";
    /// <summary>OT charges per hour (or part of an hour) of surgery.</summary>
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Surgery : Entity
{
    [MaxLength(20)] public string SurgeryNo { get; set; } = "";
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = null!;
    public int TheatreId { get; set; }
    public OperationTheatre Theatre { get; set; } = null!;
    public int? ProcedureServiceId { get; set; }
    public ServiceItem? ProcedureService { get; set; }
    [MaxLength(200)] public string ProcedureName { get; set; } = "";
    public int SurgeonId { get; set; }
    public Doctor Surgeon { get; set; } = null!;
    public int? AnaesthetistId { get; set; }
    public Doctor? Anaesthetist { get; set; }
    [MaxLength(120)] public string? AssistantName { get; set; }
    public AnaesthesiaType AnaesthesiaType { get; set; }
    public DateTime ScheduledAt { get; set; }
    public int ExpectedMinutes { get; set; }
    public SurgeryStatus Status { get; set; }
    [MaxLength(300)] public string? PreOpDiagnosis { get; set; }
    public bool ConsentTaken { get; set; }
    public bool ChecklistDone { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    [MaxLength(8000)] public string? OperativeNotes { get; set; }
    [MaxLength(2000)] public string? AnaesthesiaNotes { get; set; }
    [MaxLength(1000)] public string? Complications { get; set; }
    [MaxLength(300)] public string? CancelReason { get; set; }
    public List<SurgeryImplant> Implants { get; set; } = new();
    [Timestamp] public uint Version { get; set; }
}

public class SurgeryImplant : Entity
{
    public int SurgeryId { get; set; }
    [MaxLength(160)] public string Name { get; set; } = "";
    [MaxLength(100)] public string? Manufacturer { get; set; }
    [MaxLength(80)] public string? SerialNo { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal Rate { get; set; }
}

// ---------------- emergency / casualty ----------------

public class EmergencyVisit : Entity
{
    [MaxLength(20)] public string CasualtyNo { get; set; } = "";
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public DateTime ArrivedAt { get; set; }
    public ArrivalMode ArrivalMode { get; set; }
    public TriageLevel Triage { get; set; }
    [MaxLength(500)] public string ChiefComplaint { get; set; } = "";
    public int? Pulse { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? SpO2 { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? Gcs { get; set; }
    [MaxLength(120)] public string? BroughtBy { get; set; }
    [MaxLength(20)] public string? BroughtByPhone { get; set; }
    public bool IsMlc { get; set; }
    [MaxLength(30)] public string? MlcNo { get; set; }
    [MaxLength(120)] public string? PoliceStation { get; set; }
    [MaxLength(300)] public string? InjuryDetails { get; set; }
    public DateTime? PoliceInformedAt { get; set; }
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public DateTime? SeenAt { get; set; }
    [MaxLength(4000)] public string? Notes { get; set; }
    public ErStatus Status { get; set; }
    public ErDisposition Disposition { get; set; }
    public DateTime? ClosedAt { get; set; }
    [MaxLength(300)] public string? DispositionNote { get; set; }
    public int? AdmissionId { get; set; }
    [Timestamp] public uint Version { get; set; }
}
