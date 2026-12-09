using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    // Short builders for the catalogue below.
    private static LabReferenceRange R(decimal? low, decimal? high, decimal? critLow = null, decimal? critHigh = null,
        Gender? g = null, decimal ageFrom = 0, decimal ageTo = 200, string? text = null) =>
        new() { Low = low, High = high, CriticalLow = critLow, CriticalHigh = critHigh, Gender = g, AgeFromYears = ageFrom, AgeToYears = ageTo, NormalText = text };

    private static LabParameter N(string name, string? unit, int dec, string? section, params LabReferenceRange[] ranges) =>
        new() { Name = name, Unit = unit, DecimalPlaces = dec, Section = section, ResultType = LabResultType.Numeric, Ranges = ranges.ToList() };

    private static LabParameter O(string name, string options, string normal, string? section) =>
        new() { Name = name, ResultType = LabResultType.Option, Options = options, NormalValues = normal, Section = section, DecimalPlaces = 0 };

    private static LabParameter T(string name, string? unit, string? normalText, string? section) =>
        new() { Name = name, Unit = unit, ResultType = LabResultType.Text, Section = section, DecimalPlaces = 0,
                Ranges = normalText == null ? new() : new() { R(null, null, text: normalText) } };

    private const Gender M = Gender.Male, F = Gender.Female;

    /// <summary>Common adult reference ranges. Each lab must review these against its own analysers.</summary>
    private static Dictionary<string, (string Sample, int Tat, LabParameter[] Parameters)> LabCatalog() => new()
    {
        ["CBC"] = ("Blood (EDTA)", 4, new[]
        {
            N("Haemoglobin", "g/dL", 1, "Haematology", R(13.0m, 17.0m, 7, 20, M, 12), R(12.0m, 15.0m, 7, 20, F, 12), R(11.0m, 14.0m, 7, 20, null, 0.5m, 12)),
            N("Total WBC Count", "cells/cumm", 0, "Haematology", R(4000, 11000, 2000, 30000)),
            N("RBC Count", "million/cumm", 2, "Haematology", R(4.5m, 5.5m, g: M), R(3.8m, 4.8m, g: F)),
            N("Packed Cell Volume (PCV)", "%", 1, "Haematology", R(40, 50, g: M), R(36, 46, g: F)),
            N("Platelet Count", "lakhs/cumm", 2, "Haematology", R(1.5m, 4.1m, 0.5m, 10)),
            N("ESR", "mm/hr", 0, "Haematology", R(0, 15, g: M), R(0, 20, g: F)),
            N("Neutrophils", "%", 0, "Differential Count", R(40, 75)),
            N("Lymphocytes", "%", 0, "Differential Count", R(20, 45)),
            N("Eosinophils", "%", 0, "Differential Count", R(1, 6)),
            N("Monocytes", "%", 0, "Differential Count", R(2, 10)),
            N("Basophils", "%", 0, "Differential Count", R(0, 1)),
            N("MCV", "fL", 1, "Red Cell Indices", R(83, 101)),
            N("MCH", "pg", 1, "Red Cell Indices", R(27, 32)),
            N("MCHC", "g/dL", 1, "Red Cell Indices", R(31.5m, 34.5m)),
        }),
        ["FBS"] = ("Plasma (Fluoride)", 2, new[] { N("Glucose - Fasting", "mg/dL", 0, null, R(70, 100, 50, 400)) }),
        ["PPBS"] = ("Plasma (Fluoride)", 2, new[] { N("Glucose - Post Prandial (2 hr)", "mg/dL", 0, null, R(null, 140, 50, 400)) }),
        ["LFT"] = ("Serum", 6, new[]
        {
            N("Total Bilirubin", "mg/dL", 2, null, R(0.3m, 1.2m, critHigh: 15)),
            N("Direct Bilirubin", "mg/dL", 2, null, R(0, 0.3m)),
            N("Indirect Bilirubin", "mg/dL", 2, null, R(0.2m, 0.9m)),
            N("SGOT (AST)", "U/L", 0, null, R(0, 40)),
            N("SGPT (ALT)", "U/L", 0, null, R(0, 41)),
            N("Alkaline Phosphatase", "U/L", 0, null, R(44, 147)),
            N("Total Protein", "g/dL", 1, null, R(6.4m, 8.3m)),
            N("Albumin", "g/dL", 1, null, R(3.5m, 5.2m)),
            N("Globulin", "g/dL", 1, null, R(2.0m, 3.5m)),
            N("A/G Ratio", null, 2, null, R(1.0m, 2.1m)),
        }),
        ["RFT"] = ("Serum", 6, new[]
        {
            N("Blood Urea", "mg/dL", 0, null, R(17, 43, critHigh: 200)),
            N("Serum Creatinine", "mg/dL", 2, null, R(0.7m, 1.3m, critHigh: 10, g: M), R(0.6m, 1.1m, critHigh: 10, g: F)),
            N("Uric Acid", "mg/dL", 1, null, R(3.5m, 7.2m, g: M), R(2.6m, 6.0m, g: F)),
            N("Sodium", "mmol/L", 0, "Electrolytes", R(136, 145, 120, 160)),
            N("Potassium", "mmol/L", 1, "Electrolytes", R(3.5m, 5.1m, 2.5m, 6.5m)),
            N("Chloride", "mmol/L", 0, "Electrolytes", R(98, 107)),
        }),
        ["LIPID"] = ("Serum (fasting)", 6, new[]
        {
            N("Total Cholesterol", "mg/dL", 0, null, R(null, 200)),
            N("Triglycerides", "mg/dL", 0, null, R(null, 150, critHigh: 1000)),
            N("HDL Cholesterol", "mg/dL", 0, null, R(40, null, g: M), R(50, null, g: F)),
            N("LDL Cholesterol", "mg/dL", 0, null, R(null, 100)),
            N("VLDL Cholesterol", "mg/dL", 0, null, R(null, 30)),
            N("Total Cholesterol / HDL Ratio", null, 1, null, R(null, 5.0m)),
        }),
        ["TFT"] = ("Serum", 24, new[]
        {
            N("T3 (Total)", "ng/mL", 2, null, R(0.8m, 2.0m)),
            N("T4 (Total)", "µg/dL", 1, null, R(5.1m, 14.1m)),
            N("TSH", "µIU/mL", 2, null, R(0.27m, 4.2m)),
        }),
        ["HBA1C"] = ("Blood (EDTA)", 24, new[]
        {
            N("HbA1c", "%", 1, null, R(null, 5.6m, text: "< 5.7 (Pre-diabetes 5.7 - 6.4, Diabetes >= 6.5)")),
            N("Estimated Average Glucose", "mg/dL", 0, null),
        }),
        ["URINE"] = ("Urine (spot)", 2, new[]
        {
            O("Colour", "Pale yellow,Yellow,Dark yellow,Amber,Red,Brown", "Pale yellow,Yellow", "Physical Examination"),
            O("Appearance", "Clear,Slightly turbid,Turbid", "Clear", "Physical Examination"),
            N("pH", null, 1, "Chemical Examination", R(4.6m, 8.0m)),
            N("Specific Gravity", null, 3, "Chemical Examination", R(1.005m, 1.030m)),
            O("Protein (Albumin)", "Nil,Trace,1+,2+,3+,4+", "Nil", "Chemical Examination"),
            O("Sugar", "Nil,Trace,1+,2+,3+,4+", "Nil", "Chemical Examination"),
            O("Ketone Bodies", "Negative,Positive", "Negative", "Chemical Examination"),
            O("Bile Pigments", "Negative,Positive", "Negative", "Chemical Examination"),
            T("Pus Cells", "/hpf", "0 - 5", "Microscopic Examination"),
            T("Epithelial Cells", "/hpf", "Few", "Microscopic Examination"),
            T("RBCs", "/hpf", "Nil", "Microscopic Examination"),
            O("Casts", "Nil,Present", "Nil", "Microscopic Examination"),
            O("Crystals", "Nil,Present", "Nil", "Microscopic Examination"),
        }),
    };

    private static (string Code, string Name, string Technique, string Findings, string Impression)[] RadiologyTemplates() => new[]
    {
        ("XR-CH", "Chest X-ray - Normal", "PA view.",
         "Both lung fields are clear.\nBoth hila are normal.\nCardiac size and shape are within normal limits.\nBoth costophrenic angles are clear.\nBony thorax and soft tissues appear normal.",
         "No significant abnormality detected."),
        ("XR-LS", "Lumbar Spine X-ray - Normal", "AP and lateral views.",
         "Normal lumbar lordosis is maintained.\nVertebral bodies show normal height and alignment.\nIntervertebral disc spaces are maintained.\nPedicles and posterior elements are normal.\nNo fracture or destructive lesion is seen.",
         "Normal study."),
        ("USG-AB", "USG Abdomen & Pelvis - Normal", "Real-time ultrasonography of abdomen and pelvis.",
         "LIVER: Normal in size and echotexture. No focal lesion. Intrahepatic biliary radicles not dilated.\nGALL BLADDER: Well distended. Wall normal. No calculus.\nCBD: Normal in calibre.\nPANCREAS: Normal in size and echotexture.\nSPLEEN: Normal in size and echotexture.\nKIDNEYS: Both kidneys normal in size and echotexture. Corticomedullary differentiation maintained. No calculus or hydronephrosis.\nURINARY BLADDER: Well distended. Wall normal. No calculus.\nNo free fluid in the abdomen.",
         "No significant abnormality detected."),
        ("CT-BR", "CT Brain (Plain) - Normal", "Axial non-contrast CT sections of the brain.",
         "Brain parenchyma shows normal grey-white matter differentiation.\nNo intracranial haemorrhage, infarct or space-occupying lesion.\nVentricles and sulci are normal for age.\nMidline structures are central.\nPosterior fossa structures are normal.\nCalvarium is intact.",
         "Normal non-contrast CT brain."),
        ("MRI-BR", "MRI Brain (Plain) - Normal", "Multiplanar multisequence MRI of the brain without contrast.",
         "Brain parenchyma shows normal signal intensity.\nNo restricted diffusion to suggest acute infarct.\nNo haemorrhage or mass lesion.\nVentricular system and sulcal spaces are normal.\nBrainstem and cerebellum are normal.\nVisualised paranasal sinuses and orbits are normal.",
         "Normal MRI brain."),
    };

    /// <summary>
    /// Lab parameters / reference ranges and radiology report templates for services with the standard codes.
    /// Only fills what is empty, so it is safe on every start and never overwrites a lab's own setup.
    /// </summary>
    public static async Task SeedInvestigationCatalogAsync(AppDbContext db)
    {
        var catalog = LabCatalog();
        var labServices = await db.ServiceItems.Include(s => s.LabParameters)
            .Where(s => s.Category == ServiceCategory.Laboratory && catalog.Keys.Contains(s.Code)).ToListAsync();
        foreach (var s in labServices.Where(s => s.LabParameters.Count == 0))
        {
            var (sample, tat, parameters) = catalog[s.Code];
            s.SampleType ??= sample;
            s.TurnaroundHours ??= tat;
            int order = 0;
            foreach (var p in parameters) { p.SortOrder = ++order; s.LabParameters.Add(p); }
        }

        var templates = RadiologyTemplates();
        var codes = templates.Select(t => t.Code).ToList();
        var radServices = await db.ServiceItems
            .Where(s => s.Category == ServiceCategory.Radiology && codes.Contains(s.Code)).ToDictionaryAsync(s => s.Code, s => s.Id);
        var haveTemplate = await db.RadiologyTemplates.Where(t => t.ServiceItemId != null).Select(t => t.ServiceItemId!.Value).ToListAsync();
        foreach (var t in templates)
            if (radServices.TryGetValue(t.Code, out var sid) && !haveTemplate.Contains(sid))
                db.RadiologyTemplates.Add(new RadiologyTemplate
                {
                    ServiceItemId = sid, Name = t.Name, Technique = t.Technique, Findings = t.Findings, Impression = t.Impression
                });
        await db.SaveChangesAsync();
    }

    /// <summary>Demo logins added in Phase 2 (also added to demo databases created earlier).</summary>
    public static async Task SeedDemoPhase2Async(AppDbContext db)
    {
        var dep = await db.Departments.ToDictionaryAsync(d => d.Code, d => d.Id);
        var staff = new (string User, string Name, string Role, string Dept)[]
        {
            ("lab", "Lab Technician", Roles.LabTechnician, "LAB"),
            ("lab2", "Senior Lab Technician", Roles.LabTechnician, "LAB"),
            ("radiology", "Radiographer", Roles.Radiographer, "RAD"),
        };
        foreach (var s in staff)
            if (!await db.Users.AnyAsync(u => u.Username == s.User))
                db.Users.Add(new AppUser
                {
                    Username = s.User, FullName = s.Name, Role = s.Role,
                    DepartmentId = dep.TryGetValue(s.Dept, out var d) ? d : null, PasswordHash = Hash("Demo@123")
                });
        await db.SaveChangesAsync();
    }
}
