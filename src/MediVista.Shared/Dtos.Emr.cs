namespace MediVista.Shared;

public class AllergyDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public AllergyType Type { get; set; }
    public string Allergen { get; set; } = "";
    public string? Reaction { get; set; }
    public AllergySeverity Severity { get; set; }
    public bool IsActive { get; set; } = true;
    public string? NotedBy { get; set; }
    public DateTime NotedAt { get; set; }
    public string Display => $"{Allergen}{(string.IsNullOrWhiteSpace(Reaction) ? "" : " (" + Reaction + ")")} · {Severity}";
}

public class ProblemDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string Problem { get; set; } = "";
    public string? IcdCode { get; set; }
    public DateOnly? OnsetDate { get; set; }
    public bool IsResolved { get; set; }
    public DateOnly? ResolvedOn { get; set; }
    public string? Notes { get; set; }
    public string Display => $"{Problem}{(string.IsNullOrWhiteSpace(IcdCode) ? "" : " [" + IcdCode + "]")}{(OnsetDate is { } d ? " since " + d.ToString("MMM yyyy") : "")}{(IsResolved ? " (resolved)" : "")}";
}

public class DrugDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? GenericName { get; set; }
    public string? Form { get; set; }
    public string? Strength { get; set; }
    public string? DefaultDose { get; set; }
    public string? DefaultFrequency { get; set; }
    public string? DefaultDuration { get; set; }
    public string? Route { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Manufacturer { get; set; }
    public DrugSchedule Schedule { get; set; }
    public string? HsnCode { get; set; }
    public decimal GstPercent { get; set; } = 12;
    public string Unit { get; set; } = "Unit";
    public decimal ReorderLevel { get; set; }
    public bool IsConsumable { get; set; }
    public string Display => $"{Name}{(string.IsNullOrWhiteSpace(GenericName) ? "" : " — " + GenericName)}";
}

public class PrescriptionItemDto
{
    public int? DrugId { get; set; }
    public string DrugName { get; set; } = "";
    public string? Dose { get; set; }
    public string? Frequency { get; set; }
    public string? Duration { get; set; }
    public string? Route { get; set; }
    public string? Instructions { get; set; }
}

/// <summary>What the doctor needs on one screen: allergies, active problems and past visits.</summary>
public class PatientEmrDto
{
    public int PatientId { get; set; }
    /// <summary>Free-text allergy note from the registration form.</summary>
    public string? AllergyNote { get; set; }
    public List<AllergyDto> Allergies { get; set; } = new();
    public List<ProblemDto> Problems { get; set; } = new();
    public List<PastVisitDto> PastVisits { get; set; } = new();
}

public class PastVisitDto
{
    public int OpVisitId { get; set; }
    public string VisitNo { get; set; } = "";
    public DateOnly VisitDate { get; set; }
    public string DoctorName { get; set; } = "";
    public string? Diagnosis { get; set; }
    public List<PrescriptionItemDto> Prescription { get; set; } = new();
    public string Display => $"{VisitDate:dd-MM-yyyy} · {DoctorName} · {Diagnosis ?? "—"}";
}

public class PrescriptionTemplateDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Visible to every doctor (only Admin can create shared templates).</summary>
    public bool IsShared { get; set; }
    public string? OwnerName { get; set; }
    public string? Advice { get; set; }
    public List<PrescriptionItemDto> Items { get; set; } = new();
    public bool IsActive { get; set; } = true;
    public string Display => $"{Name}{(IsShared ? "  (shared)" : "")}  ·  {Items.Count} medicine(s)";
}
