namespace MediVista.Shared;

// ---------------- Wards, beds, tariff ----------------

public class BedCategoryDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal DailyRate { get; set; }
    public decimal NursingRate { get; set; }
    public bool IsIntensive { get; set; }
    public bool IsActive { get; set; } = true;
    public string Display => $"{Name} (₹ {DailyRate:0} + nursing ₹ {NursingRate:0} / day)";
}

public class WardDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Floor { get; set; }
    public int? StoreId { get; set; }
    public string? StoreName { get; set; }
    public bool IsActive { get; set; } = true;
    public int Beds { get; set; }
    public int Occupied { get; set; }
}

public class BedDto
{
    public int Id { get; set; }
    public int WardId { get; set; }
    public string WardName { get; set; } = "";
    public string BedNo { get; set; } = "";
    public string? RoomNo { get; set; }
    public int BedCategoryId { get; set; }
    public string BedCategoryName { get; set; } = "";
    public decimal DailyRate { get; set; }
    public BedStatus Status { get; set; }
    public string? StatusNote { get; set; }
    public bool IsActive { get; set; } = true;
    // occupant (bed board)
    public int? AdmissionId { get; set; }
    public string? IpNo { get; set; }
    public string? PatientName { get; set; }
    public string? Uhid { get; set; }
    public string? DoctorName { get; set; }
    public DateTime? AdmittedAt { get; set; }
    public bool DischargeAdvised { get; set; }
    public string Display => $"{WardName} · Bed {BedNo}{(string.IsNullOrEmpty(RoomNo) ? "" : $" (Room {RoomNo})")} · {BedCategoryName}";
}

public class BedStatusRequest
{
    public BedStatus Status { get; set; }
    public string? Note { get; set; }
}

// ---------------- Admission ----------------

public class AdmitRequest
{
    public int PatientId { get; set; }
    public int BedId { get; set; }
    public int DoctorId { get; set; }
    public AdmissionType Type { get; set; }
    public int? OpVisitId { get; set; }
    public string? ProvisionalDiagnosis { get; set; }
    public string? AttendantName { get; set; }
    public string? AttendantPhone { get; set; }
    public string? AttendantRelation { get; set; }
    public bool IsMlc { get; set; }
    public string? MlcNo { get; set; }
    /// <summary>Advance taken at admission (optional).</summary>
    public PaymentInput? Advance { get; set; }
}

public class TransferBedRequest
{
    public int BedId { get; set; }
    public string Reason { get; set; } = "";
}

public class DischargeAdviceRequest
{
    public DischargeType Type { get; set; }
    public string? Notes { get; set; }
}

public class DischargeRequest
{
    public DischargeType Type { get; set; }
    public string? Notes { get; set; }
    /// <summary>Let the patient go with an amount still due (Manager / Admin only): the reason is recorded.</summary>
    public string? CreditReason { get; set; }
}

public class IpChargeInput
{
    public int? ServiceItemId { get; set; }
    public string? Description { get; set; }
    public ServiceCategory? Category { get; set; }
    public decimal Quantity { get; set; } = 1;
    /// <summary>Only for manual items (no service); service items take the tariff rate.</summary>
    public decimal? Rate { get; set; }
    public int? DoctorId { get; set; }
    public DateTime? ChargedAt { get; set; }
}

