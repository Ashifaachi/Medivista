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
    public DateTime BillDate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RefundedAmount { get; set; }
    [MaxLength(300)] public string? DiscountReason { get; set; }
    [MaxLength(300)] public string? CancelReason { get; set; }
    [MaxLength(60)] public string? CancelledBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public List<BillItem> Items { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();

    /// <summary>Optimistic concurrency (PostgreSQL xmin).</summary>
    [Timestamp] public uint Version { get; set; }

    public decimal Balance => NetAmount - (PaidAmount - RefundedAmount);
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
