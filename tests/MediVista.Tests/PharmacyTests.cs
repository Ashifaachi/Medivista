using System.Net;
using MediVista.Core.Services;
using MediVista.Shared;

namespace MediVista.Tests;

[Collection("api")]
public class PharmacyTests
{
    private readonly TestApp _app;
    public PharmacyTests(TestApp app) => _app = app;

    private static int _n = 700000;
    private static int Next() => Interlocked.Increment(ref _n);

    private DateOnly Today => _app.Clock.Today;

    private async Task<Dictionary<string, StoreDto>> Stores(HttpClient c) =>
        (await c.GetAsync("/api/stores").Ok<List<StoreDto>>()).ToDictionary(s => s.Code);

    private async Task<DrugDto> NewDrug(DrugSchedule schedule = DrugSchedule.None, bool consumable = false, decimal reorder = 0)
    {
        var admin = await _app.LoginAsync("admin", "Admin@123");
        return await admin.Post("/api/drugs", new DrugDto
        {
            Name = $"Testmed {Next()}", GenericName = "Testamol", Form = consumable ? "Consumable" : "Tablet", Strength = "10 mg",
            Schedule = schedule, GstPercent = 12, Unit = consumable ? "Piece" : "Tablet", IsConsumable = consumable, ReorderLevel = reorder
        }).Ok<DrugDto>();
    }

    private async Task<PatientDto> NewPatient()
    {
        var front = await _app.LoginAsync("reception");
        return await front.Post("/api/patients", new PatientDto
        {
            FirstName = "Pharma", LastName = "Patient", Gender = Gender.Male, AgeYears = 50,
            Phone = "94470" + Next(), PatientCategoryId = 1, City = "Kozhikode"
        }).Ok<PatientDto>();
    }

    private async Task<GrnDto> Receive(int storeId, params GrnItemInput[] items)
    {
        var mgr = await _app.LoginAsync("manager");
        return await mgr.Post("/api/grns", new CreateGrnRequest
        {
            VendorId = 1, StoreId = storeId, InvoiceNo = "INV" + Next(), InvoiceDate = Today, Items = items.ToList()
        }).Ok<GrnDto>();
    }

    private GrnItemInput Line(int drugId, string batch, int months, decimal qty, decimal rate = 10, decimal mrp = 15) => new()
    {
        DrugId = drugId, BatchNo = batch, ExpiryDate = Today.AddMonths(months), Quantity = qty, PurchaseRate = rate, Mrp = mrp
    };

