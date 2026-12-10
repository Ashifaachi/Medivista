using System.Net;
using MediVista.Core.Entities;
using MediVista.Core.Services;
using MediVista.Shared;

namespace MediVista.Tests;

[Collection("api")]
public class InpatientTests
{
    private readonly TestApp _app;
    public InpatientTests(TestApp app) => _app = app;

    private static int _n = 800000;
    private static int Next() => Interlocked.Increment(ref _n);

    private async Task<PatientDto> NewPatient()
    {
        var front = await _app.LoginAsync("reception");
        return await front.Post("/api/patients", new PatientDto
        {
            FirstName = "Ward", LastName = "Patient", Gender = Gender.Female, AgeYears = 62,
            Phone = "94471" + Next(), PatientCategoryId = 1, City = "Kozhikode"
        }).Ok<PatientDto>();
    }

    private static async Task<BedDto> FreeBed(HttpClient c, string wardCode)
    {
        var wards = await c.GetAsync("/api/wards").Ok<List<WardDto>>();
        var ward = wards.Single(w => w.Code == wardCode);
        return (await c.GetAsync($"/api/beds?wardId={ward.Id}").Ok<List<BedDto>>()).First(b => b.Status == BedStatus.Available);
    }

    private static async Task<int> DoctorId(HttpClient c) =>
        (await c.GetAsync("/api/doctors").Ok<List<DoctorDto>>()).First(d => d.FullName.Contains("Anil")).Id;

    [Fact]
    public async Task Admission_transfer_charges_final_bill_and_discharge()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var bed = await FreeBed(front, "GW-F");
        var admit = new AdmitRequest
        {
            PatientId = patient.Id, BedId = bed.Id, DoctorId = await DoctorId(front), Type = AdmissionType.Emergency,
            ProvisionalDiagnosis = "Community acquired pneumonia", IsMlc = true
        };
        Assert.Contains("attendant", await front.Post("/api/admissions", admit).Fails());
        admit.AttendantName = "Rasheed"; admit.AttendantPhone = "9447000111"; admit.AttendantRelation = "Son";
        Assert.Contains("MLC number", await front.Post("/api/admissions", admit).Fails());
        admit.IsMlc = false;
        admit.Advance = new PaymentInput { Mode = PaymentMode.Cash, Amount = 5000 };
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post("/api/admissions", admit).Fails(HttpStatusCode.Forbidden);

        var a = await front.Post("/api/admissions", admit).Ok<AdmissionDto>();
        Assert.StartsWith("IP", a.IpNo);
        Assert.Equal(AdmissionStatus.Admitted, a.Status);
        Assert.Contains(bed.BedNo, a.BedText);
        Assert.Contains("already admitted", await front.Post("/api/admissions", admit).Fails());
        var dash = await (await _app.LoginAsync("admin", "Admin@123")).GetAsync("/api/reports/dashboard").Ok<DashboardDto>();
        Assert.True(dash.InPatients >= 1 && dash.BedsOccupied >= 1 && dash.AdmissionsToday >= 1);
        Assert.True(dash.BedsTotal >= dash.BedsOccupied);
        var slip = await (await front.GetAsync($"/api/print/admission/{a.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        Assert.Contains("GENERAL CONSENT", slip);
        Assert.Contains(a.IpNo, slip);
        var other = await NewPatient();
        Assert.Contains("occupied", await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = other.Id, BedId = bed.Id, DoctorId = admit.DoctorId, AttendantName = "X", AttendantPhone = "9000000000"
        }).Fails());
        var board = await nurse.GetAsync("/api/beds").Ok<List<BedDto>>();
        Assert.Equal(a.IpNo, board.Single(b => b.Id == bed.Id).IpNo);

