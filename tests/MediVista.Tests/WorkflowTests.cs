using System.Net;
using MediVista.Shared;

namespace MediVista.Tests;

[Collection("api")]
public class WorkflowTests
{
    private readonly TestApp _app;
    public WorkflowTests(TestApp app) => _app = app;

    private static int _phone = 100000;
    private static PatientDto NewPatient(string name = "Test", int categoryId = 1) => new()
    {
        FirstName = name, LastName = "Patient", Gender = Gender.Female, AgeYears = 40,
        Phone = "98470" + Interlocked.Increment(ref _phone), PatientCategoryId = categoryId, City = "Kochi"
    };

    private async Task<PatientDto> Register(HttpClient c, PatientDto? p = null) =>
        await c.Post("/api/patients", p ?? NewPatient()).Ok<PatientDto>();

    // ------------------------------------------------------------- auth & roles

    [Fact]
    public async Task Login_rejects_wrong_password_and_locks_after_five_failures()
    {
        var admin = await _app.LoginAsync("admin", "Admin@123");
        await admin.Post("/api/users", new SaveUserRequest
        {
            Username = "locktest", Password = "Secret123", FullName = "Lock Test", Role = Roles.Nurse
        }).Ok<UserDto>();

        var c = _app.CreateClient();
        for (int i = 0; i < 5; i++)
            await c.Post("/api/auth/login", new LoginRequest { Username = "locktest", Password = "bad" + i })
                .Fails(HttpStatusCode.Unauthorized);
        var msg = await c.Post("/api/auth/login", new LoginRequest { Username = "locktest", Password = "Secret123" }).Fails();
        Assert.Contains("locked", msg);
    }

    [Fact]
    public async Task Each_role_sees_only_its_modules()
    {
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post("/api/patients", NewPatient()).Fails(HttpStatusCode.Forbidden);
        await nurse.GetAsync("/api/users").Fails(HttpStatusCode.Forbidden);
        await nurse.GetAsync("/api/reports/collection").Fails(HttpStatusCode.Forbidden);

        var cashier = await _app.LoginAsync("cashier");
        await cashier.GetAsync("/api/reports/my-collection").Ok<CollectionReport>();
        await cashier.Post("/api/bills/1/cancel", new StatusChangeRequest { Reason = "x" }).Fails(HttpStatusCode.Forbidden);

        var anon = _app.CreateClient();
        await anon.GetAsync("/api/patients").Fails(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Weak_passwords_are_refused()
    {
        var admin = await _app.LoginAsync("admin", "Admin@123");
        var msg = await admin.Post("/api/users", new SaveUserRequest
        {
            Username = "weak1", Password = "short", FullName = "Weak", Role = Roles.Nurse
        }).Fails();
        Assert.Contains("8 characters", msg);
    }

    // ------------------------------------------------------------- patients

    [Fact]
    public async Task Registration_gives_unique_UHIDs_even_under_parallel_load()
    {
        var c = await _app.LoginAsync("reception");
        var tasks = Enumerable.Range(0, 20).Select(_ => Register(c));
        var patients = await Task.WhenAll(tasks);
        Assert.Equal(20, patients.Select(p => p.Uhid).Distinct().Count());
        Assert.All(patients, p => Assert.Matches(@"^MV\d{7}$", p.Uhid));
    }

    [Fact]
    public async Task Registration_validates_input_and_search_finds_by_phone_name_uhid()
    {
        var c = await _app.LoginAsync("reception");
        var bad = NewPatient(); bad.Phone = "123";
        Assert.Contains("mobile", await c.Post("/api/patients", bad).Fails());
        var noAge = NewPatient(); noAge.AgeYears = null;
        Assert.Contains("age", await c.Post("/api/patients", noAge).Fails());

        var p = await Register(c, NewPatient("Zainaba"));
        Assert.Equal("40 Y", p.AgeText);
        Assert.True(p.IsDobEstimated);
        foreach (var q in new[] { p.Phone, "zainab", p.Uhid })
        {
            var r = await c.GetAsync($"/api/patients?q={q}").Ok<PagedResult<PatientListItem>>();
            Assert.Contains(r.Items, x => x.Id == p.Id);
        }
        var dups = await c.GetAsync($"/api/patients/duplicates?phone={p.Phone}&firstName=Zain").Ok<List<PatientListItem>>();
        Assert.Single(dups);
    }

    // ------------------------------------------------------------- OP workflow

    [Fact]
    public async Task OP_visit_full_journey_with_fee_rules()
    {
        var front = await _app.LoginAsync("reception");
        var p = await Register(front);

        // 1. New visit: full fee, token, bill paid at counter
        var r1 = await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = p.Id, DoctorId = 1, ChiefComplaint = "Cough",
            Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 300 }
        }).Ok<OpVisitCreatedResponse>();
        Assert.Equal(VisitType.New, r1.Visit.VisitType);
        Assert.Equal(300, r1.Bill!.NetAmount);
        Assert.Equal(0, r1.Bill.Balance);
        Assert.True(r1.Visit.TokenNo >= 1);

