namespace MediVista.Shared;

// ---------- Lab test master ----------
public class LabReferenceRangeDto
{
    public int Id { get; set; }
    /// <summary>Null = applies to all genders.</summary>
    public Gender? Gender { get; set; }
    /// <summary>Age band in years (0 to 200 = all ages). Days for newborns: use fractions, e.g. 0.08 = 1 month.</summary>
    public decimal AgeFromYears { get; set; }
    public decimal AgeToYears { get; set; } = 200;
    public decimal? Low { get; set; }
    public decimal? High { get; set; }
    public decimal? CriticalLow { get; set; }
    public decimal? CriticalHigh { get; set; }
    /// <summary>Shown on the report when the range is not numeric, e.g. "Negative".</summary>
    public string? NormalText { get; set; }
}

public class LabParameterDto
{
    public int Id { get; set; }
    public int ServiceItemId { get; set; }
    public string Name { get; set; } = "";
    public string? Unit { get; set; }
    public int SortOrder { get; set; }
    public LabResultType ResultType { get; set; }
    /// <summary>For Option results: comma separated choices, e.g. "Negative,Trace,1+,2+,3+".</summary>
    public string? Options { get; set; }
    /// <summary>For Option/Text results: values that count as normal (comma separated).</summary>
    public string? NormalValues { get; set; }
    public int DecimalPlaces { get; set; } = 1;
    public string? Section { get; set; }
    public bool IsActive { get; set; } = true;
    public List<LabReferenceRangeDto> Ranges { get; set; } = new();
}

public class LabTestDto
{
    public int ServiceItemId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? SampleType { get; set; }
    public int? TurnaroundHours { get; set; }
    public List<LabParameterDto> Parameters { get; set; } = new();
}

// ---------- Orders ----------
public class CreateOrderRequest
{
    public int PatientId { get; set; }
    public int? OpVisitId { get; set; }
    /// <summary>Ward order for an in-patient: charged to the IP account, no counter payment.</summary>
    public int? AdmissionId { get; set; }
    public int? DoctorId { get; set; }
    public List<int> ServiceItemIds { get; set; } = new();
    public OrderPriority Priority { get; set; }
    public string? ClinicalNotes { get; set; }
}

public class BillOrdersRequest
{
    public List<int> OrderItemIds { get; set; } = new();
    public PaymentInput? Payment { get; set; }
}

public class OrderItemDto
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = "";
    public InvestigationType Type { get; set; }
    public int ServiceItemId { get; set; }
    public string TestCode { get; set; } = "";
    public string TestName { get; set; } = "";
    public string? SampleType { get; set; }
    public OrderItemStatus Status { get; set; }
    public OrderPriority Priority { get; set; }
    public int? BillId { get; set; }
    public string? BillNo { get; set; }
    public string? SampleNo { get; set; }
    public DateTime? CollectedAt { get; set; }
    public string? CollectedBy { get; set; }
    public DateTime? PerformedAt { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public string? PerformedBy { get; set; }
    public DateTime? ResultEnteredAt { get; set; }
    public string? ResultEnteredBy { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public string? ValidatedBy { get; set; }
    public string? RejectionReason { get; set; }
    public string? Remarks { get; set; }
    public bool HasCritical { get; set; }
    public bool HasAbnormal { get; set; }
    // Patient (for worklists)
    public int PatientId { get; set; }
    public string Uhid { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string PatientAgeGender { get; set; } = "";
    public string? DoctorName { get; set; }
    public string? ClinicalNotes { get; set; }
    public DateTime OrderedAt { get; set; }

    /// <summary>The report is final and can be printed.</summary>
    public bool ReportReady => Status == OrderItemStatus.Validated;

    /// <summary>Status in the words each department uses.</summary>
    public string StatusText => (Type, Status) switch
    {
        (_, OrderItemStatus.Ordered) => "Not billed",
        (_, OrderItemStatus.Cancelled) => "Cancelled",
        (InvestigationType.Laboratory, OrderItemStatus.Billed) => "Awaiting sample",
        (InvestigationType.Laboratory, OrderItemStatus.SampleCollected) => "Sample collected",
        (InvestigationType.Laboratory, OrderItemStatus.ResultEntered) => "Result entered",
        (InvestigationType.Laboratory, OrderItemStatus.Validated) => "Validated",
        (InvestigationType.Radiology, OrderItemStatus.Billed) => ScheduledAt is { } at ? $"Booked {at:dd-MM HH:mm}" : "Awaiting scan",
        (InvestigationType.Radiology, OrderItemStatus.Performed) => "Scan done",
        (InvestigationType.Radiology, OrderItemStatus.ResultEntered) => "Report draft",
        (InvestigationType.Radiology, OrderItemStatus.Validated) => "Report final",
        _ => Status.ToString()
    };
}

public class OrderDto
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = "";
    public InvestigationType Type { get; set; }
    public int PatientId { get; set; }
    public string Uhid { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string PatientAgeGender { get; set; } = "";
    public int? OpVisitId { get; set; }
    public int? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public OrderPriority Priority { get; set; }
    public string? ClinicalNotes { get; set; }
    public DateTime OrderedAt { get; set; }
    public string? OrderedBy { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
}

// ---------- Lab results ----------
public class LabResultInput
{
    public int ParameterId { get; set; }
    public string? Value { get; set; }
}

public class SaveLabResultsRequest
{
    public List<LabResultInput> Results { get; set; } = new();
    public string? Remarks { get; set; }
}

public class LabResultDto
{
    public int ParameterId { get; set; }
    public string Name { get; set; } = "";
    public string? Section { get; set; }
    public string? Unit { get; set; }
    public LabResultType ResultType { get; set; }
    public string? Options { get; set; }
    public string? Value { get; set; }
    public ResultFlag Flag { get; set; }
    /// <summary>The reference range that applies to this patient, as printed, e.g. "13.0 - 17.0".</summary>
    public string? ReferenceText { get; set; }
    public int SortOrder { get; set; }
}

public class LabItemResultsDto
{
    public OrderItemDto Item { get; set; } = new();
    public List<LabResultDto> Results { get; set; } = new();
}

public class CollectSampleRequest
{
    public List<int> OrderItemIds { get; set; } = new();
}

public class ReasonRequest
{
    public string? Reason { get; set; }
}

// ---------- Radiology ----------
public class RadiologyReportDto
{
    public OrderItemDto Item { get; set; } = new();
    public string? Technique { get; set; }
    public string? Findings { get; set; }
    public string? Impression { get; set; }
}

public class SaveRadiologyReportRequest
{
    public string? Technique { get; set; }
    public string? Findings { get; set; }
    public string? Impression { get; set; }
    public bool Finalize { get; set; }
}

public class RadiologyTemplateDto
{
    public int Id { get; set; }
    public int? ServiceItemId { get; set; }
    public string Name { get; set; } = "";
    public string? Technique { get; set; }
    public string? Findings { get; set; }
    public string? Impression { get; set; }
}

public class ScheduleScanRequest
{
    /// <summary>Local hospital time.</summary>
    public DateTime ScheduledAt { get; set; }
}