    [Fact]
    public async Task Purchase_order_approval_and_goods_receipt_rules()
    {
        var drug = await NewDrug();
        var store = await _app.LoginAsync("store");
        var stores = await Stores(store);
        var po = await store.Post("/api/purchase-orders", new SavePurchaseOrderRequest
        {
            VendorId = 1, StoreId = stores["PHARM"].Id,
            Items = { new PurchaseOrderItemDto { DrugId = drug.Id, Quantity = 100, Rate = 10 } }
        }).Ok<PurchaseOrderDto>();
        Assert.Equal(PurchaseOrderStatus.Draft, po.Status);
        Assert.Equal(1120m, po.TotalAmount);   // 100 × 10 + 12 % GST

        // goods cannot come in on an unapproved order; the store keeper cannot approve
        var grn = new CreateGrnRequest
        {
            VendorId = 1, StoreId = stores["PHARM"].Id, PurchaseOrderId = po.Id, InvoiceNo = "MPD/" + Next(), InvoiceDate = Today,
            Items = { Line(drug.Id, "a1", 24, 60) }
        };
        Assert.Contains("approved", await store.Post("/api/grns", grn).Fails());
        await store.Post($"/api/purchase-orders/{po.Id}/approve", new { }).Fails(HttpStatusCode.Forbidden);
        var mgr = await _app.LoginAsync("manager");
        po = await mgr.Post($"/api/purchase-orders/{po.Id}/approve", new { }).Ok<PurchaseOrderDto>();
        Assert.Contains("PURCHASE ORDER", await (await mgr.GetAsync($"/api/print/purchase-order/{po.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync());
        Assert.Equal("manager", po.ApprovedBy);

        // checks on each line
        grn.Items = new() { Line(drug.Id, "a1", -1, 10) };
        Assert.Contains("expired", await store.Post("/api/grns", grn).Fails());
        grn.Items = new() { Line(drug.Id, "a1", 2, 10) };
        Assert.Contains("short-expiry", await store.Post("/api/grns", grn).Fails());
        grn.Items = new() { Line(drug.Id, "a1", 24, 10, rate: 10, mrp: 11) };
        Assert.Contains("less than its cost", await store.Post("/api/grns", grn).Fails());
        grn.Items = new() { Line(drug.Id, "a1", 24, 150) };
        Assert.Contains("pending", await store.Post("/api/grns", grn).Fails());

        // part received
        grn.Items = new() { Line(drug.Id, "a1", 24, 60) };
        grn.Items[0].FreeQuantity = 6;
        var g1 = await store.Post("/api/grns", grn).Ok<GrnDto>();
        Assert.Equal("A1", g1.Items[0].BatchNo);
        Assert.Equal(600m, g1.TaxableAmount);
        Assert.Equal(72m, g1.GstAmount);
        Assert.Equal(StockLedgerMonthEnd(Today.AddMonths(24)), g1.Items[0].ExpiryDate);
        Assert.Contains("already entered", await store.Post("/api/grns", grn).Fails());
        po = await store.GetAsync($"/api/purchase-orders/{po.Id}").Ok<PurchaseOrderDto>();
        Assert.Equal(PurchaseOrderStatus.PartlyReceived, po.Status);
        Assert.Equal(40m, po.Items[0].PendingQuantity);

        // same batch number must keep its MRP; the rest arrives (short expiry accepted by the manager)
        grn.InvoiceNo = "MPD/" + Next();
        grn.Items = new() { Line(drug.Id, "A1", 24, 40, mrp: 16) };
        Assert.Contains("two MRPs", await store.Post("/api/grns", grn).Fails());
        grn.Items = new() { Line(drug.Id, "A1", 24, 30), Line(drug.Id, "S9", 2, 10) };
        await mgr.Post("/api/grns", grn).Ok<GrnDto>();
        po = await store.GetAsync($"/api/purchase-orders/{po.Id}").Ok<PurchaseOrderDto>();
        Assert.Equal(PurchaseOrderStatus.Received, po.Status);

        var stock = await store.GetAsync($"/api/stock?storeId={stores["PHARM"].Id}&q={drug.Name}").Ok<List<StockSummaryDto>>();
        Assert.Equal(106m, stock.Single().Quantity);   // 60 + 6 free + 30 + 10
        Assert.Equal(2, stock.Single().Batches);
        var expiring = await store.GetAsync($"/api/stock/expiry?days=90&storeId={stores["PHARM"].Id}").Ok<List<StockBatchDto>>();
        Assert.Contains(expiring, b => b.DrugId == drug.Id && b.BatchNo == "S9");
        var ledger = await store.GetAsync($"/api/stock/movements?drugId={drug.Id}").Ok<List<StockMovementDto>>();
        Assert.Equal(3, ledger.Count);
        Assert.All(ledger, m => Assert.Equal(StockMovementType.Receipt, m.Type));
    }

    [Fact]
    public async Task Sale_warns_about_patient_allergy_until_confirmed()
    {
        var drug = await NewDrug();   // generic "Testamol"
        var ph = await _app.LoginAsync("pharmacist");
        var pharm = (await Stores(ph))["PHARM"].Id;
        await Receive(pharm, Line(drug.Id, "ALG" + Next(), 24, 20));
        var patient = await NewPatient();
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post($"/api/patients/{patient.Id}/allergies", new AllergyDto
        {
            Type = AllergyType.Drug, Allergen = "Testamol", Reaction = "Swelling", Severity = AllergySeverity.Severe
        }).Ok<AllergyDto>();

        var sale = new PharmacySaleRequest
        {
            PatientId = patient.Id, StoreId = pharm,
            Items = { new PharmacySaleItemInput { DrugId = drug.Id, Quantity = 2 } }
        };
        Assert.Contains("ALLERGY WARNING", await ph.Post("/api/pharmacy/sales", sale).Fails());
        sale.AllergyOverride = true;
        var bill = await ph.Post("/api/pharmacy/sales", sale).Ok<BillDto>();
        Assert.Equal(30m, bill.NetAmount);
    }

    [Fact]
    public async Task Pharmacy_reports_sales_gst_purchases_and_stock_value()
    {
        var drug = await NewDrug();   // GST 12 %
        var ph = await _app.LoginAsync("pharmacist");
        var acct = await _app.LoginAsync("accounts");
        var pharm = (await Stores(ph))["PHARM"].Id;
        var day = $"from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        PharmacySalesReport Sales() => acct.GetAsync($"/api/pharmacy-reports/sales?{day}&storeId={pharm}").Ok<PharmacySalesReport>().Result;
        PurchaseRegister Purchases() => acct.GetAsync($"/api/pharmacy-reports/purchases?{day}").Ok<PurchaseRegister>().Result;
        var sales0 = Sales();
        var purchases0 = Purchases();

        var grn = await Receive(pharm, Line(drug.Id, "RPT" + Next(), 24, 20, rate: 10, mrp: 15));
        var bill = await ph.Post("/api/pharmacy/sales", new PharmacySaleRequest
        {
            PatientId = (await NewPatient()).Id, StoreId = pharm,
            Items = { new PharmacySaleItemInput { DrugId = drug.Id, Quantity = 10 } }
        }).Ok<BillDto>();
        await ph.Post($"/api/pharmacy/sales/{bill.Id}/return", new PharmacyReturnRequest
        {
            Reason = "Doctor changed the medicine", Items = { new PharmacyReturnLine { BillItemId = bill.Items[0].Id, Quantity = 4 } }
        }).Ok<BillDto>();

        var sales = Sales();
        Assert.Equal(1, sales.Bills - sales0.Bills);
        Assert.Equal(150m, sales.Sales - sales0.Sales);
        Assert.Equal(60m, sales.Returns - sales0.Returns);
        var g12 = sales.ByGst.Single(r => r.GstPercent == 12);
        var g12before = sales0.ByGst.SingleOrDefault(r => r.GstPercent == 12) ?? new GstRateRow();
        Assert.Equal(16.07m, g12.SalesTax - g12before.SalesTax);     // 150 × 12/112
        Assert.Equal(6.43m, g12.ReturnTax - g12before.ReturnTax);    // 60 × 12/112
        var line = sales.ByDrug.Single(r => r.DrugName.StartsWith(drug.Name));
        Assert.Equal(10m, line.QuantitySold);
        Assert.Equal(4m, line.QuantityReturned);
        Assert.Equal(90m, line.Amount);

        var purchases = Purchases();
        Assert.Equal(1, purchases.Rows.Count - purchases0.Rows.Count);
        var row = purchases.Rows.Single(r => r.GrnNo == grn.GrnNo);
        Assert.Equal(200m, row.Taxable);
        Assert.Equal(24m, row.Gst);

        var stock = await acct.GetAsync($"/api/pharmacy-reports/stock-value?storeId={pharm}").Ok<List<StockValuationRow>>();
        var value = stock.Single(r => r.DrugName == drug.Name);
        Assert.Equal(14m, value.Quantity);   // 20 received − 10 sold + 4 returned
        Assert.Equal(140m, value.CostValue);
        Assert.Equal(210m, value.MrpValue);

        // store documents print
        var store = await _app.LoginAsync("store");
        var grnHtml = await (await store.GetAsync($"/api/print/grn/{grn.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        Assert.Contains("GOODS RECEIPT NOTE", grnHtml);
        Assert.Contains(grn.InvoiceNo, grnHtml);
        await acct.GetAsync($"/api/print/grn/{grn.Id}").Fails(HttpStatusCode.Forbidden);

        var dash = await acct.GetAsync("/api/reports/dashboard").Ok<DashboardDto>();
        Assert.True(dash.PharmacyBillsToday >= 1);
        Assert.True(dash.PharmacySalesToday >= 90m);

        var cashier = await _app.LoginAsync("cashier");
        await cashier.GetAsync($"/api/pharmacy-reports/sales?{day}").Fails(HttpStatusCode.Forbidden);
        await acct.GetAsync($"/api/pharmacy-reports/sales?from={Today:yyyy-MM-dd}&to={Today.AddDays(-1):yyyy-MM-dd}").Fails();
    }

    [Fact]
    public async Task Stock_goes_back_to_the_vendor_on_a_debit_note()
    {
        var drug = await NewDrug();
        var store = await _app.LoginAsync("store");
        var central = (await Stores(store))["CSTORE"].Id;
        await Receive(central, Line(drug.Id, "PRT" + Next(), 4, 20, rate: 10, mrp: 15));
        var batch = (await store.GetAsync($"/api/stock/batches?storeId={central}&drugId={drug.Id}").Ok<List<StockBatchDto>>()).Single();
        Assert.Equal(1, batch.VendorId);

        var req = new PurchaseReturnRequest
        {
            VendorId = 2, StoreId = central, Reason = "Short expiry, vendor agreed to take back",
            Items = { new PurchaseReturnLineInput { DrugBatchId = batch.Id, Quantity = 5 } }
        };
        Assert.Contains("another vendor", await store.Post("/api/purchase-returns", req).Fails());
        req.VendorId = 1;
        req.Items[0].Quantity = 25;
        Assert.Contains("Only 20", await store.Post("/api/purchase-returns", req).Fails());
        req.Items[0].Quantity = 5;
        var nurse = await _app.LoginAsync("nurse");
        await nurse.Post("/api/purchase-returns", req).Fails(HttpStatusCode.Forbidden);

        var ret = await store.Post("/api/purchase-returns", req).Ok<PurchaseReturnDto>();
        Assert.StartsWith("PRT", ret.ReturnNo);
        Assert.Equal(50m, ret.TaxableAmount);
        Assert.Equal(6m, ret.GstAmount);
        Assert.Equal(56m, ret.TotalAmount);
        var after = (await store.GetAsync($"/api/stock/batches?storeId={central}&drugId={drug.Id}").Ok<List<StockBatchDto>>()).Single();
        Assert.Equal(15m, after.Quantity);
        var moves = await store.GetAsync($"/api/stock/movements?batchId={batch.Id}").Ok<List<StockMovementDto>>();
        Assert.Contains(moves, m => m.Type == StockMovementType.PurchaseReturn && m.Quantity == -5);

        var mgr = await _app.LoginAsync("manager");
        var register = await mgr.GetAsync($"/api/pharmacy-reports/purchases?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}").Ok<PurchaseRegister>();
        Assert.Contains(register.Returns, r => r.GrnNo == ret.ReturnNo && r.Total == 56m);
        Assert.Contains("DEBIT NOTE", await (await store.GetAsync($"/api/print/purchase-return/{ret.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync());
    }

    private static DateOnly StockLedgerMonthEnd(DateOnly d) => StockLedger.MonthEnd(d);

    [Fact]
    public async Task Sale_picks_earliest_expiry_checks_schedule_and_takes_returns()
    {
        var drug = await NewDrug(DrugSchedule.H);
        var ph = await _app.LoginAsync("pharmacist");
        var pharm = (await Stores(ph))["PHARM"].Id;
        await Receive(pharm, Line(drug.Id, "LATE", 30, 50, mrp: 20), Line(drug.Id, "EARLY", 12, 8, mrp: 18));
        var patient = await NewPatient();

        var sale = new PharmacySaleRequest
        {
            PatientId = patient.Id, StoreId = pharm,
            Items = { new PharmacySaleItemInput { DrugId = drug.Id, Quantity = 10 } }
        };
        Assert.Contains("Schedule H", await ph.Post("/api/pharmacy/sales", sale).Fails());
        sale.PrescriberName = "Dr. Outside Clinic";
        sale.Payments = new() { new PaymentInput { Mode = PaymentMode.Cash, Amount = 184 } };
        var cashier = await _app.LoginAsync("cashier");
        await cashier.Post("/api/pharmacy/sales", sale).Fails(HttpStatusCode.Forbidden);

        var bill = await ph.Post("/api/pharmacy/sales", sale).Ok<BillDto>();
        Assert.Equal(BillType.Pharmacy, bill.BillType);
        Assert.StartsWith("PHB", bill.BillNo);
        Assert.Equal(2, bill.Items.Count);   // 8 from EARLY (expires first) + 2 from LATE
        Assert.Equal("EARLY", bill.Items[0].BatchNo);
        Assert.Equal(8m, bill.Items[0].Quantity);
        Assert.Equal(2m, bill.Items[1].Quantity);
        Assert.Equal(184m, bill.NetAmount);   // 8 × 18 + 2 × 20, GST inside the MRP
        Assert.Equal(19.72m, bill.TaxAmount); // 144 × 12/112 + 40 × 12/112 = 15.43 + 4.29
        Assert.Equal(0m, bill.Balance);

        // more than in stock
        sale.Items[0].Quantity = 100;
        sale.Payments = new();
        Assert.Contains("Only 48", await ph.Post("/api/pharmacy/sales", sale).Fails());

        // return 3 of the EARLY batch: stock back, money back
        var ret = new PharmacyReturnRequest
        {
            Reason = "Course changed", Items = { new PharmacyReturnLine { BillItemId = bill.Items[0].Id, Quantity = 3 } }
        };
        var after = await ph.Post($"/api/pharmacy/sales/{bill.Id}/return", ret).Ok<BillDto>();
        Assert.Equal(54m, after.ReturnedAmount);
        Assert.Equal(54m, after.RefundedAmount);
        Assert.Equal(0m, after.Balance);
        Assert.Equal(3m, after.Items[0].ReturnedQuantity);
        ret.Items[0].Quantity = 6;
        Assert.Contains("Only 5", await ph.Post($"/api/pharmacy/sales/{bill.Id}/return", ret).Fails());
        var batches = await ph.GetAsync($"/api/stock/batches?storeId={pharm}&drugId={drug.Id}").Ok<List<StockBatchDto>>();
        Assert.Equal(3m, batches.Single(b => b.BatchNo == "EARLY").Quantity);
        Assert.Equal(48m, batches.Single(b => b.BatchNo == "LATE").Quantity);
    }

    [Fact]
    public async Task Sale_against_op_prescription_suggests_quantity_and_needs_no_prescriber()
    {
        var drug = await NewDrug(DrugSchedule.H1);
        var ph = await _app.LoginAsync("pharmacist");
        var pharm = (await Stores(ph))["PHARM"].Id;
        await Receive(pharm, Line(drug.Id, "R1", 20, 100));
        var patient = await NewPatient();
        var front = await _app.LoginAsync("reception");
        var visit = (await front.Post("/api/op-visits", new CreateOpVisitRequest
        {
            PatientId = patient.Id, DoctorId = 1, Payment = new PaymentInput { Mode = PaymentMode.Cash, Amount = 300 }
        }).Ok<OpVisitCreatedResponse>()).Visit;
        var doctor = await _app.LoginAsync("dr.anil");
        await doctor.Put($"/api/op-visits/{visit.Id}/consultation", new ConsultationRequest
        {
            Diagnosis = "Test", Prescription = new() { new() { DrugId = drug.Id, DrugName = drug.Name, Dose = "1 tab", Frequency = "1-0-1", Duration = "5 days" } }
        }).Ok<OpVisitDto>();

        var fill = await ph.GetAsync($"/api/pharmacy/prescription/{visit.Id}?storeId={pharm}").Ok<List<PrescriptionFillLine>>();
        Assert.Equal(10m, fill.Single().SuggestedQuantity);
        Assert.Equal(100m, fill.Single().Available);

        var bill = await ph.Post("/api/pharmacy/sales", new PharmacySaleRequest
        {
            PatientId = patient.Id, StoreId = pharm, OpVisitId = visit.Id,
            Items = { new PharmacySaleItemInput { DrugId = drug.Id, Quantity = 10 } }
        }).Ok<BillDto>();
        Assert.StartsWith("Dr.", bill.PrescriberName);
        Assert.Equal(150m, bill.Balance);   // not paid yet: due on the patient's account

        var register = await ph.GetAsync($"/api/pharmacy/schedule-register?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}").Ok<List<ScheduleRegisterRow>>();
        Assert.Contains(register, r => r.BillNo == bill.BillNo && r.Quantity == 10 && r.Schedule == DrugSchedule.H1);

        // cancelling the unpaid bill puts the stock back
        var mgr = await _app.LoginAsync("manager");
        await mgr.Post($"/api/bills/{bill.Id}/cancel", new { reason = "Patient did not collect" }).Ok<BillDto>();
        var stock = await ph.GetAsync($"/api/stock/batches?storeId={pharm}&drugId={drug.Id}").Ok<List<StockBatchDto>>();
        Assert.Equal(100m, stock.Single().Quantity);
    }

    [Fact]
    public async Task Ward_indent_transfer_and_consumables_charged_to_patient()
    {
        var item = await NewDrug(consumable: true, reorder: 50);
        var store = await _app.LoginAsync("store");
        var s = await Stores(store);
        await Receive(s["CSTORE"].Id, Line(item.Id, "C1", 36, 200, rate: 5, mrp: 8));

        var nurse = await _app.LoginAsync("nurse");
        var indent = await nurse.Post("/api/indents", new CreateIndentRequest
        {
            FromStoreId = s["WARD-OPD"].Id, ToStoreId = s["CSTORE"].Id,
            Items = { new StockQtyInput { DrugId = item.Id, Quantity = 30 } }
        }).Ok<IndentDto>();
        Assert.Equal(IndentStatus.Pending, indent.Status);
        await nurse.Post("/api/transfers", new CreateTransferRequest()).Fails(HttpStatusCode.Forbidden);

        var transfer = new CreateTransferRequest
        {
            FromStoreId = s["CSTORE"].Id, ToStoreId = s["WARD-OPD"].Id, IndentId = indent.Id,
            Items = { new StockQtyInput { DrugId = item.Id, Quantity = 40 } }
        };
        Assert.Contains("pending on the indent", await store.Post("/api/transfers", transfer).Fails());
        transfer.Items[0].Quantity = 20;
        var t = await store.Post("/api/transfers", transfer).Ok<StockTransferDto>();
        Assert.Equal(100m, t.TotalValue);
        Assert.Contains("STOCK TRANSFER NOTE", await (await nurse.GetAsync($"/api/print/transfer/{t.Id}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync());
        Assert.Equal(IndentStatus.PartlyIssued, (await store.GetAsync($"/api/indents/{indent.Id}").Ok<IndentDto>()).Status);

        var ward = await nurse.GetAsync($"/api/stock?storeId={s["WARD-OPD"].Id}&q={item.Name}").Ok<List<StockSummaryDto>>();
        Assert.Equal(20m, ward.Single().Quantity);
        Assert.True(ward.Single().BelowReorder);
        Assert.Equal(5m, ward.Single().LastPurchaseRate);   // from the goods receipt, for the next purchase order

        var patient = await NewPatient();
        var bill = await nurse.Post("/api/pharmacy/patient-issue", new PatientIssueRequest
        {
            PatientId = patient.Id, StoreId = s["WARD-OPD"].Id, Remarks = "Dressing",
            Items = { new StockQtyInput { DrugId = item.Id, Quantity = 4 } }
        }).Ok<BillDto>();
        Assert.Equal(BillType.OP, bill.BillType);
        Assert.Equal(32m, bill.NetAmount);
        Assert.Equal(32m, bill.Balance);
        ward = await nurse.GetAsync($"/api/stock?storeId={s["WARD-OPD"].Id}&q={item.Name}").Ok<List<StockSummaryDto>>();
        Assert.Equal(16m, ward.Single().Quantity);

        // the indent can be closed; the rest is not coming
        var closed = await store.Post($"/api/indents/{indent.Id}/reject", new { reason = "Enough for this week" }).Ok<IndentDto>();
        Assert.Equal(IndentStatus.Rejected, closed.Status);
    }

    [Fact]
    public async Task Stock_adjustment_needs_manager_and_cannot_go_negative()
    {
        var drug = await NewDrug();
        var mgr = await _app.LoginAsync("manager");
        var pharm = (await Stores(mgr))["PHARM"].Id;
        var g = await Receive(pharm, Line(drug.Id, "D1", 24, 10));
        var batchId = (await mgr.GetAsync($"/api/stock/batches?storeId={pharm}&drugId={drug.Id}").Ok<List<StockBatchDto>>()).Single().Id;

        var ph = await _app.LoginAsync("pharmacist");
        await ph.Post("/api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = batchId, QuantityChange = -2, Reason = "Broken" })
            .Fails(HttpStatusCode.Forbidden);
        Assert.Contains("reason", await mgr.Post("/api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = batchId, QuantityChange = -2 }).Fails());
        Assert.Contains("Not enough", await mgr.Post("/api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = batchId, QuantityChange = -11, Reason = "Count" }).Fails());
        var b = await mgr.Post("/api/stock/adjust", new StockAdjustmentRequest { DrugBatchId = batchId, QuantityChange = -2, Reason = "Strip damaged" }).Ok<StockBatchDto>();
        Assert.Equal(8m, b.Quantity);
        var ledger = await mgr.GetAsync($"/api/stock/movements?batchId={batchId}").Ok<List<StockMovementDto>>();
        Assert.Equal(StockMovementType.Adjustment, ledger[0].Type);
        Assert.Equal(8m, ledger[0].BalanceAfter);
        Assert.Equal(g.GrnNo, ledger[1].RefNo);
    }

    [Fact]
    public void Quantity_suggestion_from_frequency_and_duration()
    {
        Assert.Equal(10, PharmacyService.SuggestQuantity("1-0-1", "5 days", "Tablet"));
        Assert.Equal(15, PharmacyService.SuggestQuantity("TDS", "5 days", "Capsule"));
        Assert.Equal(14, PharmacyService.SuggestQuantity("OD", "2 weeks", "Tablet"));
        Assert.Equal(30, PharmacyService.SuggestQuantity("0-0-1", "1 month", "Tablet"));
        Assert.Equal(1, PharmacyService.SuggestQuantity("1-0-1", "5 days", "Syrup"));
        Assert.Equal(1, PharmacyService.SuggestQuantity("SOS", "3 days", "Tablet"));
        Assert.Equal(8, PharmacyService.SuggestQuantity("1-1-1-1", "2 days", "Tablet"));
    }
}
