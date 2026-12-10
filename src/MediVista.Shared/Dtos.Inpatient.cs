namespace MediVista.Shared;

// ---------------- Wards, beds, tariff ----------------

public class IpPackageDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public int StayDays { get; set; }
    public bool IncludesConsultation { get; set; } = true;
    public bool IncludesProcedures { get; set; } = true;
    public bool IncludesLab { get; set; } = true;
    public bool IncludesRadiology { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public string Display => $"{Name} — ₹ {Amount:0} ({StayDays} day{(StayDays == 1 ? "" : "s")})";
    public string IncludesText => string.Join(", ", new[] { $"{StayDays} day{(StayDays == 1 ? "" : "s")} bed & nursing",
        IncludesConsultation ? "doctor visits" : null, IncludesProcedures ? "procedures & OT" : null,
        IncludesLab ? "lab" : null, IncludesRadiology ? "radiology" : null }.Where(x => x != null));
}

/// <summary>Put a package on an admission (PackageId null removes it). A price other than the list price needs a Manager and a note.</summary>
public class IpPackageRequest
{
    public int? PackageId { get; set; }
    public decimal? Amount { get; set; }
    public string? Note { get; set; }
}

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
    /// <summary>Covered by the admission's package: shown on the account, not billed.</summary>
    public bool InPackage { get; set; }
    public string? CreatedBy { get; set; }
    public bool CanRemove => !IsBedCharge && !IsCancelled;
    /// <summary>Small tag on the account grid.</summary>
    public string? TagText => IsCancelled ? null : Category == ServiceCategory.Package && IsBedCharge ? "package" : InPackage ? (IsBedCharge ? "in pkg" : null) : IsBedCharge ? "auto" : null;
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
    public int? PackageId { get; set; }
    public string? PackageName { get; set; }
    public decimal? PackageAmount { get; set; }
    public string? PackageNote { get; set; }
    public string? PackageText => PackageName == null ? null : $"{PackageName} — ₹ {PackageAmount:#,##0.00}";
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

// ---------------- Nursing station ----------------

public class IpVitalDto
{
    public int Id { get; set; }
    public DateTime? RecordedAt { get; set; }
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
    public string? Note { get; set; }
    public string? RecordedBy { get; set; }
    public string Bp => BpSystolic == null ? "" : $"{BpSystolic}/{BpDiastolic}";
    public string IoText => IntakeMl == null && OutputMl == null ? "" : $"{IntakeMl?.ToString() ?? "-"} / {OutputMl?.ToString() ?? "-"}";
    public string ByText => string.Join(" · ", new[] { RecordedBy, BloodSugar is { } g ? $"sugar {g:0}" : null, PainScore is { } p ? $"pain {p}" : null, Note }
        .Where(x => !string.IsNullOrEmpty(x)));
    /// <summary>Values outside the usual adult range (shown in red on the chart).</summary>
    public bool Abnormal => TemperatureF is > 100.4m or < 96m || Pulse is > 110 or < 50 || SpO2 is < 92 || RespiratoryRate is > 24 or < 10
                            || BpSystolic is > 160 or < 90;
}

public class IpNoteInput
{
    public IpNoteType Type { get; set; }
    public string Text { get; set; } = "";
}

public class IpNoteDto
{
    public int Id { get; set; }
    public IpNoteType Type { get; set; }
    public DateTime NotedAt { get; set; }
    public string Text { get; set; } = "";
    public string? AuthorName { get; set; }
    public string? Author { get; set; }
    public bool IsStruck { get; set; }
    public string? StruckReason { get; set; }
    /// <summary>Set by the client: the logged-in user wrote it and it is not struck out yet.</summary>
    public bool CanStrike { get; set; }
    public string TypeLabel => Type switch { IpNoteType.DoctorProgress => "Doctor", IpNoteType.Handover => "Handover", _ => "Nursing" };
}

public class MedOrderInput
{
    public int? DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? Dose { get; set; }
    public string? Route { get; set; }
    public string Frequency { get; set; } = "";
    public bool IsPrn { get; set; }
    public bool IsStat { get; set; }
    public string? Instructions { get; set; }
    public bool AllergyOverride { get; set; }
}

