using System.Net;
using MediVista.Shared;

namespace MediVista.Tests;

[Collection("api")]
public class EmrTests
{
    private readonly TestApp _app;
    public EmrTests(TestApp app) => _app = app;

    private static int _phone = 500000;

    private async Task<(PatientDto Patient, OpVisitDto Visit)> PatientWithVisit(string? allergyNote = null)
    {
        var front = await _app.LoginAsync("reception");
        var p = await front.Post("/api/patients", new PatientDto
        {
            FirstName = "Emr", LastName = "Patient", Gender = Gender.Female, AgeYears = 45, Allergies = allergyNote,
            Phone = "98472" + Interlocked.Increment(ref _phone), PatientCategoryId = 1, City = "Kochi"
        }).Ok<PatientDto>();
        var visit = (await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = p.Id, DoctorId = 1, Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 300 }
        }).Ok<OpVisitCreatedResponse>()).Visit;
        return (p, visit);
    }

    [Fact]
    public async Task Allergies_and_problem_list_by_nurse_and_doctor()
    {
        var (p, _) = await PatientWithVisit();
        var nurse = await _app.LoginAsync("nurse");
        var allergy = await nurse.Post($"/api/patients/{p.Id}/allergies", new AllergyDto
        {
            Type = AllergyType.Drug, Allergen = "Penicillin", Reaction = "Rash", Severity = AllergySeverity.Severe
        }).Ok<AllergyDto>();
        Assert.True(allergy.Id > 0);
        Assert.Contains("already", await nurse.Post($"/api/patients/{p.Id}/allergies", new AllergyDto { Allergen = "penicillin" }).Fails());
        Assert.Contains("real allergies", await nurse.Post($"/api/patients/{p.Id}/allergies", new AllergyDto { Allergen = "NKDA" }).Fails());

        var front = await _app.LoginAsync("reception");
        await front.Post($"/api/patients/{p.Id}/allergies", new AllergyDto { Allergen = "Sulfa" }).Fails(HttpStatusCode.Forbidden);

        var doctor = await _app.LoginAsync("dr.anil");
        var problem = await doctor.Post($"/api/patients/{p.Id}/problems", new ProblemDto
        {
            Problem = "Type 2 diabetes mellitus", IcdCode = "e11.9", OnsetDate = new DateOnly(2020, 3, 1)
        }).Ok<ProblemDto>();
        Assert.Equal("E11.9", problem.IcdCode);
        problem.IsResolved = true;
        var resolved = await doctor.Put($"/api/patients/{p.Id}/problems/{problem.Id}", problem).Ok<ProblemDto>();
        Assert.NotNull(resolved.ResolvedOn);

        // remove the allergy (marked inactive, kept for history)
        allergy.IsActive = false;
        await nurse.Put($"/api/patients/{p.Id}/allergies/{allergy.Id}", allergy).Ok<AllergyDto>();
        var emr = await front.GetAsync($"/api/patients/{p.Id}/emr").Ok<PatientEmrDto>();
        Assert.Empty(emr.Allergies);
        Assert.Single(emr.Problems);
    }

    [Fact]
    public async Task Prescription_is_checked_against_allergies_and_printed()
    {
        var (p, visit) = await PatientWithVisit(allergyNote: "Sulfa drugs");
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post($"/api/patients/{p.Id}/allergies", new AllergyDto
        {
            Type = AllergyType.Drug, Allergen = "Amoxicillin", Reaction = "Hives", Severity = AllergySeverity.Moderate
        }).Ok<AllergyDto>();

        var doctor = await _app.LoginAsync("dr.anil");
        var drugs = await doctor.GetAsync("/api/drugs?q=amox").Ok<List<DrugDto>>();
        var amox = drugs.First(d => d.Name.StartsWith("Amoxicillin 500"));
        var para = (await doctor.GetAsync("/api/drugs?q=paracetamol 500").Ok<List<DrugDto>>()).Single();

        var rx = new List<PrescriptionItemDto>
        {
            new() { DrugId = para.Id, DrugName = para.Name, Dose = "1 tab", Frequency = "1-1-1", Duration = "3 days", Instructions = "after food" },
            new() { DrugId = amox.Id, DrugName = amox.Name, Dose = "1 cap", Frequency = "1-1-1", Duration = "5 days" },
        };
        var warn = await doctor.Put($"/api/op-visits/{visit.Id}/consultation", new ConsultationRequest
        {
            Diagnosis = "Acute pharyngitis", Prescription = rx
        }).Fails();
        Assert.Contains("ALLERGY WARNING", warn);
        Assert.Contains("Amoxicillin", warn);

        // a free-text allergy from registration is also checked
        Assert.Contains("Sulfa", await doctor.Put($"/api/op-visits/{visit.Id}/consultation", new ConsultationRequest
        {
            Prescription = new() { new() { DrugName = "Sulfamethoxazole + Trimethoprim" } }
        }).Fails());

        // doctor changes the antibiotic: saves without warning
        rx[1] = new PrescriptionItemDto { DrugName = "Azithromycin 500", Dose = "1 tab", Frequency = "1-0-0", Duration = "3 days" };
        var saved = await doctor.Put($"/api/op-visits/{visit.Id}/consultation", new ConsultationRequest
        {
            Diagnosis = "Acute pharyngitis", Advice = "Warm saline gargles", Prescription = rx
        }).Ok<OpVisitDto>();
        Assert.Equal(2, saved.Prescription.Count);
        Assert.Equal("Paracetamol 500", saved.Prescription[0].DrugName);

        // a deliberate override is allowed and audited
        rx.Add(new PrescriptionItemDto { DrugId = amox.Id, DrugName = amox.Name });
        var overridden = await doctor.Put($"/api/op-visits/{visit.Id}/consultation", new ConsultationRequest
        {
            Diagnosis = "Acute pharyngitis", Prescription = rx, AllergyOverride = true, Complete = true
        }).Ok<OpVisitDto>();
        Assert.Equal(3, overridden.Prescription.Count);

        var html = await (await doctor.GetAsync($"/api/print/prescription/{visit.Id}")).Content.ReadAsStringAsync();
        Assert.Contains("Paracetamol 500", html);
        Assert.Contains("Amoxicillin (Hives)", html);
        Assert.Contains("Sulfa drugs", html);

        // the next visit shows this one in the history
        var emr = await doctor.GetAsync($"/api/patients/{p.Id}/emr").Ok<PatientEmrDto>();
        Assert.Contains(emr.PastVisits, v => v.OpVisitId == visit.Id && v.Prescription.Count == 3);
    }

    [Fact]
    public async Task Drug_master_is_managed_by_admin_only()
    {
        var doctor = await _app.LoginAsync("dr.anil");
        await doctor.Post("/api/drugs", new DrugDto { Name = "Test drug" }).Fails(HttpStatusCode.Forbidden);
        var admin = await _app.LoginAsync("admin", "Admin@123");
        var d = await admin.Post("/api/drugs", new DrugDto { Name = "Zinc 20 test", GenericName = "Zinc sulphate", DefaultDose = "1 tab" }).Ok<DrugDto>();
        Assert.Contains("already exists", await admin.Post("/api/drugs", new DrugDto { Name = "zinc 20 TEST" }).Fails());
        d.IsActive = false;
        await admin.Put($"/api/drugs/{d.Id}", d).Ok<DrugDto>();
        Assert.DoesNotContain(await doctor.GetAsync("/api/drugs?q=zinc 20").Ok<List<DrugDto>>(), x => x.Id == d.Id);
    }

    [Fact]
    public async Task Prescription_templates_are_private_unless_shared_by_admin()
    {
        var anil = await _app.LoginAsync("dr.anil");
        var mine = await anil.Post("/api/prescription-templates", new PrescriptionTemplateDto
        {
            Name = "Viral fever adult " + Guid.NewGuid().ToString("N")[..6], Advice = "Fluids, rest",
            Items = { new() { DrugName = "Paracetamol 650", Dose = "1 tab", Frequency = "1-0-1", Duration = "3 days" } }
        }).Ok<PrescriptionTemplateDto>();
        Assert.False(mine.IsShared);
        Assert.Contains("Anil Kumar", mine.OwnerName);

        Assert.Contains("Only Admin", await anil.Post("/api/prescription-templates", new PrescriptionTemplateDto
        {
            Name = "Shared one", IsShared = true, Items = { new() { DrugName = "ORS" } }
        }).Fails());
        Assert.Contains("at least one medicine", await anil.Post("/api/prescription-templates", new PrescriptionTemplateDto { Name = "Empty" }).Fails());

        var admin = await _app.LoginAsync("admin", "Admin@123");
        var shared = await admin.Post("/api/prescription-templates", new PrescriptionTemplateDto
        {
            Name = "Acute gastroenteritis " + Guid.NewGuid().ToString("N")[..6], IsShared = true,
            Items = { new() { DrugName = "ORS", Dose = "1 sachet", Frequency = "after each loose stool" } }
        }).Ok<PrescriptionTemplateDto>();

        var fathima = await _app.LoginAsync("dr.fathima");
        var seen = await fathima.GetAsync("/api/prescription-templates").Ok<List<PrescriptionTemplateDto>>();
        Assert.Contains(seen, t => t.Id == shared.Id);
        Assert.DoesNotContain(seen, t => t.Id == mine.Id);
        Assert.Contains("own templates", await fathima.Put($"/api/prescription-templates/{mine.Id}", mine).Fails());

        // reception cannot use templates at all
        var front = await _app.LoginAsync("reception");
        await front.GetAsync("/api/prescription-templates").Fails(HttpStatusCode.Forbidden);

        // owner deletes (deactivates) the template
        mine.IsActive = false;
        await anil.Put($"/api/prescription-templates/{mine.Id}", mine).Ok<PrescriptionTemplateDto>();
        Assert.DoesNotContain(await anil.GetAsync("/api/prescription-templates").Ok<List<PrescriptionTemplateDto>>(), t => t.Id == mine.Id);
    }
}