        // nurse posts doctor visits; manual charges need a Manager
        var services = await front.GetAsync("/api/services").Ok<List<ServiceItemDto>>();
        var visit = services.First(s => s.Code == "IPV");
        await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = visit.Id, DoctorId = admit.DoctorId }).Ok<IpChargeDto>();
        await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = visit.Id, DoctorId = admit.DoctorId }).Ok<IpChargeDto>();
        Assert.Contains("Manager", await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { Description = "Special bed", Rate = 100 }).Fails());
        var wrong = await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = services.First(s => s.Code == "IPV-SPL").Id }).Ok<IpChargeDto>();
        await nurse.Post($"/api/admissions/{a.Id}/charges/{wrong.Id}/cancel", new ReasonRequest { Reason = "Posted by mistake" }).Ok<IpChargeDto>();

        // move to a private room; the general bed goes for cleaning
        var pvt = await FreeBed(front, "PVT");
        Assert.Contains("reason", await front.Post($"/api/admissions/{a.Id}/transfer", new TransferBedRequest { BedId = pvt.Id }).Fails());
        a = await front.Post($"/api/admissions/{a.Id}/transfer", new TransferBedRequest { BedId = pvt.Id, Reason = "Family asked for a private room" }).Ok<AdmissionDto>();
        Assert.Equal(2, a.Stays.Count);
        board = await nurse.GetAsync("/api/beds").Ok<List<BedDto>>();
        Assert.Equal(BedStatus.Cleaning, board.Single(b => b.Id == bed.Id).Status);
        Assert.Equal(BedStatus.Occupied, board.Single(b => b.Id == pvt.Id).Status);
        await nurse.Put($"/api/beds/{bed.Id}/status", new BedStatusRequest { Status = BedStatus.Available }).Ok<BedDto>();

        // same day: one day at the dearest bed used (private room 3500 + nursing 500)
        var account = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        Assert.Equal(3500m + 500m + 1000m, account.ChargesTotal);
        Assert.Equal(5000m, account.AdvanceBalance);

        var cashier = await _app.LoginAsync("cashier");
        Assert.Contains("advise discharge", await cashier.Post($"/api/admissions/{a.Id}/final-bill", new FinalBillRequest()).Fails());
        var interim = await (await cashier.GetAsync($"/api/print/ip-interim/{a.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        Assert.Contains("INTERIM BILL", interim);
        await cashier.Post($"/api/admissions/{a.Id}/advise-discharge", new DischargeAdviceRequest()).Fails(HttpStatusCode.Forbidden);
        var doctor = await _app.LoginAsync("dr.anil");
        a = await doctor.Post($"/api/admissions/{a.Id}/advise-discharge", new DischargeAdviceRequest { Type = DischargeType.Normal, Notes = "Review in OP after 1 week" }).Ok<AdmissionDto>();
        Assert.Equal(AdmissionStatus.DischargeAdvised, a.Status);

        var bill = await cashier.Post($"/api/admissions/{a.Id}/final-bill", new FinalBillRequest()).Ok<BillDto>();
        Assert.Equal(BillType.IP, bill.BillType);
        Assert.StartsWith("IPB", bill.BillNo);
        Assert.Equal(5000m, bill.NetAmount);
        Assert.Equal(2m, bill.Items.Single(i => i.Description.StartsWith("Doctor Visit")).Quantity);
        Assert.Contains("already made", await cashier.Post($"/api/admissions/{a.Id}/final-bill", new FinalBillRequest()).Fails());
        Assert.Contains("final bill is ready", await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = visit.Id }).Fails());

        Assert.Contains("still due", await front.Post($"/api/admissions/{a.Id}/discharge", new DischargeRequest()).Fails());
        await cashier.Post($"/api/bills/{bill.Id}/payments", new PaymentInput { Mode = PaymentMode.Advance, Amount = 5000 }).Ok<BillDto>();
        a = await front.Post($"/api/admissions/{a.Id}/discharge", new DischargeRequest { Type = DischargeType.Normal }).Ok<AdmissionDto>();
        Assert.Equal(AdmissionStatus.Discharged, a.Status);
        Assert.Equal(bill.BillNo, a.FinalBillNo);
        board = await nurse.GetAsync("/api/beds").Ok<List<BedDto>>();
        Assert.Equal(BedStatus.Cleaning, board.Single(b => b.Id == pvt.Id).Status);
        Assert.Null(board.Single(b => b.Id == pvt.Id).AdmissionId);
        await nurse.Put($"/api/beds/{pvt.Id}/status", new BedStatusRequest { Status = BedStatus.Available }).Ok<BedDto>();
        Assert.Contains("discharged", await front.Post($"/api/admissions/{a.Id}/transfer", new TransferBedRequest { BedId = bed.Id, Reason = "x" }).Fails());
    }

    [Fact]
    public async Task Admission_can_be_cancelled_soon_after_and_beds_can_be_blocked()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var bed = await FreeBed(front, "GW-M");
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = bed.Id, DoctorId = await DoctorId(front), AttendantName = "Mini", AttendantPhone = "9447000222"
        }).Ok<AdmissionDto>();
        Assert.Contains("reason", await front.Post($"/api/admissions/{a.Id}/cancel", new ReasonRequest()).Fails());
        a = await front.Post($"/api/admissions/{a.Id}/cancel", new ReasonRequest { Reason = "Patient went to another hospital" }).Ok<AdmissionDto>();
        Assert.Equal(AdmissionStatus.Cancelled, a.Status);

        var nurse = await _app.LoginAsync("nurse");
        Assert.Contains("why", await nurse.Put($"/api/beds/{bed.Id}/status", new BedStatusRequest { Status = BedStatus.Blocked }).Fails());
        await nurse.Put($"/api/beds/{bed.Id}/status", new BedStatusRequest { Status = BedStatus.Blocked, Note = "Oxygen line repair" }).Ok<BedDto>();
        Assert.Contains("blocked", await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = bed.Id, DoctorId = a.DoctorId, AttendantName = "Mini", AttendantPhone = "9447000222"
        }).Fails());
        await nurse.Put($"/api/beds/{bed.Id}/status", new BedStatusRequest { Status = BedStatus.Available }).Ok<BedDto>();

        // masters: a new ward with a bed (Admin / Manager)
        var admin = await _app.LoginAsync("admin", "Admin@123");
        var cats = await admin.GetAsync("/api/bed-categories").Ok<List<BedCategoryDto>>();
        var ward = await admin.Post("/api/wards", new WardDto { Code = "W" + Next(), Name = "Test Ward" }).Ok<WardDto>();
        var newBed = await admin.Post("/api/beds", new BedDto { WardId = ward.Id, BedNo = "t1", BedCategoryId = cats[0].Id }).Ok<BedDto>();
        Assert.Equal("T1", newBed.BedNo);
        Assert.Contains("already exists", await admin.Post("/api/beds", new BedDto { WardId = ward.Id, BedNo = "T1", BedCategoryId = cats[0].Id }).Fails());
        await nurse.Post("/api/wards", new WardDto { Code = "X" + Next(), Name = "Nope" }).Fails(HttpStatusCode.Forbidden);
    }

    [Fact]
    public void Bed_days_by_midnight_census()
    {
        var svc = new InpatientService(null!, null!, null!, null!, new TestClock(), null!);
        var gen = new BedCategory { Id = 1, Name = "General", DailyRate = 800 };
        var pvt = new BedCategory { Id = 2, Name = "Private", DailyRate = 3500 };
        var icu = new BedCategory { Id = 3, Name = "ICU", DailyRate = 7500 };
        static DateTime Ist(int day, int hour) => new DateTime(2026, 12, day, hour, 0, 0, DateTimeKind.Utc).AddHours(-5.5);

        // 10 Dec 22:00 general → 12 Dec 09:00 private → 14 Dec 11:00 discharge: 2 + 2 days
        var a = new Admission();
        a.Stays.Add(new BedStay { BedCategory = gen, FromAt = Ist(10, 22), ToAt = Ist(12, 9) });
        a.Stays.Add(new BedStay { BedCategory = pvt, FromAt = Ist(12, 9), ToAt = Ist(14, 11) });
        var days = svc.BedDays(a, Ist(14, 11));
        Assert.Equal(2, days.Single(d => d.Category.Id == 1).Days);
        Assert.Equal(2, days.Single(d => d.Category.Id == 2).Days);

        // day care 08:00 → 17:00, moved to ICU for an hour: one ICU day
        var dc = new Admission();
        dc.Stays.Add(new BedStay { BedCategory = gen, FromAt = Ist(10, 8), ToAt = Ist(10, 12) });
        dc.Stays.Add(new BedStay { BedCategory = icu, FromAt = Ist(10, 12), ToAt = Ist(10, 13) });
        dc.Stays.Add(new BedStay { BedCategory = gen, FromAt = Ist(10, 13), ToAt = Ist(10, 17) });
        Assert.Equal((3, 1), svc.BedDays(dc, Ist(10, 17)).Select(d => (d.Category.Id, d.Days)).Single());

        // still admitted: counted up to now
        var open = new Admission();
        open.Stays.Add(new BedStay { BedCategory = gen, FromAt = Ist(10, 9) });
        Assert.Equal(3, svc.BedDays(open, Ist(13, 8)).Single().Days);
    }

    [Fact]
    public async Task Pharmacy_issue_goes_on_the_ip_account_and_must_be_settled_before_discharge()
    {
        var admin = await _app.LoginAsync("admin", "Admin@123");
        var drug = await admin.Post("/api/drugs", new DrugDto
        {
            Name = $"Ipmed {Next()}", GenericName = "Ipzolam", Form = "Tablet", Strength = "5 mg", Schedule = DrugSchedule.H,
            GstPercent = 12, Unit = "Tablet"
        }).Ok<DrugDto>();
        var mgr = await _app.LoginAsync("manager");
        var pharm = (await mgr.GetAsync("/api/stores").Ok<List<StoreDto>>()).Single(s => s.Code == "PHARM").Id;
        var today = _app.Clock.Today;
        await mgr.Post("/api/grns", new CreateGrnRequest
        {
            VendorId = 1, StoreId = pharm, InvoiceNo = "IPINV" + Next(), InvoiceDate = today,
            Items = { new GrnItemInput { DrugId = drug.Id, BatchNo = "IPB" + Next(), ExpiryDate = today.AddMonths(18), Quantity = 50, PurchaseRate = 10, Mrp = 20 } }
        }).Ok<GrnDto>();

        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = (await FreeBed(front, "GW-F")).Id, DoctorId = await DoctorId(front),
            AttendantName = "Ravi", AttendantPhone = "9447000333",
            Advance = new PaymentInput { Mode = PaymentMode.Cash, Amount = 2000 }
        }).Ok<AdmissionDto>();

        var ph = await _app.LoginAsync("pharmacist");
        var sale = new PharmacySaleRequest
        {
            PatientId = patient.Id, StoreId = pharm, AdmissionId = a.Id,
            Items = { new PharmacySaleItemInput { DrugId = drug.Id, Quantity = 10 } },
            Payments = { new PaymentInput { Mode = PaymentMode.Cash, Amount = 200 } }
        };
        Assert.Contains("IP account", await ph.Post("/api/pharmacy/sales", sale).Fails());
        sale.Payments.Clear();
        // Schedule H without a prescriber's name: the admitting consultant's order covers it
        var bill = await ph.Post("/api/pharmacy/sales", sale).Ok<BillDto>();
        Assert.Equal(200m, bill.NetAmount);
        Assert.Contains("Anil", bill.PrescriberName);

        // unused tablets come back: the IP account goes down, nothing is paid out
        var item = bill.Items.Single();
        bill = await ph.Post($"/api/pharmacy/sales/{bill.Id}/return", new PharmacyReturnRequest
        {
            Reason = "Stopped by doctor", Items = { new PharmacyReturnLine { BillItemId = item.Id, Quantity = 4 } }
        }).Ok<BillDto>();

        var nurse = await _app.LoginAsync("nurse");
        var acc = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        Assert.Equal(bill.BillNo, acc.PharmacyBills.Single().BillNo);
        Assert.Equal(120m, acc.PharmacyDue);
        Assert.Equal(drug.Name, acc.PharmacyBills.Single().Medicines.Single());

        var doctor = await _app.LoginAsync("dr.anil");
        await doctor.Post($"/api/admissions/{a.Id}/advise-discharge", new DischargeAdviceRequest { Type = DischargeType.Normal }).Ok<AdmissionDto>();
        var cashier = await _app.LoginAsync("cashier");
        var final = await cashier.Post($"/api/admissions/{a.Id}/final-bill", new FinalBillRequest()).Ok<BillDto>();
        await cashier.Post($"/api/bills/{final.Id}/payments", new PaymentInput { Mode = PaymentMode.Advance, Amount = final.NetAmount }).Ok<BillDto>();
        Assert.Contains("Pharmacy bills still due", await front.Post($"/api/admissions/{a.Id}/discharge", new DischargeRequest()).Fails());
        await cashier.Post($"/api/bills/{bill.Id}/payments", new PaymentInput { Mode = PaymentMode.Advance, Amount = 120 }).Ok<BillDto>();
        a = await front.Post($"/api/admissions/{a.Id}/discharge", new DischargeRequest { Type = DischargeType.Normal }).Ok<AdmissionDto>();
        Assert.Equal(AdmissionStatus.Discharged, a.Status);

        Assert.Contains("closed", await ph.Post("/api/pharmacy/sales", sale).Fails());
    }

    [Fact]
    public async Task Discharge_summary_draft_final_allergy_check_and_reopen()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post($"/api/patients/{patient.Id}/allergies", new AllergyDto
        {
            Type = AllergyType.Drug, Allergen = "Penicillin", Reaction = "Rash", Severity = AllergySeverity.Moderate
        }).Ok<AllergyDto>();
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = (await FreeBed(front, "GW-F")).Id, DoctorId = await DoctorId(front),
            AttendantName = "Sasi", AttendantPhone = "9447000444", ProvisionalDiagnosis = "Community acquired pneumonia"
        }).Ok<AdmissionDto>();

        var doctor = await _app.LoginAsync("dr.anil");
        var d = await doctor.GetAsync($"/api/admissions/{a.Id}/discharge-summary").Ok<DischargeSummaryDto>();
        Assert.False(d.Exists);
        Assert.Equal("Community acquired pneumonia", d.FinalDiagnosis);   // started from the admission

        d.CourseInHospital = "Treated with IV antibiotics. Afebrile from day 3.";
        d.Medications.Add(new PrescriptionItemDto { DrugName = "Amoxicillin 500", Dose = "1 cap", Frequency = "1-1-1", Duration = "5 days" });
        await nurse.Put($"/api/admissions/{a.Id}/discharge-summary", d).Fails(HttpStatusCode.Forbidden);
        d = await doctor.Put($"/api/admissions/{a.Id}/discharge-summary", d).Ok<DischargeSummaryDto>();
        Assert.True(d.Exists);
        Assert.False(d.IsFinal);
        Assert.Contains("Advise discharge", await doctor.Post($"/api/admissions/{a.Id}/discharge-summary/finalize", d).Fails());

        await doctor.Post($"/api/admissions/{a.Id}/advise-discharge", new DischargeAdviceRequest { Type = DischargeType.Normal }).Ok<AdmissionDto>();
        Assert.Contains("condition at discharge", await doctor.Post($"/api/admissions/{a.Id}/discharge-summary/finalize", d).Fails());
        d.ConditionAtDischarge = "Stable, afebrile";
        d.FollowUpDate = _app.Clock.Today.AddDays(7);
        // a medicine matching the recorded allergy needs the doctor to confirm
        d.Medications[0].DrugName = "Penicillin V 250";
        Assert.Contains("ALLERGY WARNING", await doctor.Post($"/api/admissions/{a.Id}/discharge-summary/finalize", d).Fails());
        d.Medications[0] = new PrescriptionItemDto { DrugName = "Azithromycin 500", Dose = "1 tab", Frequency = "1-0-0", Duration = "3 days" };
        d = await doctor.Post($"/api/admissions/{a.Id}/discharge-summary/finalize", d).Ok<DischargeSummaryDto>();
        Assert.True(d.IsFinal);
        Assert.Equal("dr.anil", d.FinalizedBy);
        Assert.Single(d.Medications);

        Assert.Contains("final", await doctor.Put($"/api/admissions/{a.Id}/discharge-summary", d).Fails());
        var html = await (await nurse.GetAsync($"/api/print/discharge-summary/{a.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        Assert.Contains("DISCHARGE SUMMARY", html);
        Assert.Contains("Azithromycin 500", html);
        Assert.DoesNotContain("not valid until finalised", html);

        await doctor.Post($"/api/admissions/{a.Id}/discharge-summary/reopen", new ReasonRequest { Reason = "Correct dose" }).Fails(HttpStatusCode.Forbidden);
        var admin = await _app.LoginAsync("admin", "Admin@123");
        d = await admin.Post($"/api/admissions/{a.Id}/discharge-summary/reopen", new ReasonRequest { Reason = "Correct dose" }).Ok<DischargeSummaryDto>();
        Assert.False(d.IsFinal);
    }

    [Fact]
    public async Task Nursing_chart_vitals_notes_drug_orders_and_doses()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = (await FreeBed(front, "GW-F")).Id, DoctorId = await DoctorId(front),
            AttendantName = "Leela", AttendantPhone = "9447000555"
        }).Ok<AdmissionDto>();
        var url = $"/api/admissions/{a.Id}/nursing";
        var nurse = await _app.LoginAsync("nurse");
        var doctor = await _app.LoginAsync("dr.anil");

        // vitals: sanity checks, abnormal flag, intake / output
        Assert.Contains("at least one", await nurse.Post($"{url}/vitals", new IpVitalDto()).Fails());
        Assert.Contains("SpO2", await nurse.Post($"{url}/vitals", new IpVitalDto { SpO2 = 120 }).Fails());
        Assert.Contains("both systolic", await nurse.Post($"{url}/vitals", new IpVitalDto { BpSystolic = 120 }).Fails());
        Assert.Contains("future", await nurse.Post($"{url}/vitals", new IpVitalDto { Pulse = 80, RecordedAt = _app.Clock.Now.AddHours(2) }).Fails());
        await front.Post($"{url}/vitals", new IpVitalDto { Pulse = 80 }).Fails(HttpStatusCode.Forbidden);
        var v = await nurse.Post($"{url}/vitals", new IpVitalDto { TemperatureF = 101.8m, Pulse = 118, BpSystolic = 130, BpDiastolic = 84, SpO2 = 95, IntakeMl = 500 }).Ok<IpVitalDto>();
        Assert.True(v.Abnormal);
        await nurse.Post($"{url}/vitals", new IpVitalDto { OutputMl = 300 }).Ok<IpVitalDto>();

        // notes: progress notes are the doctor's; only the author strikes out a note
        Assert.Contains("Only a doctor", await nurse.Post($"{url}/notes", new IpNoteInput { Type = IpNoteType.DoctorProgress, Text = "x" }).Fails());
        var note = await nurse.Post($"{url}/notes", new IpNoteInput { Type = IpNoteType.Nursing, Text = "Febrile, tepid sponging given" }).Ok<IpNoteDto>();
        await doctor.Post($"{url}/notes", new IpNoteInput { Type = IpNoteType.DoctorProgress, Text = "Day 1. Start IV antibiotics." }).Ok<IpNoteDto>();
        Assert.Contains("author", await doctor.Post($"{url}/notes/{note.Id}/strike", new ReasonRequest { Reason = "wrong" }).Fails());
        (await nurse.Post($"{url}/notes/{note.Id}/strike", new ReasonRequest { Reason = "Wrong patient" })).EnsureSuccessStatusCode();

        // drug chart
        var order = new MedOrderInput { DrugName = "Inj. Ceftriaxone", Dose = "1 g", Route = "IV", Frequency = "12th hourly" };
        await nurse.Post($"{url}/orders", order).Fails(HttpStatusCode.Forbidden);
        var o = await doctor.Post($"{url}/orders", order).Ok<MedOrderDto>();
        Assert.Contains("already on the drug chart", await doctor.Post($"{url}/orders", order).Fails());
        var stat = await doctor.Post($"{url}/orders", new MedOrderInput { DrugName = "Inj. Paracetamol", Dose = "1 g", Route = "IV", IsStat = true }).Ok<MedOrderDto>();
        Assert.Equal("STAT", stat.Frequency);

        // MAR: double-dose guard, STAT completes after one dose, held needs a reason
        await nurse.Post($"{url}/orders/{o.Id}/doses", new DoseInput { Status = DoseStatus.Given }).Ok<DoseDto>();
        Assert.Contains("already given", await nurse.Post($"{url}/orders/{o.Id}/doses", new DoseInput { Status = DoseStatus.Given }).Fails());
        Assert.Contains("why", await nurse.Post($"{url}/orders/{o.Id}/doses", new DoseInput { Status = DoseStatus.Held }).Fails());
        await nurse.Post($"{url}/orders/{stat.Id}/doses", new DoseInput { Status = DoseStatus.Given }).Ok<DoseDto>();
        Assert.Contains("STAT", await nurse.Post($"{url}/orders/{stat.Id}/doses", new DoseInput { Status = DoseStatus.Given }).Fails());
        Assert.Contains("why", await doctor.Post($"{url}/orders/{o.Id}/stop", new ReasonRequest()).Fails());
        await doctor.Post($"{url}/orders/{o.Id}/stop", new ReasonRequest { Reason = "Culture sensitive to oral drug" }).Ok<MedOrderDto>();
        Assert.Contains("stopped", await nurse.Post($"{url}/orders/{o.Id}/doses", new DoseInput { Status = DoseStatus.Given }).Fails());

        var chart = await nurse.GetAsync(url).Ok<NursingChartDto>();
        Assert.Equal(2, chart.Vitals.Count);
        Assert.Equal(500, chart.IntakeToday);
        Assert.Equal(300, chart.OutputToday);
        Assert.True(chart.Notes.Single(n => n.Id == note.Id).IsStruck);
        Assert.Equal(MedOrderStatus.Stopped, chart.Orders.Single(x => x.Id == o.Id).Status);
        Assert.Equal(MedOrderStatus.Completed, chart.Orders.Single(x => x.Id == stat.Id).Status);
        Assert.Equal(1, chart.Orders.Single(x => x.Id == o.Id).GivenToday);
        Assert.Equal(2, chart.Doses.Count);
    }

    [Fact]
    public async Task Surgery_schedule_clash_start_complete_and_charges()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = (await FreeBed(front, "SEMI")).Id, DoctorId = await DoctorId(front),
            AttendantName = "Ramesh", AttendantPhone = "9447000666", ProvisionalDiagnosis = "Acute appendicitis"
        }).Ok<AdmissionDto>();
        var doctors = await front.GetAsync("/api/doctors").Ok<List<DoctorDto>>();
        var surgeon = doctors.First(d => d.FullName.Contains("Anil")).Id;
        var anaesthetist = doctors.First(d => d.Id != surgeon).Id;
        var theatres = await front.GetAsync("/api/ot/theatres").Ok<List<TheatreDto>>();
        var ot = theatres.Single(t => t.Code == "OT-2");
        var appx = (await front.GetAsync("/api/services").Ok<List<ServiceItemDto>>()).Single(x => x.Code == "SX-APPX");

        var when = _app.Clock.Now.Date.AddDays(3).AddHours(9);
        var req = new ScheduleSurgeryRequest
        {
            AdmissionId = a.Id, TheatreId = ot.Id, ProcedureServiceId = appx.Id, SurgeonId = surgeon,
            AnaesthesiaType = AnaesthesiaType.General, ScheduledAt = when, ExpectedMinutes = 90
        };
        Assert.Contains("anaesthetist", await front.Post("/api/ot/surgeries", req).Fails());
        req.AnaesthetistId = anaesthetist;
        var cashier = await _app.LoginAsync("cashier");
        await cashier.Post("/api/ot/surgeries", req).Fails(HttpStatusCode.Forbidden);
        var sx = await front.Post("/api/ot/surgeries", req).Ok<SurgeryDto>();
        Assert.StartsWith("OT", sx.SurgeryNo);
        Assert.Equal("Appendicectomy (laparoscopic)", sx.ProcedureName);
        Assert.Equal("Acute appendicitis", sx.PreOpDiagnosis);

        // same theatre 10:00 clashes; same surgeon in another theatre too
        var other = await NewPatient();
        var b = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = other.Id, BedId = (await FreeBed(front, "SEMI")).Id, DoctorId = surgeon, AttendantName = "Ravi", AttendantPhone = "9447000777"
        }).Ok<AdmissionDto>();
        var clash = new ScheduleSurgeryRequest
        {
            AdmissionId = b.Id, TheatreId = ot.Id, ProcedureName = "Excision of lipoma", SurgeonId = anaesthetist,
            AnaesthesiaType = AnaesthesiaType.Local, ScheduledAt = when.AddHours(1), ExpectedMinutes = 30
        };
        Assert.Contains("is booked", await front.Post("/api/ot/surgeries", clash).Fails());
        clash.TheatreId = theatres.Single(t => t.Code == "MOT").Id; clash.SurgeonId = surgeon;
        Assert.Contains("is operating", await front.Post("/api/ot/surgeries", clash).Fails());
        clash.ScheduledAt = when.AddHours(2);
        var minor = await front.Post("/api/ot/surgeries", clash).Ok<SurgeryDto>();
        Assert.Contains("why", await front.Post($"/api/ot/surgeries/{minor.Id}/cancel", new ReasonRequest()).Fails());
        minor = await front.Post($"/api/ot/surgeries/{minor.Id}/cancel", new ReasonRequest { Reason = "Patient unfit" }).Ok<SurgeryDto>();
        Assert.Equal(SurgeryStatus.Cancelled, minor.Status);

        var day = await front.GetAsync($"/api/ot/surgeries?date={DateOnly.FromDateTime(when):yyyy-MM-dd}").Ok<List<SurgeryDto>>();
        Assert.Contains(day, x => x.Id == sx.Id);

        // start: consent and checklist; complete: notes, implant serial; charges reach the IP account
        var nurse = await _app.LoginAsync("nurse");
        Assert.Contains("consent", await nurse.Post($"/api/ot/surgeries/{sx.Id}/start", new StartSurgeryRequest { ChecklistDone = true }).Fails());
        Assert.Contains("checklist", await nurse.Post($"/api/ot/surgeries/{sx.Id}/start", new StartSurgeryRequest { ConsentTaken = true }).Fails());
        sx = await nurse.Post($"/api/ot/surgeries/{sx.Id}/start", new StartSurgeryRequest { ConsentTaken = true, ChecklistDone = true }).Ok<SurgeryDto>();
        Assert.Equal(SurgeryStatus.InProgress, sx.Status);
        var doctor = await _app.LoginAsync("dr.anil");
        await nurse.Post($"/api/ot/surgeries/{sx.Id}/complete", new CompleteSurgeryRequest { OperativeNotes = "x" }).Fails(HttpStatusCode.Forbidden);
        Assert.Contains("operative notes", await doctor.Post($"/api/ot/surgeries/{sx.Id}/complete", new CompleteSurgeryRequest()).Fails());
        var done = new CompleteSurgeryRequest
        {
            OperativeNotes = "Inflamed appendix removed laparoscopically. No perforation.",
            Implants = { new ImplantDto { Name = "Hem-o-lok clip", Quantity = 2, Rate = 750 } }
        };
        Assert.Contains("serial", await doctor.Post($"/api/ot/surgeries/{sx.Id}/complete", done).Fails());
        done.Implants[0].SerialNo = "LOT-55821";
        sx = await doctor.Post($"/api/ot/surgeries/{sx.Id}/complete", done).Ok<SurgeryDto>();
        Assert.Equal(SurgeryStatus.Completed, sx.Status);
        Assert.Single(sx.Implants);

        var acc = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        Assert.Equal(35000m, acc.Charges.Single(c => c.Description.StartsWith("Surgery")).Amount);
        Assert.Equal(6000m, acc.Charges.Single(c => c.Description.Contains("general")).Amount);
        Assert.Equal(2500m, acc.Charges.Single(c => c.Description.StartsWith("OT charges")).Amount);   // 1 hour (or part)
        Assert.Equal(1500m, acc.Charges.Single(c => c.Description.StartsWith("Implant")).Amount);
        Assert.Contains("Start the surgery", await doctor.Post($"/api/ot/surgeries/{sx.Id}/complete", done).Fails());
    }

    [Fact]
    public async Task Casualty_triage_mlc_register_and_admission()
    {
        var front = await _app.LoginAsync("reception");
        await (await _app.LoginAsync("cashier")).Post("/api/emergency", new ErRegisterRequest { ChiefComplaint = "x" }).Fails(HttpStatusCode.Forbidden);

        // unknown road-traffic victim brought by police: quick registration + MLC number
        var rta = new ErRegisterRequest
        {
            QuickGender = Gender.Male, QuickAge = 35, ArrivalMode = ArrivalMode.Police, Triage = TriageLevel.Red,
            ChiefComplaint = "Road traffic accident, unconscious", Pulse = 120, BpSystolic = 90, BpDiastolic = 60, Gcs = 9, IsMlc = true
        };
        Assert.Contains("police station", await front.Post("/api/emergency", rta).Fails());
        rta.BroughtBy = "SI Manoj, Kasaba PS"; rta.PoliceStation = "Kasaba"; rta.InjuryDetails = "Head injury, bleeding from left ear";
        Assert.Contains("phone", await front.Post("/api/emergency", rta).Fails());
        rta.BroughtByPhone = "9447" + Next();
        var v = await front.Post("/api/emergency", rta).Ok<ErVisitDto>();
        Assert.StartsWith("ER", v.CasualtyNo);
        Assert.StartsWith("MLC/", v.MlcNo);
        Assert.Equal("Unknown male", v.PatientName);

        var minor = await front.Post("/api/emergency", new ErRegisterRequest
        {
            PatientId = (await NewPatient()).Id, ArrivalMode = ArrivalMode.WalkIn, Triage = TriageLevel.Green, ChiefComplaint = "Cut on finger"
        }).Ok<ErVisitDto>();
        Assert.Contains("already in casualty", await front.Post("/api/emergency", new ErRegisterRequest { PatientId = minor.PatientId, ChiefComplaint = "x" }).Fails());
        var board = await front.GetAsync("/api/emergency").Ok<List<ErVisitDto>>();
        Assert.True(board.FindIndex(x => x.Id == v.Id) < board.FindIndex(x => x.Id == minor.Id));   // red before green

        // doctor sees; minor case found to be an assault → MLC now
        var doctorId = await DoctorId(front);
        var doctor = await _app.LoginAsync("dr.anil");
        Assert.Contains("doctor must see", await doctor.Post($"/api/emergency/{minor.Id}/close", new ErCloseRequest { Disposition = ErDisposition.Discharged }).Fails());
        Assert.Contains("MLC first", await doctor.Put($"/api/emergency/{minor.Id}", new ErUpdateRequest { Triage = TriageLevel.Green, PoliceInformed = true }).Fails());
        minor = await doctor.Post($"/api/emergency/{minor.Id}/mlc", new ErMlcRequest { PoliceStation = "Town", InjuryDetails = "Knife cut, alleged assault" }).Ok<ErVisitDto>();
        Assert.StartsWith("MLC/", minor.MlcNo);
        Assert.NotEqual(v.MlcNo, minor.MlcNo);
        minor = await doctor.Put($"/api/emergency/{minor.Id}", new ErUpdateRequest { Triage = TriageLevel.Yellow, DoctorId = doctorId, PoliceInformed = true, Notes = "Suturing done" }).Ok<ErVisitDto>();
        Assert.Equal(ErStatus.InTreatment, minor.Status);
        Assert.NotNull(minor.PoliceInformedAt);
        minor = await doctor.Post($"/api/emergency/{minor.Id}/close", new ErCloseRequest { Disposition = ErDisposition.Discharged }).Ok<ErVisitDto>();
        Assert.Equal(ErStatus.Closed, minor.Status);

        // the RTA victim is admitted to ICU: the MLC follows to the admission
        await doctor.Put($"/api/emergency/{v.Id}", new ErUpdateRequest { Triage = TriageLevel.Red, DoctorId = doctorId }).Ok<ErVisitDto>();
        Assert.Contains("Admit the patient first", await doctor.Post($"/api/emergency/{v.Id}/close", new ErCloseRequest { Disposition = ErDisposition.Admitted }).Fails());
        var adm = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = v.PatientId, BedId = (await FreeBed(front, "ICU")).Id, DoctorId = doctorId, Type = AdmissionType.Emergency,
            AttendantName = "Police", AttendantPhone = rta.BroughtByPhone
        }).Ok<AdmissionDto>();
        v = await doctor.Post($"/api/emergency/{v.Id}/close", new ErCloseRequest { Disposition = ErDisposition.Admitted }).Ok<ErVisitDto>();
        Assert.Equal(adm.Id, v.AdmissionId);
        adm = await front.GetAsync($"/api/admissions/{adm.Id}").Ok<AdmissionDto>();
        Assert.True(adm.IsMlc);
        Assert.Equal(v.MlcNo, adm.MlcNo);

        var today = _app.Clock.Today.ToString("yyyy-MM-dd");
        await front.GetAsync($"/api/emergency/mlc-register?from={today}&to={today}").Fails(HttpStatusCode.Forbidden);
        var reg = await doctor.GetAsync($"/api/emergency/mlc-register?from={today}&to={today}").Ok<List<MlcRegisterRow>>();
        Assert.Single(reg, r => r.MlcNo == v.MlcNo);   // counted once, not again from the admission
        Assert.Contains(reg, r => r.MlcNo == minor.MlcNo && r.PoliceInformedAt != null);
        var html = await (await doctor.GetAsync($"/api/print/mlc-register?from={today}&to={today}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        Assert.Contains("MEDICO-LEGAL CASE REGISTER", html);
        Assert.Contains(v.MlcNo!, html);
    }

    [Fact]
    public async Task Package_covers_stay_and_included_services_extras_billed_on_top()
    {
        var admin = await _app.LoginAsync("admin", "Admin@123");
        var packages = await admin.GetAsync("/api/ip-packages").Ok<List<IpPackageDto>>();
        var hernia = packages.Single(p => p.Code == "HERNIA");
        Assert.False(hernia.IncludesRadiology);
        Assert.Contains("already used", await admin.Post("/api/ip-packages", new IpPackageDto { Code = "hernia", Name = "Dup", Amount = 1, StayDays = 1 }).Fails());
        var front = await _app.LoginAsync("reception");
        await front.Post("/api/ip-packages", new IpPackageDto { Code = "X1", Name = "X", Amount = 1 }).Fails(HttpStatusCode.Forbidden);

        var patient = await NewPatient();
        var bed = await FreeBed(front, "GW-F");
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = bed.Id, DoctorId = await DoctorId(front), Type = AdmissionType.Planned,
            ProvisionalDiagnosis = "Right inguinal hernia", AttendantName = "Salim", AttendantPhone = "9447000222", AttendantRelation = "Husband"
        }).Ok<AdmissionDto>();

        var nurse = await _app.LoginAsync("nurse");
        Assert.Contains("Manager", await nurse.Put($"/api/admissions/{a.Id}/package", new IpPackageRequest { PackageId = hernia.Id, Amount = 38000 }).Fails());
        var manager = await _app.LoginAsync("manager");
        Assert.Contains("why", await manager.Put($"/api/admissions/{a.Id}/package", new IpPackageRequest { PackageId = hernia.Id, Amount = 38000 }).Fails());
        a = await manager.Put($"/api/admissions/{a.Id}/package", new IpPackageRequest { PackageId = hernia.Id, Amount = 38000, Note = "Staff relative" }).Ok<AdmissionDto>();
        Assert.Equal(38000m, a.PackageAmount);
        Assert.Contains("Hernia", a.PackageText);

        var services = await front.GetAsync("/api/services").Ok<List<ServiceItemDto>>();
        var visit = services.First(s => s.Code == "IPV");
        var xray = services.First(s => s.Category == ServiceCategory.Radiology && s.IsActive);
        await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = visit.Id, DoctorId = a.DoctorId }).Ok<IpChargeDto>();
        var rad = await nurse.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { ServiceItemId = xray.Id }).Ok<IpChargeDto>();
        await manager.Post($"/api/admissions/{a.Id}/charges", new IpChargeInput { Description = "Implant: Prolene mesh 15x15", Category = ServiceCategory.Procedure, Rate = 3000 }).Ok<IpChargeDto>();

        var account = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        Assert.Equal(38000m + rad.Amount + 3000m, account.ChargesTotal);
        Assert.All(account.Charges.Where(c => c.Category is ServiceCategory.Room or ServiceCategory.Nursing), c => Assert.True(c.InPackage));
        Assert.True(account.Charges.Single(c => c.Description.StartsWith("Doctor Visit")).InPackage);
        Assert.False(account.Charges.Single(c => c.Description.StartsWith("Implant:")).InPackage);

        var doctor = await _app.LoginAsync("dr.anil");
        await doctor.Post($"/api/admissions/{a.Id}/advise-discharge", new DischargeAdviceRequest { Type = DischargeType.Normal }).Ok<AdmissionDto>();
        var cashier = await _app.LoginAsync("cashier");
        var bill = await cashier.Post($"/api/admissions/{a.Id}/final-bill", new FinalBillRequest()).Ok<BillDto>();
        Assert.Equal(38000m, bill.Items.Single(i => i.Category == ServiceCategory.Package).Rate);
        Assert.DoesNotContain(bill.Items, i => i.Description.StartsWith("Doctor Visit") || i.Category == ServiceCategory.Room);
        Assert.Contains(bill.Items, i => i.Description.StartsWith("Implant:"));
        Assert.Equal(38000m + rad.Amount + 3000m, bill.NetAmount);
        Assert.Contains("final bill is ready", await manager.Put($"/api/admissions/{a.Id}/package", new IpPackageRequest { Note = "x" }).Fails());
    }

    [Fact]
    public async Task Ward_lab_and_xray_orders_go_on_the_ip_account()
    {
        var front = await _app.LoginAsync("reception");
        var patient = await NewPatient();
        var bed = await FreeBed(front, "GW-F");
        var a = await front.Post("/api/admissions", new AdmitRequest
        {
            PatientId = patient.Id, BedId = bed.Id, DoctorId = await DoctorId(front), Type = AdmissionType.Emergency,
            ProvisionalDiagnosis = "Fever with thrombocytopenia", AttendantName = "Rajan", AttendantPhone = "9447000333", AttendantRelation = "Son"
        }).Ok<AdmissionDto>();
        var svc = (await front.GetAsync("/api/services").Ok<List<ServiceItemDto>>()).ToDictionary(s => s.Code, s => s.Id);

        var doctor = await _app.LoginAsync("dr.anil");
        Assert.Contains("not both", await doctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = patient.Id, AdmissionId = a.Id, OpVisitId = 1, ServiceItemIds = { svc["CBC"] }
        }).Fails());
        var orders = await doctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = patient.Id, AdmissionId = a.Id, ServiceItemIds = { svc["CBC"], svc["XR-CH"] }, Priority = OrderPriority.Urgent
        }).Ok<List<OrderDto>>();
        Assert.All(orders.SelectMany(o => o.Items), i => { Assert.Equal(OrderItemStatus.Billed, i.Status); Assert.Equal("IP account", i.BillNo); });

        var nurse = await _app.LoginAsync("nurse");
        var account = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        var cbcCharge = account.Charges.Single(c => c.ServiceItemId == svc["CBC"]);
        var xrCharge = account.Charges.Single(c => c.ServiceItemId == svc["XR-CH"]);
        Assert.True(cbcCharge.Amount > 0 && xrCharge.Amount > 0);

        // the lab collects without a counter bill; then the charge stays
        var lab = orders.Single(o => o.Type == InvestigationType.Laboratory);
        await (await _app.LoginAsync("lab")).Post($"/api/lab/orders/{lab.Id}/collect", new CollectSampleRequest()).Ok<OrderDto>();
        var manager = await _app.LoginAsync("manager");
        Assert.Contains("already taken", await manager.Post($"/api/admissions/{a.Id}/charges/{cbcCharge.Id}/cancel", new ReasonRequest { Reason = "x" }).Fails());

        // X-ray not done yet: removing the charge cancels the test
        await manager.Post($"/api/admissions/{a.Id}/charges/{xrCharge.Id}/cancel", new ReasonRequest { Reason = "Doctor cancelled the X-ray" }).Ok<IpChargeDto>();
        var xr = await doctor.GetAsync($"/api/orders/{orders.Single(o => o.Type == InvestigationType.Radiology).Id}").Ok<OrderDto>();
        Assert.Equal(OrderItemStatus.Cancelled, xr.Items.Single().Status);
        account = await nurse.GetAsync($"/api/admissions/{a.Id}/account").Ok<IpAccountDto>();
        Assert.Equal(account.Charges.Where(c => !c.IsCancelled).Sum(c => c.Amount), account.ChargesTotal);
        Assert.True(account.Charges.Single(c => c.Id == xrCharge.Id).IsCancelled);
    }
}
