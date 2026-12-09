namespace MediVista.Shared;

// ---------- Patients ----------
public class PatientDto
{
    public int Id { get; set; }
    public string Uhid { get; set; } = "";
    public string? Title { get; set; }
    public string FirstName { get; set; } = "";
    public string? LastName { get; set; }
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public bool IsDobEstimated { get; set; }
    /// <summary>Used at registration when the date of birth is unknown.</summary>
    public int? AgeYears { get; set; }
    public string? BloodGroup { get; set; }
    public string? MaritalStatus { get; set; }
    public string Phone { get; set; } = "";
    public string? AltPhone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Pincode { get; set; }
    public string? Nationality { get; set; } = "Indian";
    public string? Occupation { get; set; }
    public string? IdProofType { get; set; }
    public string? IdProofNumber { get; set; }
    public string? GuardianName { get; set; }
    public string? GuardianRelation { get; set; }
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }
    public string? Allergies { get; set; }
    public string? Notes { get; set; }
    public int PatientCategoryId { get; set; }
    public string? PatientCategoryName { get; set; }
    /// <summary>Hospitality: VIP guest handling and stated preferences.</summary>
    public bool IsVip { get; set; }
    public string? PreferredLanguage { get; set; }
    public string? DietPreference { get; set; }
    public DateTime RegisteredAt { get; set; }
    public bool IsActive { get; set; } = true;

    public string FullName => string.Join(" ", new[] { Title, FirstName, LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public string AgeText { get; set; } = "";
}

public class PatientListItem
{
    public int Id { get; set; }
    public string Uhid { get; set; } = "";
    public string FullName { get; set; } = "";
    public Gender Gender { get; set; }
    public string AgeText { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? City { get; set; }
    public string? PatientCategoryName { get; set; }
    public bool IsVip { get; set; }
    public DateTime RegisteredAt { get; set; }
}

// ---------- Appointments ----------
public class AppointmentDto
{
    public int Id { get; set; }
    public string AppointmentNo { get; set; } = "";
    public int? PatientId { get; set; }
    public string? Uhid { get; set; }
    public string PatientName { get; set; } = "";
    public string Phone { get; set; } = "";
    public int DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public string? DepartmentName { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly SlotTime { get; set; }
    public AppointmentStatus Status { get; set; }
    public AppointmentSource Source { get; set; }
    public string? Remarks { get; set; }
    public int? OpVisitId { get; set; }
}

public class CreateAppointmentRequest
{
    public int? PatientId { get; set; }
    /// <summary>For a person not yet registered.</summary>
    public string? PatientName { get; set; }
    public string? Phone { get; set; }
    public int DoctorId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly SlotTime { get; set; }
    public AppointmentSource Source { get; set; } = AppointmentSource.Phone;
    public string? Remarks { get; set; }
}

public class SlotDto
{
    public TimeOnly Time { get; set; }
    public bool IsAvailable { get; set; }
    public string? Room { get; set; }
}

public class StatusChangeRequest
{
    public string? Reason { get; set; }
}

// ---------- OP visits ----------
public class OpVisitDto
{
    public int Id { get; set; }
    public string VisitNo { get; set; } = "";
    public int TokenNo { get; set; }
    public int PatientId { get; set; }
    public string Uhid { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string? PatientAgeGender { get; set; }
    public bool IsVip { get; set; }
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = "";
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "";
    public DateOnly VisitDate { get; set; }
    public DateTime VisitTime { get; set; }
    public VisitType VisitType { get; set; }
    public VisitStatus Status { get; set; }
    public string? ChiefComplaint { get; set; }
    public string? ReferredBy { get; set; }
    public int? AppointmentId { get; set; }
    public int? BillId { get; set; }
    public string? BillNo { get; set; }
    public decimal? BillBalance { get; set; }
    public VitalsDto? Vitals { get; set; }
    public string? Diagnosis { get; set; }
    public string? ClinicalNotes { get; set; }
    public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public DateTime? CompletedAt { get; set; }
    public List<PrescriptionItemDto> Prescription { get; set; } = new();
}

public class VitalsDto
{
    public decimal? TemperatureF { get; set; }
    public int? Pulse { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? SpO2 { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? Bmi { get; set; }
    public decimal? BloodSugar { get; set; }
    public string? PainScore { get; set; }
    public string? RecordedBy { get; set; }
    public DateTime? RecordedAt { get; set; }
}

public class CreateOpVisitRequest
{
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    /// <summary>Leave empty to let the system decide (New / FollowUp / FreeFollowUp).</summary>
    public VisitType? VisitType { get; set; }
    public bool IsEmergency { get; set; }
    public string? ChiefComplaint { get; set; }
    public string? ReferredBy { get; set; }
    public int? AppointmentId { get; set; }
    /// <summary>Create the consultation bill with the visit.</summary>
    public bool CreateBill { get; set; } = true;
    /// <summary>Optional payment taken at the counter with the visit.</summary>
    public PaymentInput? Payment { get; set; }
}

public class OpVisitCreatedResponse
{
    public OpVisitDto Visit { get; set; } = new();
    public BillDto? Bill { get; set; }
}

public class ConsultationRequest
{
    public string? Diagnosis { get; set; }
    public string? ClinicalNotes { get; set; }
    public string? Advice { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public bool Complete { get; set; }
    /// <summary>Structured prescription; null keeps the saved one.</summary>
    public List<PrescriptionItemDto>? Prescription { get; set; }
    /// <summary>The doctor has seen the allergy warning and still wants to prescribe.</summary>
    public bool AllergyOverride { get; set; }
}

public class VisitTypePreview
{
    public VisitType VisitType { get; set; }
    public decimal Fee { get; set; }
    public DateOnly? LastVisitDate { get; set; }
    public string Message { get; set; } = "";
}