        // 2. Same patient cannot be queued twice for the same doctor
        Assert.Contains("already in today's queue",
            await front.Post("/api/op-visits", new CreateOpVisitRequest { PatientId = p.Id, DoctorId = 1 }).Fails());

        // 3. Nurse records vitals, BMI is worked out
        var nurse = await _app.LoginAsync("nurse");
        var v = await nurse.Put($"/api/op-visits/{r1.Visit.Id}/vitals", new VitalsDto
        {
            TemperatureF = 100.4m, Pulse = 92, BpSystolic = 130, BpDiastolic = 85, SpO2 = 97, WeightKg = 70, HeightCm = 170
        }).Ok<OpVisitDto>();
        Assert.Equal(VisitStatus.VitalsDone, v.Status);
        Assert.Equal(24.2m, v.Vitals!.Bmi);
        await nurse.Put($"/api/op-visits/{r1.Visit.Id}/vitals", new VitalsDto { SpO2 = 140 }).Fails();

        // 4. Doctor (linked to D001) sees the patient and completes the consultation
        var doctor = await _app.LoginAsync("dr.anil");
        var queue = await doctor.GetAsync("/api/op-visits").Ok<List<OpVisitDto>>();
        Assert.Contains(queue, x => x.Id == r1.Visit.Id);
        Assert.All(queue, x => Assert.Equal(1, x.DoctorId));
        var done = await doctor.Put($"/api/op-visits/{r1.Visit.Id}/consultation", new ConsultationRequest
        {
            Diagnosis = "Acute bronchitis", Advice = "Tab. Paracetamol 650 mg 1-1-1 x 3 days", Complete = true
        }).Ok<OpVisitDto>();
        Assert.Equal(VisitStatus.Completed, done.Status);

        // Another doctor cannot write in this patient's sheet
        var other = await _app.LoginAsync("dr.fathima");
        await other.Put($"/api/op-visits/{r1.Visit.Id}/consultation", new ConsultationRequest { Diagnosis = "x" }).Fails();

