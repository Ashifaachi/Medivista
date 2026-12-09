using System.Net;
using MediVista.Shared;

namespace MediVista.Tests;

[Collection("api")]
public class InvestigationTests
{
    private readonly TestApp _app;
    public InvestigationTests(TestApp app) => _app = app;

    private static int _phone = 300000;

    private async Task<PatientDto> Register(Gender gender = Gender.Male, int age = 40)
    {
        var front = await _app.LoginAsync("reception");
        return await front.Post("/api/patients", new PatientDto
        {
            FirstName = "Inv", LastName = "Patient", Gender = gender, AgeYears = age,
            Phone = "98471" + Interlocked.Increment(ref _phone), PatientCategoryId = 1, City = "Kochi"
        }).Ok<PatientDto>();
    }

    private async Task<Dictionary<string, int>> ServiceIds()
    {
        var c = await _app.LoginAsync("cashier");
        var list = await c.GetAsync("/api/services").Ok<List<ServiceItemDto>>();
        return list.ToDictionary(s => s.Code, s => s.Id);
    }

    [Fact]
    public async Task Doctor_order_to_billed_sample_results_and_validation()
    {
        var svc = await ServiceIds();
        var p = await Register(Gender.Male, 40);
        var front = await _app.LoginAsync("reception");
        var visit = (await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = p.Id, DoctorId = 1, Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 300 }
        }).Ok<OpVisitCreatedResponse>()).Visit;

        // Doctor orders CBC + FBS + chest X-ray: one lab order and one radiology order
        var doctor = await _app.LoginAsync("dr.anil");
        var orders = await doctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = p.Id, OpVisitId = visit.Id, ServiceItemIds = { svc["CBC"], svc["FBS"], svc["XR-CH"] },
            ClinicalNotes = "Fever 5 days, ? anaemia"
        }).Ok<List<OrderDto>>();
        Assert.Equal(2, orders.Count);
        var lab = orders.Single(o => o.Type == InvestigationType.Laboratory);
        Assert.Equal(2, lab.Items.Count);
        Assert.All(orders.SelectMany(o => o.Items), i => Assert.Equal(OrderItemStatus.Ordered, i.Status));
        Assert.Equal(1, lab.DoctorId);

        Assert.Contains("already ordered", await doctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = p.Id, OpVisitId = visit.Id, ServiceItemIds = { svc["CBC"] }
        }).Fails());
        var otherDoctor = await _app.LoginAsync("dr.fathima");
        Assert.Contains("another doctor", await otherDoctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = p.Id, OpVisitId = visit.Id, ServiceItemIds = { svc["LFT"] }
        }).Fails());
        await front.Post("/api/orders", new CreateOrderRequest { PatientId = p.Id, ServiceItemIds = { svc["LFT"] } })
            .Fails(HttpStatusCode.Forbidden);

        // Lab cannot collect before billing
        var labTech = await _app.LoginAsync("lab");
        Assert.Contains("not billed", await labTech.Post($"/api/lab/orders/{lab.Id}/collect", new CollectSampleRequest
        {
            OrderItemIds = lab.Items.Select(i => i.Id).ToList()
        }).Fails());

        // Cashier sees the ordered tests and bills the two lab tests
        var cashier = await _app.LoginAsync("cashier");
        var pending = await cashier.GetAsync($"/api/orders/pending-billing?patientId={p.Id}").Ok<List<OrderItemDto>>();
        Assert.Equal(3, pending.Count);
        var bill = await cashier.Post("/api/orders/bill", new BillOrdersRequest
        {
            OrderItemIds = lab.Items.Select(i => i.Id).ToList(),
            Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 380 }
        }).Ok<BillDto>();
        Assert.Equal(380, bill.NetAmount);
        Assert.Equal(0, bill.Balance);
        Assert.Equal(visit.Id, bill.OpVisitId);
        Assert.Contains("already billed", await cashier.Post("/api/orders/bill", new BillOrdersRequest
        {
            OrderItemIds = { lab.Items[0].Id }
        }).Fails());
        Assert.Single(await cashier.GetAsync($"/api/orders/pending-billing?patientId={p.Id}").Ok<List<OrderItemDto>>());

        // Lab worklist -> collect samples (sample number given)
        var work = await labTech.GetAsync("/api/lab/worklist?pendingOnly=true").Ok<List<OrderItemDto>>();
        Assert.Contains(work, w => w.OrderId == lab.Id && w.Status == OrderItemStatus.Billed);
        var collected = await labTech.Post($"/api/lab/orders/{lab.Id}/collect", new CollectSampleRequest()).Ok<OrderDto>();
        Assert.All(collected.Items, i => Assert.Equal(OrderItemStatus.SampleCollected, i.Status));
        Assert.StartsWith("S", collected.Items[0].SampleNo);

        // Result entry: reference ranges for a 40-year-old man, flags worked out
        var cbcItem = collected.Items.Single(i => i.TestCode == "CBC");
        var sheet = await labTech.GetAsync($"/api/lab/items/{cbcItem.Id}/results").Ok<LabItemResultsDto>();
        Assert.Equal(14, sheet.Results.Count);
        var hb = sheet.Results.Single(r => r.Name == "Haemoglobin");
        Assert.Equal("13 - 17", hb.ReferenceText);
        var wbc = sheet.Results.Single(r => r.Name == "Total WBC Count");

        Assert.Contains("must be a number", await labTech.Put($"/api/lab/items/{cbcItem.Id}/results", new SaveLabResultsRequest
        {
            Results = { new LabResultInput { ParameterId = hb.ParameterId, Value = "abc" } }
        }).Fails());
        var saved = await labTech.Put($"/api/lab/items/{cbcItem.Id}/results", new SaveLabResultsRequest
        {
            Results =
            {
                new LabResultInput { ParameterId = hb.ParameterId, Value = "6,5" },   // comma decimal accepted
                new LabResultInput { ParameterId = wbc.ParameterId, Value = "12500" },
            }
        }).Ok<LabItemResultsDto>();
        Assert.Equal(ResultFlag.CriticalLow, saved.Results.Single(r => r.Name == "Haemoglobin").Flag);
        Assert.Equal("6.5", saved.Results.Single(r => r.Name == "Haemoglobin").Value);
        Assert.Equal(ResultFlag.High, saved.Results.Single(r => r.Name == "Total WBC Count").Flag);
        Assert.True(saved.Item.HasCritical);
        Assert.Equal(OrderItemStatus.ResultEntered, saved.Item.Status);

        // Validation needs a second person
        Assert.Contains("another person", await labTech.Post($"/api/lab/items/{cbcItem.Id}/validate", new { }).Fails());
        var senior = await _app.LoginAsync("lab2");
        var validated = await senior.Post($"/api/lab/items/{cbcItem.Id}/validate", new { }).Ok<OrderItemDto>();
        Assert.Equal(OrderItemStatus.Validated, validated.Status);
        Assert.Equal("lab2", validated.ValidatedBy);

        // Locked after validation; amend with a reason reopens it
        Assert.Contains("Amend", await labTech.Put($"/api/lab/items/{cbcItem.Id}/results", new SaveLabResultsRequest
        {
            Results = { new LabResultInput { ParameterId = hb.ParameterId, Value = "7.5" } }
        }).Fails());
        await senior.Post($"/api/lab/items/{cbcItem.Id}/amend", new ReasonRequest()).Fails();
        var amended = await senior.Post($"/api/lab/items/{cbcItem.Id}/amend", new ReasonRequest { Reason = "Typing error in Hb" }).Ok<OrderItemDto>();
        Assert.Equal(OrderItemStatus.ResultEntered, amended.Status);
        await senior.Post($"/api/lab/items/{cbcItem.Id}/validate", new { }).Ok<OrderItemDto>();

        // The doctor reads the results; the cashier cannot
        var forDoctor = await doctor.GetAsync($"/api/lab/items/{cbcItem.Id}/results").Ok<LabItemResultsDto>();
        Assert.Equal(OrderItemStatus.Validated, forDoctor.Item.Status);
        await cashier.GetAsync($"/api/lab/items/{cbcItem.Id}/results").Fails(HttpStatusCode.Forbidden);
        var visitOrders = await doctor.GetAsync($"/api/orders?opVisitId={visit.Id}").Ok<List<OrderDto>>();
        Assert.Equal(2, visitOrders.Count);

        // Printed report has the validated values and flags
        var html = await (await doctor.GetAsync($"/api/print/lab-report/{lab.Id}")).Content.ReadAsStringAsync();
        Assert.Contains("Haemoglobin", html);
        Assert.Contains("6.5", html);
        Assert.Contains("CRITICAL", html);
    }

    [Fact]
    public async Task Walk_in_bill_creates_orders_radiology_report_and_cancel_rules()
    {
        var svc = await ServiceIds();
        var p = await Register(Gender.Female, 30);
        var cashier = await _app.LoginAsync("cashier");

        // Walk-in: billing urine routine + USG creates the orders automatically
        var bill = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, BillType = BillType.OP, Finalize = true,
            Items = { new BillItemInput { ServiceItemId = svc["URINE"] }, new BillItemInput { ServiceItemId = svc["USG-AB"] } },
            Payments = { new PaymentInput { Mode = PaymentMode.Cash, Amount = 1350 } }
        }).Ok<BillDto>();
        var front = await _app.LoginAsync("reception");
        var orders = await front.GetAsync($"/api/orders?patientId={p.Id}").Ok<List<OrderDto>>();
        Assert.Equal(2, orders.Count);
        Assert.All(orders.SelectMany(o => o.Items), i => { Assert.Equal(OrderItemStatus.Billed, i.Status); Assert.Equal(bill.Id, i.BillId); });

        // Radiology: done -> draft report -> only a doctor can finalize
        var usg = orders.Single(o => o.Type == InvestigationType.Radiology).Items.Single();
        var rad = await _app.LoginAsync("radiology");
        Assert.Contains("Mark the scan", await rad.Put($"/api/radiology/items/{usg.Id}/report",
            new SaveRadiologyReportRequest { Findings = "x" }).Fails());
        Assert.Equal(OrderItemStatus.Performed, (await rad.Post($"/api/radiology/items/{usg.Id}/performed", new { }).Ok<OrderItemDto>()).Status);
        var templates = await rad.GetAsync($"/api/radiology/templates?serviceItemId={svc["USG-AB"]}").Ok<List<RadiologyTemplateDto>>();
        var t = Assert.Single(templates);
        var draft = await rad.Put($"/api/radiology/items/{usg.Id}/report", new SaveRadiologyReportRequest
        {
            Technique = t.Technique, Findings = t.Findings, Impression = t.Impression
        }).Ok<RadiologyReportDto>();
        Assert.Equal(OrderItemStatus.ResultEntered, draft.Item.Status);
        Assert.Contains("Only a doctor", await rad.Put($"/api/radiology/items/{usg.Id}/report", new SaveRadiologyReportRequest
        {
            Findings = t.Findings, Impression = t.Impression, Finalize = true
        }).Fails());
        var doctor = await _app.LoginAsync("dr.anil");
        var final = await doctor.Put($"/api/radiology/items/{usg.Id}/report", new SaveRadiologyReportRequest
        {
            Technique = t.Technique, Findings = t.Findings, Impression = "Normal study.", Finalize = true
        }).Ok<RadiologyReportDto>();
        Assert.Equal(OrderItemStatus.Validated, final.Item.Status);
        var radHtml = await (await doctor.GetAsync($"/api/print/radiology-report/{usg.Id}")).Content.ReadAsStringAsync();
        Assert.Contains("Normal study.", radHtml);

        // Urine: option results, abnormal flag
        var urine = orders.Single(o => o.Type == InvestigationType.Laboratory);
        var lab = await _app.LoginAsync("lab");
        await lab.Post($"/api/lab/orders/{urine.Id}/collect", new CollectSampleRequest()).Ok<OrderDto>();
        var sheet = await lab.GetAsync($"/api/lab/items/{urine.Items[0].Id}/results").Ok<LabItemResultsDto>();
        var protein = sheet.Results.Single(r => r.Name == "Protein (Albumin)");
        Assert.Contains("not a valid choice", await lab.Put($"/api/lab/items/{urine.Items[0].Id}/results", new SaveLabResultsRequest
        {
            Results = { new LabResultInput { ParameterId = protein.ParameterId, Value = "lots" } }
        }).Fails());
        var saved = await lab.Put($"/api/lab/items/{urine.Items[0].Id}/results", new SaveLabResultsRequest
        {
            Results = { new LabResultInput { ParameterId = protein.ParameterId, Value = "2+" } }
        }).Ok<LabItemResultsDto>();
        Assert.Equal(ResultFlag.Abnormal, saved.Results.Single(r => r.Name == "Protein (Albumin)").Flag);

        // A bill whose tests have started cannot be cancelled (refund first, then still blocked)
        var manager = await _app.LoginAsync("manager");
        await manager.Post($"/api/bills/{bill.Id}/refund", new RefundRequest { Amount = 1350, Mode = PaymentMode.Cash, Reason = "test" }).Ok<BillDto>();
        Assert.Contains("already started", await manager.Post($"/api/bills/{bill.Id}/cancel", new ReasonRequest { Reason = "Patient left" }).Fails());

        // An unstarted walk-in test is cancelled with its bill
        var bill2 = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, BillType = BillType.OP, Finalize = true, Items = { new BillItemInput { ServiceItemId = svc["LIPID"] } }
        }).Ok<BillDto>();
        await manager.Post($"/api/bills/{bill2.Id}/cancel", new ReasonRequest { Reason = "Wrong test" }).Ok<BillDto>();
        var all = await front.GetAsync($"/api/orders?patientId={p.Id}").Ok<List<OrderDto>>();
        Assert.Equal(OrderItemStatus.Cancelled, all.SelectMany(o => o.Items).Single(i => i.TestCode == "LIPID").Status);
    }

    [Fact]
    public async Task Cancelled_bill_returns_doctor_order_to_billing_and_unbilled_tests_can_be_withdrawn()
    {
        var svc = await ServiceIds();
        var p = await Register(Gender.Female, 8);
        var doctor = await _app.LoginAsync("dr.anil");
        var order = (await doctor.Post("/api/orders", new CreateOrderRequest
        {
            PatientId = p.Id, ServiceItemIds = { svc["CBC"], svc["TFT"] }, Priority = OrderPriority.Urgent
        }).Ok<List<OrderDto>>()).Single();

        var cashier = await _app.LoginAsync("cashier");
        var cbc = order.Items.Single(i => i.TestCode == "CBC");
        var bill = await cashier.Post("/api/orders/bill", new BillOrdersRequest { OrderItemIds = { cbc.Id } }).Ok<BillDto>();
        var manager = await _app.LoginAsync("manager");
        await manager.Post($"/api/bills/{bill.Id}/cancel", new ReasonRequest { Reason = "Billed to wrong category" }).Ok<BillDto>();
        var pending = await cashier.GetAsync($"/api/orders/pending-billing?patientId={p.Id}").Ok<List<OrderItemDto>>();
        Assert.Equal(2, pending.Count);   // CBC is back, TFT never billed

        // Child (8 years): the paediatric haemoglobin range applies
        await cashier.Post("/api/orders/bill", new BillOrdersRequest { OrderItemIds = { cbc.Id } }).Ok<BillDto>();
        var lab = await _app.LoginAsync("lab");
        await lab.Post($"/api/lab/orders/{order.Id}/collect", new CollectSampleRequest { OrderItemIds = { cbc.Id } }).Ok<OrderDto>();
        var sheet = await lab.GetAsync($"/api/lab/items/{cbc.Id}/results").Ok<LabItemResultsDto>();
        Assert.Equal("11 - 14", sheet.Results.Single(r => r.Name == "Haemoglobin").ReferenceText);
        Assert.Equal("3.8 - 4.8", sheet.Results.Single(r => r.Name == "RBC Count").ReferenceText);

        // Sample rejected -> back to collection, with the reason kept
        var rejected = await lab.Post($"/api/lab/items/{cbc.Id}/reject", new ReasonRequest { Reason = "Clotted sample" }).Ok<OrderItemDto>();
        Assert.Equal(OrderItemStatus.Billed, rejected.Status);
        Assert.Equal("Clotted sample", rejected.RejectionReason);

        // Doctor withdraws the unbilled TFT; a billed test cannot be withdrawn this way
        var tft = order.Items.Single(i => i.TestCode == "TFT");
        await doctor.Post($"/api/orders/items/{tft.Id}/cancel", new ReasonRequest()).Fails();
        Assert.Equal(OrderItemStatus.Cancelled,
            (await doctor.Post($"/api/orders/items/{tft.Id}/cancel", new ReasonRequest { Reason = "Not needed" }).Ok<OrderItemDto>()).Status);
        Assert.Contains("not billed yet", await doctor.Post($"/api/orders/items/{cbc.Id}/cancel", new ReasonRequest { Reason = "x" }).Fails());
    }

    [Fact]
    public async Task Lab_test_master_is_edited_by_admin_only()
    {
        var svc = await ServiceIds();
        var lab = await _app.LoginAsync("lab");
        var test = await lab.GetAsync($"/api/lab/tests/{svc["FBS"]}").Ok<LabTestDto>();
        Assert.Equal("Plasma (Fluoride)", test.SampleType);
        await lab.Put($"/api/lab/tests/{svc["FBS"]}", test).Fails(HttpStatusCode.Forbidden);

        var admin = await _app.LoginAsync("admin", "Admin@123");
        test.Parameters[0].Ranges[0].High = 99;
        test.Parameters.Add(new LabParameterDto { Name = "Urine Sugar (Fasting)", ResultType = LabResultType.Option, Options = "Nil,Trace,1+,2+", NormalValues = "Nil" });
        var saved = await admin.Put($"/api/lab/tests/{svc["FBS"]}", test).Ok<LabTestDto>();
        Assert.Equal(2, saved.Parameters.Count);
        Assert.Equal(99, saved.Parameters[0].Ranges[0].High);

        // Removing a parameter hides it (old results keep it)
        saved.Parameters.RemoveAt(1);
        saved.Parameters[0].Ranges[0].High = 100;
        Assert.Single((await admin.Put($"/api/lab/tests/{svc["FBS"]}", saved).Ok<LabTestDto>()).Parameters);

        test.Parameters = new() { new LabParameterDto { Name = "Bad", ResultType = LabResultType.Option } };
        Assert.Contains("choices", await admin.Put($"/api/lab/tests/{svc["FBS"]}", test).Fails());
    }

    [Fact]
    public async Task Radiology_booking_prevents_double_booking_the_same_study()
    {
        var svc = await ServiceIds();
        var cashier = await _app.LoginAsync("cashier");
        async Task<OrderItemDto> WalkInCt()
        {
            var p = await Register(Gender.Male, 55);
            await cashier.Post("/api/bills", new CreateBillRequest
            {
                PatientId = p.Id, BillType = BillType.OP, Finalize = true,
                Items = { new BillItemInput { ServiceItemId = svc["CT-BR"] } }
            }).Ok<BillDto>();
            var orders = await (await _app.LoginAsync("reception")).GetAsync($"/api/orders?patientId={p.Id}").Ok<List<OrderDto>>();
            return orders.Single().Items.Single();
        }
        var first = await WalkInCt();
        var second = await WalkInCt();
        var rad = await _app.LoginAsync("radiology");
        var local = _app.Clock.ToLocal(_app.Clock.UtcNow);
        var slot = local.Date.AddDays(3).AddHours(15).AddMinutes(30);

        var booked = await rad.Post($"/api/radiology/items/{first.Id}/schedule", new ScheduleScanRequest { ScheduledAt = slot }).Ok<OrderItemDto>();
        Assert.Equal(slot, booked.ScheduledAt);
        Assert.StartsWith("Booked", booked.StatusText);

        Assert.Contains("already booked", await rad.Post($"/api/radiology/items/{second.Id}/schedule",
            new ScheduleScanRequest { ScheduledAt = slot.AddMinutes(10) }).Fails());
        await rad.Post($"/api/radiology/items/{second.Id}/schedule", new ScheduleScanRequest { ScheduledAt = slot.AddMinutes(15) }).Ok<OrderItemDto>();
        Assert.Contains("future", await rad.Post($"/api/radiology/items/{second.Id}/schedule",
            new ScheduleScanRequest { ScheduledAt = local.AddHours(-2) }).Fails());

        // the day's worklist shows bookings for that day
        var day = await rad.GetAsync($"/api/radiology/worklist?from={slot:yyyy-MM-dd}").Ok<List<OrderItemDto>>();
        Assert.Contains(day, i => i.Id == first.Id);
        Assert.Contains(day, i => i.Id == second.Id);

        var front = await _app.LoginAsync("reception");
        await front.Post($"/api/radiology/items/{first.Id}/schedule", new ScheduleScanRequest { ScheduledAt = slot }).Fails(HttpStatusCode.Forbidden);
    }
}