public class IpChargeDto
{
    public int Id { get; set; }
    public DateTime ChargedAt { get; set; }
    public int? ServiceItemId { get; set; }
    public string Description { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public string? DoctorName { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal Amount { get; set; }
    public bool IsCancelled { get; set; }
    public string? CancelReason { get; set; }
    public bool IsBedCharge { get; set; }
    public string? CreatedBy { get; set; }
    public bool CanRemove => !IsBedCharge && !IsCancelled;
}

public class BedStayDto
{
    public string BedText { get; set; } = "";
    public string BedCategoryName { get; set; } = "";
    public DateTime FromAt { get; set; }
    public DateTime? ToAt { get; set; }
    public string? Reason { get; set; }
    public int Days { get; set; }
}

public class AdmissionDto
{
    public int Id { get; set; }
    public string IpNo { get; set; } = "";
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public string Uhid { get; set; } = "";
    public string? AgeText { get; set; }
    public Gender Gender { get; set; }
    public string? Phone { get; set; }
    public string PatientCategoryName { get; set; } = "";
    public AdmissionType Type { get; set; }
    public AdmissionStatus Status { get; set; }
    public DateTime AdmittedAt { get; set; }
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = "";
    public string DepartmentName { get; set; } = "";
    public int BedId { get; set; }
    public string BedText { get; set; } = "";
    public string? ProvisionalDiagnosis { get; set; }
    public string? AttendantName { get; set; }
    public string? AttendantPhone { get; set; }
    public string? AttendantRelation { get; set; }
    public bool IsMlc { get; set; }
    public string? MlcNo { get; set; }
    public DateTime? DischargeAdvisedAt { get; set; }
    public string? DischargeAdvisedBy { get; set; }
    public DateTime? DischargedAt { get; set; }
    public DischargeType? DischargeType { get; set; }
    public string? DischargeNotes { get; set; }
    public int? FinalBillId { get; set; }
    public string? FinalBillNo { get; set; }
    public string? CancelReason { get; set; }
    public int DaysAdmitted { get; set; }
    public string StatusLabel => Status switch
    {
        AdmissionStatus.DischargeAdvised => FinalBillId == null ? "To discharge" : "Billed",
        _ => Status.ToString()
    };
    public string? CreatedBy { get; set; }
    public List<BedStayDto> Stays { get; set; } = new();
}

/// <summary>Running account: posted charges plus bed and nursing charges worked out until now.</summary>
public class IpAccountDto
{
    public AdmissionDto Admission { get; set; } = new();
    public List<IpChargeDto> Charges { get; set; } = new();
    public decimal ChargesTotal { get; set; }
    public decimal AdvanceBalance { get; set; }
    /// <summary>Medicines issued to the admission from the pharmacy (separate bills, settled at discharge).</summary>
    public List<IpPharmacyBillDto> PharmacyBills { get; set; } = new();
    public decimal PharmacyDue => PharmacyBills.Sum(b => b.Balance);
    /// <summary>Estimate before the patient category's discount; the final bill applies it.</summary>
    public decimal EstimatedDue => ChargesTotal + PharmacyDue - AdvanceBalance;
}

public class IpPharmacyBillDto
{
    public int BillId { get; set; }
    public string BillNo { get; set; } = "";
    public DateTime BillDate { get; set; }
    public int Items { get; set; }
    public decimal NetAmount { get; set; }
    public decimal ReturnedAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
    /// <summary>Medicines still with the patient (sold minus returned).</summary>
    public List<string> Medicines { get; set; } = new();
}

public class FinalBillRequest
{
    public string? DiscountReason { get; set; }
    /// <summary>Discounts on particular lines, matched by the line's description.</summary>
    public List<BillItemInput> Discounts { get; set; } = new();
}

// ---------------- Discharge summary ----------------

public class DischargeSummaryDto
{
    public int AdmissionId { get; set; }
    public bool Exists { get; set; }
    public string? FinalDiagnosis { get; set; }
    public string? PresentingComplaints { get; set; }
    public string? Findings { get; set; }
    public string? CourseInHospital { get; set; }
    public string? Procedures { get; set; }
    public string? KeyInvestigations { get; set; }
    public string? ConditionAtDischarge { get; set; }
    public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public string? FollowUpNote { get; set; }
    public List<PrescriptionItemDto> Medications { get; set; } = new();
    public bool IsFinal { get; set; }
    public string? PreparedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? FinalizedBy { get; set; }
    public DateTime? FinalizedAt { get; set; }
    /// <summary>Input only: the doctor has seen the allergy warning and confirms the medicines.</summary>
    public bool AllergyOverride { get; set; }
    public string StatusText => !Exists ? "Not started" : IsFinal ? $"Final · {FinalizedBy} · {FinalizedAt:dd-MM-yyyy hh:mm tt}" : $"Draft · last saved by {PreparedBy}";
}