public class MedOrderDto
{
    public int Id { get; set; }
    public int? DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? Dose { get; set; }
    public string? Route { get; set; }
    public string Frequency { get; set; } = "";
    public bool IsPrn { get; set; }
    public bool IsStat { get; set; }
    public string? Instructions { get; set; }
    public DateTime StartAt { get; set; }
    public MedOrderStatus Status { get; set; }
    public string? OrderedByName { get; set; }
    public DateTime? StoppedAt { get; set; }
    public string? StopReason { get; set; }
    public DateTime? LastGivenAt { get; set; }
    public string? LastGivenBy { get; set; }
    public int GivenToday { get; set; }
    public bool IsActive => Status == MedOrderStatus.Active;
    public string Display => $"{DrugName} {Dose} {Route} {Frequency}".Replace("  ", " ").Trim() + (IsStat ? " (STAT)" : IsPrn && !Frequency.Contains("SOS", StringComparison.OrdinalIgnoreCase) ? " (SOS)" : "");
    public string LastGivenText => LastGivenAt == null ? "not given yet" : $"last {LastGivenAt:dd-MM hh:mm tt} · {GivenToday} today";
    public string StatusLine => Status switch
    {
        MedOrderStatus.Stopped => $"Stopped {StoppedAt:dd-MM hh:mm tt}: {StopReason}",
        MedOrderStatus.Completed => $"STAT given {LastGivenAt:dd-MM hh:mm tt} by {LastGivenBy}",
        _ => $"Dr. {OrderedByName} · from {StartAt:dd-MM hh:mm tt} · {LastGivenText}"
    };
}

public class DoseInput
{
    public DoseStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTime? GivenAt { get; set; }
}

public class DoseDto
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string DrugText { get; set; } = "";
    public DateTime GivenAt { get; set; }
    public DoseStatus Status { get; set; }
    public string? Note { get; set; }
    public string? GivenByName { get; set; }
}

public class NursingChartDto
{
    public int AdmissionId { get; set; }
    public List<IpVitalDto> Vitals { get; set; } = new();
    public List<IpNoteDto> Notes { get; set; } = new();
    public List<MedOrderDto> Orders { get; set; } = new();
    public List<DoseDto> Doses { get; set; } = new();
    /// <summary>Intake / output since 8 AM today (ml).</summary>
    public int IntakeToday { get; set; }
    public int OutputToday { get; set; }
}

// ---------------- Operation theatre ----------------

public class TheatreDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ScheduleSurgeryRequest
{
    public int AdmissionId { get; set; }
    public int TheatreId { get; set; }
    public int? ProcedureServiceId { get; set; }
    public string? ProcedureName { get; set; }
    public int SurgeonId { get; set; }
    public int? AnaesthetistId { get; set; }
    public string? AssistantName { get; set; }
    public AnaesthesiaType AnaesthesiaType { get; set; }
    public DateTime ScheduledAt { get; set; }
    public int ExpectedMinutes { get; set; } = 60;
    public string? PreOpDiagnosis { get; set; }
}

public class StartSurgeryRequest
{
    /// <summary>Written informed consent for surgery and anaesthesia is signed.</summary>
    public bool ConsentTaken { get; set; }
    /// <summary>Safe-surgery sign-in: identity, site marked, fasting, allergies, blood arranged.</summary>
    public bool ChecklistDone { get; set; }
}