        // 5. Revisit after 3 days -> free follow-up
        _app.Clock.Offset = TimeSpan.FromDays(3);
        try
        {
            var r2 = await front.Post("/api/op-visits", new CreateOpVisitRequest { PatientId = p.Id, DoctorId = 1 }).Ok<OpVisitCreatedResponse>();
            Assert.Equal(VisitType.FreeFollowUp, r2.Visit.VisitType);
            Assert.Equal(0, r2.Bill!.NetAmount);
            await doctor.Put($"/api/op-visits/{r2.Visit.Id}/consultation", new ConsultationRequest { Complete = true }).Ok<OpVisitDto>();

            // 6. After 20 days -> paid follow-up; after 45 days -> new consultation
            _app.Clock.Offset = TimeSpan.FromDays(20);
            var pv = await front.GetAsync($"/api/op-visits/preview?patientId={p.Id}&doctorId=1").Ok<VisitTypePreview>();
            Assert.Equal(VisitType.FollowUp, pv.VisitType);
            Assert.Equal(150, pv.Fee);
            _app.Clock.Offset = TimeSpan.FromDays(45);
            pv = await front.GetAsync($"/api/op-visits/preview?patientId={p.Id}&doctorId=1").Ok<VisitTypePreview>();
            Assert.Equal(VisitType.New, pv.VisitType);
        }
        finally { _app.Clock.Offset = TimeSpan.Zero; }
    }

    [Fact]
    public async Task Cancelling_a_paid_visit_needs_refund_first()
    {
        var front = await _app.LoginAsync("reception");
        var manager = await _app.LoginAsync("manager");
        var p = await Register(front);
        var r = await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = p.Id, DoctorId = 2, Payment = new PaymentInput { Mode = PaymentMode.UPI, Amount = 400, Reference = "UPI123" }
        }).Ok<OpVisitCreatedResponse>();

        Assert.Contains("Refund", await front.Post($"/api/op-visits/{r.Visit.Id}/cancel", new StatusChangeRequest { Reason = "Left" }).Fails());
        await manager.Post($"/api/bills/{r.Bill!.Id}/refund", new RefundRequest { Amount = 400, Mode = PaymentMode.Cash, Reason = "Patient left" }).Ok<BillDto>();
        var cancelled = await front.Post($"/api/op-visits/{r.Visit.Id}/cancel", new StatusChangeRequest { Reason = "Left" }).Ok<OpVisitDto>();
        Assert.Equal(VisitStatus.Cancelled, cancelled.Status);
        var bill = await manager.GetAsync($"/api/bills/{r.Bill.Id}").Ok<BillDto>();
        Assert.Equal(BillStatus.Cancelled, bill.Status);
    }

    // ------------------------------------------------------------- appointments

    [Fact]
    public async Task Appointment_slots_booking_and_check_in()
    {
        var front = await _app.LoginAsync("reception");
        var p = await Register(front);
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5)).AddDays(1);
        while (date.DayOfWeek == DayOfWeek.Sunday) date = date.AddDays(1);

        var slots = await front.GetAsync($"/api/doctors/3/slots?date={date:yyyy-MM-dd}").Ok<List<SlotDto>>();
        Assert.Equal(24, slots.Count);                       // 09:00-13:00, 10 min, max 24
        var slot = slots.First(s => s.IsAvailable);

        var a = await front.Post("/api/appointments", new CreateAppointmentRequest
        {
            PatientId = p.Id, DoctorId = 3, Date = date, SlotTime = slot.Time
        }).Ok<AppointmentDto>();
        Assert.Equal(AppointmentStatus.Booked, a.Status);

        Assert.Contains("already booked", await front.Post("/api/appointments", new CreateAppointmentRequest
        {
            PatientName = "Walk In", Phone = "9000000000", DoctorId = 3, Date = date, SlotTime = slot.Time
        }).Fails());
        Assert.Contains("not available", await front.Post("/api/appointments", new CreateAppointmentRequest
        {
            PatientName = "Late", Phone = "9000000001", DoctorId = 3, Date = date, SlotTime = new TimeOnly(22, 0)
        }).Fails());

        // Doctor on leave -> no slots
        var manager = await _app.LoginAsync("manager");
        await manager.Post("/api/doctors/3/leaves", new DoctorLeaveDto { FromDate = date.AddDays(7), ToDate = date.AddDays(7), Reason = "Conference" }).Ok<DoctorLeaveDto>();
        Assert.Empty(await front.GetAsync($"/api/doctors/3/slots?date={date.AddDays(7):yyyy-MM-dd}").Ok<List<SlotDto>>());

        // Check-in on the day turns the appointment into an OP visit
        _app.Clock.Offset = date.ToDateTime(new TimeOnly(9, 30)) - DateTime.UtcNow.AddHours(5.5);
        try
        {
            var r = await front.Post("/api/op-visits", new CreateOpVisitRequest { PatientId = p.Id, DoctorId = 3, AppointmentId = a.Id })
                .Ok<OpVisitCreatedResponse>();
            var after = await front.GetAsync($"/api/appointments/{a.Id}").Ok<AppointmentDto>();
            Assert.Equal(AppointmentStatus.CheckedIn, after.Status);
            Assert.Equal(r.Visit.Id, after.OpVisitId);
        }
        finally { _app.Clock.Offset = TimeSpan.Zero; }
    }

    // ------------------------------------------------------------- billing

    [Fact]
    public async Task Billing_applies_tariffs_category_discounts_and_tax()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var services = await cashier.GetAsync("/api/services").Ok<List<ServiceItemDto>>();
        int Id(string code) => services.Single(s => s.Code == code).Id;

        // Senior citizen (cat 2, 10% default discount); CARD has 18% GST
        var senior = await Register(front, NewPatient("Senior", 2));
        var bill = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = senior.Id,
            Items = { new BillItemInput { ServiceItemId = Id("CBC") }, new BillItemInput { ServiceItemId = Id("CARD") } }
        }).Ok<BillDto>();
        Assert.Equal(400, bill.GrossAmount);
        Assert.Equal(40, bill.DiscountAmount);               // 10% of 300 + 10% of 100
        Assert.Equal(16.20m, bill.TaxAmount);                // 18% of 90
        Assert.Equal(376.20m, bill.NetAmount);
        Assert.Equal(BillStatus.Finalized, bill.Status);

        // Corporate (cat 4) gets the lab tariff: CBC 300 -> 255
        var corp = await Register(front, NewPatient("Corp", 4));
        var cb = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = corp.Id, Items = { new BillItemInput { ServiceItemId = Id("CBC"), Quantity = 2 } }
        }).Ok<BillDto>();
        Assert.Equal(510, cb.NetAmount);

        // Hospitality items do not allow discount
        Assert.Contains("not allowed", await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = corp.Id, DiscountReason = "x",
            Items = { new BillItemInput { ServiceItemId = Id("GR-VIP"), DiscountPercent = 10 } }
        }).Fails());
    }

    [Fact]
    public async Task Manual_discounts_need_reason_and_big_ones_need_manager()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var manager = await _app.LoginAsync("manager");
        var p = await Register(front);
        var req = new CreateBillRequest
        {
            PatientId = p.Id, Items = { new BillItemInput { Description = "Minor procedure", Rate = 1000, DiscountPercent = 30 } }
        };
        Assert.Contains("reason", await cashier.Post("/api/bills", req).Fails());
        req.DiscountReason = "Poor patient";
        Assert.Contains("Manager approval", await cashier.Post("/api/bills", req).Fails());
        var ok = await manager.Post("/api/bills", req).Ok<BillDto>();
        Assert.Equal(700, ok.NetAmount);

        req.Items[0].DiscountPercent = 10;
        Assert.Equal(900, (await cashier.Post("/api/bills", req).Ok<BillDto>()).NetAmount);
    }

    [Fact]
    public async Task Payments_partial_overpay_reference_refund_and_cancel_rules()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var manager = await _app.LoginAsync("manager");
        var p = await Register(front);
        var b = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, Items = { new BillItemInput { Description = "Procedure", Rate = 1000 } }
        }).Ok<BillDto>();

        b = await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Mode = PaymentMode.Cash, Amount = 600 }).Ok<BillDto>();
        Assert.Equal(400, b.Balance);
        Assert.Contains("more than the balance", await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Amount = 500 }).Fails());
        Assert.Contains("reference", await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Mode = PaymentMode.Card, Amount = 400 }).Fails());
        b = await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Mode = PaymentMode.Card, Amount = 400, Reference = "AUTH77" }).Ok<BillDto>();
        Assert.Equal(0, b.Balance);
        Assert.Equal(2, b.Payments.Count);

        Assert.Contains("Refund the amount", await manager.Post($"/api/bills/{b.Id}/cancel", new StatusChangeRequest { Reason = "Wrong patient" }).Fails());
        Assert.Contains("can be refunded", await manager.Post($"/api/bills/{b.Id}/refund", new RefundRequest { Amount = 1500, Reason = "x" }).Fails());
        await manager.Post($"/api/bills/{b.Id}/refund", new RefundRequest { Amount = 1000, Reason = "Wrong patient" }).Ok<BillDto>();
        b = await manager.Post($"/api/bills/{b.Id}/cancel", new StatusChangeRequest { Reason = "Wrong patient" }).Ok<BillDto>();
        Assert.Equal(BillStatus.Cancelled, b.Status);
        Assert.Contains("finalized", await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Amount = 1 }).Fails());
    }

    [Fact]
    public async Task Draft_bills_can_be_edited_then_finalized()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var p = await Register(front);
        var draft = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, Finalize = false, Items = { new BillItemInput { Description = "A", Rate = 100 } }
        }).Ok<BillDto>();
        Assert.Equal(BillStatus.Draft, draft.Status);
        await cashier.Post($"/api/bills/{draft.Id}/payments", new PaymentInput { Amount = 10 }).Fails();
        var edited = await cashier.Put($"/api/bills/{draft.Id}", new CreateBillRequest
        {
            PatientId = p.Id, Finalize = true,
            Items = { new BillItemInput { Description = "A", Rate = 100 }, new BillItemInput { Description = "B", Rate = 50, Quantity = 3 } }
        }).Ok<BillDto>();
        Assert.Equal(250, edited.NetAmount);
        Assert.Equal(BillStatus.Finalized, edited.Status);
        await cashier.Put($"/api/bills/{draft.Id}", new CreateBillRequest { PatientId = p.Id, Items = { new BillItemInput { Description = "C", Rate = 1 } } }).Fails();
    }

    [Fact]
    public async Task Advance_deposit_pays_bills_and_balance_is_tracked()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var manager = await _app.LoginAsync("manager");
        var p = await Register(front);
        await cashier.Post("/api/advances", new AdvanceDepositRequest { PatientId = p.Id, Amount = 5000, Mode = PaymentMode.Cash }).Ok<PaymentDto>();
        var b = await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, Items = { new BillItemInput { Description = "MRI", Rate = 6500 } },
            Payments = { new PaymentInput { Mode = PaymentMode.Advance, Amount = 5000 } }
        }).Ok<BillDto>();
        Assert.Equal(1500, b.Balance);
        Assert.Contains("Advance balance", await cashier.Post($"/api/bills/{b.Id}/payments", new PaymentInput { Mode = PaymentMode.Advance, Amount = 100 }).Fails());

        var acc = await cashier.GetAsync($"/api/patients/{p.Id}/account").Ok<PatientAccountDto>();
        Assert.Equal(0, acc.AdvanceBalance);
        Assert.Equal(1500, acc.OutstandingDue);

        await cashier.Post("/api/advances", new AdvanceDepositRequest { PatientId = p.Id, Amount = 300, Mode = PaymentMode.Cash }).Ok<PaymentDto>();
        await manager.Post($"/api/advances/{p.Id}/refund", new RefundRequest { Amount = 300, Mode = PaymentMode.Cash, Reason = "Not needed" }).Ok<PaymentDto>();
        Assert.Equal(0, (await cashier.GetAsync($"/api/patients/{p.Id}/account").Ok<PatientAccountDto>()).AdvanceBalance);
    }

    // ------------------------------------------------------------- reports & printing

    [Fact]
    public async Task Collection_report_does_not_double_count_advance_use()
    {
        var front = await _app.LoginAsync("reception");
        var cashier = await _app.LoginAsync("cashier");
        var accounts = await _app.LoginAsync("accounts");
        var before = await accounts.GetAsync("/api/reports/collection").Ok<CollectionReport>();

        var p = await Register(front);
        await cashier.Post("/api/advances", new AdvanceDepositRequest { PatientId = p.Id, Amount = 1000, Mode = PaymentMode.Cash }).Ok<PaymentDto>();
        await cashier.Post("/api/bills", new CreateBillRequest
        {
            PatientId = p.Id, Items = { new BillItemInput { Description = "X", Rate = 1500 } },
            Payments = { new PaymentInput { Mode = PaymentMode.Advance, Amount = 1000 }, new PaymentInput { Mode = PaymentMode.UPI, Amount = 500, Reference = "U1" } }
        }).Ok<BillDto>();

        var after = await accounts.GetAsync("/api/reports/collection").Ok<CollectionReport>();
        Assert.Equal(1500, after.NetCollection - before.NetCollection);   // 1000 cash advance + 500 UPI
        var census = await accounts.GetAsync("/api/reports/op-census").Ok<List<OpCensusRow>>();
        Assert.NotNull(census);
        var rev = await accounts.GetAsync("/api/reports/revenue?groupBy=doctor").Ok<List<RevenueRow>>();
        Assert.NotEmpty(rev);
        var dash = await front.GetAsync("/api/reports/dashboard").Ok<DashboardDto>();
        Assert.True(dash.NewRegistrations > 0);
    }

    [Fact]
    public async Task Printouts_render_for_token_bill_and_receipt()
    {
        var front = await _app.LoginAsync("reception");
        var p = await Register(front, NewPatient("Print<script>"));
        var r = await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = p.Id, DoctorId = 5, Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 700 }
        }).Ok<OpVisitCreatedResponse>();

        var token = await (await front.GetAsync($"/api/print/token/{r.Visit.Id}")).Content.ReadAsStringAsync();
        Assert.Contains(r.Visit.Uhid, token);
        Assert.DoesNotContain("<script>", token);                  // names are HTML-escaped
        var bill = await (await front.GetAsync($"/api/print/bill/{r.Bill!.Id}")).Content.ReadAsStringAsync();
        Assert.Contains("Rupees Seven Hundred Only", bill);
        var receipt = await (await front.GetAsync($"/api/print/receipt/{r.Bill.Payments[0].Id}")).Content.ReadAsStringAsync();
        Assert.Contains("PAYMENT RECEIPT", receipt);
        var sheet = await (await front.GetAsync($"/api/print/prescription/{r.Visit.Id}")).Content.ReadAsStringAsync();
        Assert.Contains("Reg. No", sheet);
    }
}

public class AmountInWordsTests
{
    [Theory]
    [InlineData(0, "Rupees Zero Only")]
    [InlineData(376.20, "Rupees Three Hundred Seventy Six and Twenty Paise Only")]
    [InlineData(150000, "Rupees One Lakh Fifty Thousand Only")]
    [InlineData(12345678, "Rupees One Crore Twenty Three Lakh Forty Five Thousand Six Hundred Seventy Eight Only")]
    public void Indian_number_words(decimal amount, string expected) =>
        Assert.Equal(expected, MediVista.Api.Infrastructure.AmountInWords.Rupees(amount));
}