public class ImplantDto
{
    public string Name { get; set; } = "";
    public string? Manufacturer { get; set; }
    public string? SerialNo { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal Rate { get; set; }
}

public class CompleteSurgeryRequest
{
    public string? OperativeNotes { get; set; }
    public string? AnaesthesiaNotes { get; set; }
    public string? Complications { get; set; }
    public List<ImplantDto> Implants { get; set; } = new();
}

public class SurgeryDto
{
    public int Id { get; set; }
    public string SurgeryNo { get; set; } = "";
    public int AdmissionId { get; set; }
    public string IpNo { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string Uhid { get; set; } = "";
    public string BedText { get; set; } = "";
    public int TheatreId { get; set; }
    public string TheatreName { get; set; } = "";
    public int? ProcedureServiceId { get; set; }
    public string ProcedureName { get; set; } = "";
    public int SurgeonId { get; set; }
    public string SurgeonName { get; set; } = "";
    public int? AnaesthetistId { get; set; }
    public string? AnaesthetistName { get; set; }
    public string? AssistantName { get; set; }
    public AnaesthesiaType AnaesthesiaType { get; set; }
    public DateTime ScheduledAt { get; set; }
    public int ExpectedMinutes { get; set; }
    public SurgeryStatus Status { get; set; }
    public string? PreOpDiagnosis { get; set; }
    public bool ConsentTaken { get; set; }
    public bool ChecklistDone { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? OperativeNotes { get; set; }
    public string? AnaesthesiaNotes { get; set; }
    public string? Complications { get; set; }
    public string? CancelReason { get; set; }
    public List<ImplantDto> Implants { get; set; } = new();
    public string TimeText => $"{ScheduledAt:hh:mm tt} ({ExpectedMinutes} min)";
    public int? ActualMinutes => StartedAt is { } s && EndedAt is { } e ? (int)Math.Ceiling((e - s).TotalMinutes) : null;
}

// ---------------- Emergency ----------------

public class ErRegisterRequest
{
    /// <summary>A registered patient; or leave empty and fill the quick details (unknown / unconscious patients too).</summary>
    public int? PatientId { get; set; }
    public string? QuickName { get; set; }
    public Gender QuickGender { get; set; }
    public int? QuickAge { get; set; }
    public ArrivalMode ArrivalMode { get; set; }
    public TriageLevel Triage { get; set; } = TriageLevel.Green;
    public string ChiefComplaint { get; set; } = "";
    public int? Pulse { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? SpO2 { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? Gcs { get; set; }
    public string? BroughtBy { get; set; }
    public string? BroughtByPhone { get; set; }
    public bool IsMlc { get; set; }
    public string? PoliceStation { get; set; }
    public string? InjuryDetails { get; set; }
}

public class ErUpdateRequest
{
    public TriageLevel Triage { get; set; }
    public int? DoctorId { get; set; }
    public string? Notes { get; set; }
    public bool PoliceInformed { get; set; }
}

public class ErCloseRequest
{
    public ErDisposition Disposition { get; set; }
    public string? Note { get; set; }
    /// <summary>For "Admitted": the admission made for this patient.</summary>
    public int? AdmissionId { get; set; }
}

public class ErMlcRequest
{
    public string? PoliceStation { get; set; }
    public string? InjuryDetails { get; set; }
}

public class ErVisitDto
{
    public int Id { get; set; }
    public string CasualtyNo { get; set; } = "";
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public string Uhid { get; set; } = "";
    public string? AgeSex { get; set; }
    public DateTime ArrivedAt { get; set; }
    public ArrivalMode ArrivalMode { get; set; }
    public TriageLevel Triage { get; set; }
    public string ChiefComplaint { get; set; } = "";
    public string? VitalsText { get; set; }
    public string? BroughtBy { get; set; }
    public string? BroughtByPhone { get; set; }
    public bool IsMlc { get; set; }
    public string? MlcNo { get; set; }
    public string? PoliceStation { get; set; }
    public string? InjuryDetails { get; set; }
    public DateTime? PoliceInformedAt { get; set; }
    public int? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public DateTime? SeenAt { get; set; }
    public string? Notes { get; set; }
    public ErStatus Status { get; set; }
    public ErDisposition Disposition { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? DispositionNote { get; set; }
    public int? AdmissionId { get; set; }
    public int WaitingMinutes { get; set; }
    public string WaitText => Status == ErStatus.Closed ? $"{Disposition}" : WaitingMinutes < 60 ? $"{WaitingMinutes} min" : $"{WaitingMinutes / 60} h {WaitingMinutes % 60} min";
    public string TriageText => Triage switch
    {
        TriageLevel.Red => "RED · immediate", TriageLevel.Orange => "ORANGE · 10 min", TriageLevel.Yellow => "YELLOW · 60 min",
        TriageLevel.Green => "GREEN · standard", _ => "BLACK"
    };
}

public class MlcRegisterRow
{
    public string MlcNo { get; set; } = "";
    public DateTime At { get; set; }
    public string Source { get; set; } = "";
    public string RefNo { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string Uhid { get; set; } = "";
    public string? AgeSex { get; set; }
    public string? Address { get; set; }
    public string? BroughtBy { get; set; }
    public string? PoliceStation { get; set; }
    public string? Details { get; set; }
    public DateTime? PoliceInformedAt { get; set; }
    public string? Outcome { get; set; }
}
