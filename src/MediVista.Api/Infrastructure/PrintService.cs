using System.Net;
using System.Text;
using MediVista.Core.Data;
using MediVista.Core.Infrastructure;
using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Api.Infrastructure;

/// <summary>Printable HTML for token slips, bills, receipts and OP case sheets. Opens in any browser; print with Ctrl+P.</summary>
public partial class PrintService
{
    private readonly AppDbContext _db;
    private readonly BillingService _billing;
    private readonly OpVisitService _visits;
    private readonly PatientService _patients;
    private readonly InvestigationService _inv;

    private readonly EmrService _emr;

    private readonly InventoryService _stock;
    private readonly InpatientService _ip;
    private readonly DischargeSummaryService _summary;
    private readonly EmergencyService _er;

    public PrintService(AppDbContext db, BillingService billing, OpVisitService visits, PatientService patients, InvestigationService inv, EmrService emr,
        InventoryService stock, InpatientService ip, DischargeSummaryService summary, EmergencyService er)
    {
        _db = db; _billing = billing; _visits = visits; _patients = patients; _inv = inv; _emr = emr; _stock = stock; _ip = ip; _summary = summary; _er = er;
    }

    // ================================================================ store documents

    private async Task<string> VendorBlock(int vendorId)
    {
        var v = await _db.Vendors.AsNoTracking().FirstAsync(x => x.Id == vendorId);
        return $"<b>{E(v.Name)}</b> ({E(v.Code)})<br>{E(v.Address)}" +
               (string.IsNullOrEmpty(v.Gstin) ? "" : $"<br>GSTIN: {E(v.Gstin)}") +
               (string.IsNullOrEmpty(v.DrugLicenseNo) ? "" : $"<br>D.L. No: {E(v.DrugLicenseNo)}") +
               (string.IsNullOrEmpty(v.Phone) ? "" : $"<br>Ph: {E(v.Phone)}");
    }

    private static string Signatures(params string[] who) =>
        "<div class=sign>" + string.Join("", who.Select(w => $"<div>{w}</div>")) + "</div>";

    public async Task<string> PurchaseOrderAsync(int id)
    {
        var po = await _stock.GetPoAsync(id);
        var h = await Hospital();
        var rows = string.Join("", po.Items.Select((i, n) =>
            $"<tr><td class=c>{n + 1}</td><td>{E(i.DrugName)}</td><td class=r>{i.Quantity:0.##}</td><td class=r>{M(i.Rate)}</td>" +
            $"<td class=r>{i.GstPercent:0.##}%</td><td class=r>{M(i.Amount)}</td></tr>"));
        var body = $"""
            {Header(h)}
            <h2>PURCHASE ORDER</h2>
            {(po.Status is PurchaseOrderStatus.Draft ? "<div class=c><span class=stamp>DRAFT — NOT APPROVED</span></div>" :
              po.Status is PurchaseOrderStatus.Cancelled ? "<div class=c><span class=stamp>CANCELLED</span></div>" : "")}
            <table class="info">
              <tr><td class=l>PO No</td><td class=b>{E(po.PoNo)}</td><td class=l>Date</td><td>{po.OrderDate:dd-MM-yyyy}</td></tr>
              <tr><td class=l>To</td><td rowspan=3>{await VendorBlock(po.VendorId)}</td><td class=l>Deliver to</td><td>{E(po.StoreName)}</td></tr>
              <tr><td></td><td class=l>Expected by</td><td>{po.ExpectedDate:dd-MM-yyyy}</td></tr>
              <tr><td></td><td class=l>Status</td><td>{po.Status}</td></tr>
            </table>
            <table class="items" style="margin-top:8px">
              <tr><th style="width:4%">#</th><th>Item</th><th style="width:10%">Qty</th><th style="width:12%">Rate</th><th style="width:9%">GST</th><th style="width:14%">Amount</th></tr>
              {rows}
              <tr class=b><td colspan=5 class=r>Total (incl. GST)</td><td class=r>{M(po.TotalAmount)}</td></tr>
            </table>
            <div><b>Amount in words:</b> {E(AmountInWords.Rupees(po.TotalAmount))}</div>
            {(string.IsNullOrEmpty(po.Remarks) ? "" : $"<div>Remarks: {E(po.Remarks)}</div>")}
            <div class=foot>Please send the invoice with batch numbers and expiry dates. Medicines with less than 3 months of shelf life are not accepted.</div>
            {Signatures($"Prepared by: {E(await FullName(po.CreatedBy))}", $"Approved by: {E(await FullName(po.ApprovedBy))}")}
            """;
        return Page("PO " + po.PoNo, body);
    }

    public async Task<string> GrnAsync(int id)
    {
        var g = await _stock.GetGrnAsync(id);
        var h = await Hospital();
        var rows = string.Join("", g.Items.Select((i, n) =>
            $"<tr><td class=c>{n + 1}</td><td>{E(i.DrugName)}</td><td>{E(i.BatchNo)}</td><td class=c>{i.ExpiryDate:MM/yy}</td>" +
            $"<td class=r>{i.Quantity:0.##}{(i.FreeQuantity > 0 ? $" + {i.FreeQuantity:0.##}" : "")}</td><td class=r>{M(i.PurchaseRate)}</td><td class=r>{M(i.Mrp)}</td>" +
            $"<td class=r>{M(i.TaxableAmount)}</td><td class=r>{M(i.GstAmount)} <small>({i.GstPercent:0.##}%)</small></td></tr>"));
        var body = $"""
            {Header(h)}
            <h2>GOODS RECEIPT NOTE</h2>
            <table class="info">
              <tr><td class=l>GRN No</td><td class=b>{E(g.GrnNo)}</td><td class=l>Received</td><td>{g.ReceivedAt:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>Vendor</td><td rowspan=3>{await VendorBlock(g.VendorId)}</td><td class=l>Invoice</td><td class=b>{E(g.InvoiceNo)} dt. {g.InvoiceDate:dd-MM-yyyy}</td></tr>
              <tr><td></td><td class=l>Store</td><td>{E(g.StoreName)}</td></tr>
              <tr><td></td><td class=l>Against PO</td><td>{E(g.PoNo ?? "-")}</td></tr>
            </table>
            <table class="items" style="margin-top:8px">
              <tr><th style="width:4%">#</th><th>Item</th><th style="width:10%">Batch</th><th style="width:7%">Exp</th><th style="width:10%">Qty + free</th><th style="width:9%">Rate</th><th style="width:9%">MRP</th><th style="width:11%">Taxable</th><th style="width:13%">GST</th></tr>
              {rows}
            </table>
            <table class="tot" style="width:40%;margin-left:auto;margin-top:6px">
              <tr><td>Taxable value</td><td class=r>{M(g.TaxableAmount)}</td></tr>
              <tr><td>GST</td><td class=r>{M(g.GstAmount)}</td></tr>
              <tr class=b style="border-top:1px solid #333"><td>Invoice total</td><td class=r>{M(g.TotalAmount)}</td></tr>
            </table>
            {(string.IsNullOrEmpty(g.Remarks) ? "" : $"<div>Remarks: {E(g.Remarks)}</div>")}
            <div class=foot>Checked: quantity, batch, expiry and MRP against the vendor invoice.</div>
            {Signatures($"Received by: {E(await FullName(g.CreatedBy))}", "Store in-charge", "Accounts")}
            """;
        return Page("GRN " + g.GrnNo, body);
    }

    public async Task<string> PurchaseReturnAsync(int id)
    {
        var r = await _stock.GetPurchaseReturnAsync(id);
        var h = await Hospital();
        var rows = string.Join("", r.Items.Select((i, n) =>
            $"<tr><td class=c>{n + 1}</td><td>{E(i.DrugName)}</td><td>{E(i.BatchNo)}</td><td class=c>{i.ExpiryDate:MM/yy}</td>" +
            $"<td class=r>{i.Quantity:0.##}</td><td class=r>{M(i.Rate)}</td><td class=r>{M(i.TaxableAmount)}</td>" +
            $"<td class=r>{M(i.GstAmount)} <small>({i.GstPercent:0.##}%)</small></td></tr>"));
        var body = $"""
            {Header(h)}
            <h2>DEBIT NOTE — PURCHASE RETURN</h2>
            <table class="info">
              <tr><td class=l>Return No</td><td class=b>{E(r.ReturnNo)}</td><td class=l>Date</td><td>{r.ReturnedAt:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>Vendor</td><td rowspan=2>{await VendorBlock(r.VendorId)}</td><td class=l>From store</td><td>{E(r.StoreName)}</td></tr>
              <tr><td></td><td class=l>Reason</td><td>{E(r.Reason)}</td></tr>
            </table>
            <table class="items" style="margin-top:8px">
              <tr><th style="width:4%">#</th><th>Item</th><th style="width:12%">Batch</th><th style="width:7%">Exp</th><th style="width:9%">Qty</th><th style="width:10%">Rate</th><th style="width:12%">Taxable</th><th style="width:14%">GST</th></tr>
              {rows}
            </table>
            <table class="tot" style="width:40%;margin-left:auto;margin-top:6px">
              <tr><td>Taxable value</td><td class=r>{M(r.TaxableAmount)}</td></tr>
              <tr><td>GST</td><td class=r>{M(r.GstAmount)}</td></tr>
              <tr class=b style="border-top:1px solid #333"><td>Amount to be credited</td><td class=r>{M(r.TotalAmount)}</td></tr>
            </table>
            <div><b>Amount in words:</b> {E(AmountInWords.Rupees(r.TotalAmount))}</div>
            <div class=foot>Please issue a credit note for the above amount against our account.</div>
            {Signatures($"Returned by: {E(await FullName(r.CreatedBy))}", "Received by (vendor)", "Authorised Signatory")}
            """;
        return Page("Debit note " + r.ReturnNo, body);
    }

    public async Task<string> TransferAsync(int id)
    {
        var t = await _stock.GetTransferAsync(id);
        var h = await Hospital();
        var rows = string.Join("", t.Items.Select((i, n) =>
            $"<tr><td class=c>{n + 1}</td><td>{E(i.DrugName)}</td><td>{E(i.BatchNo)}</td><td class=c>{i.ExpiryDate:MM/yy}</td>" +
            $"<td class=r>{i.Quantity:0.##}</td><td class=r>{M(i.PurchaseRate * i.Quantity)}</td></tr>"));
        var body = $"""
            {Header(h)}
            <h2>STOCK TRANSFER NOTE</h2>
            <table class="info">
              <tr><td class=l>Transfer No</td><td class=b>{E(t.TransferNo)}</td><td class=l>Date</td><td>{t.TransferredAt:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>From</td><td class=b>{E(t.FromStoreName)}</td><td class=l>To</td><td class=b>{E(t.ToStoreName)}</td></tr>
              <tr><td class=l>Indent</td><td>{E(t.IndentNo ?? "-")}</td><td></td><td></td></tr>
            </table>
            <table class="items" style="margin-top:8px">
              <tr><th style="width:4%">#</th><th>Item</th><th style="width:13%">Batch</th><th style="width:8%">Exp</th><th style="width:10%">Qty</th><th style="width:14%">Value (cost)</th></tr>
              {rows}
              <tr class=b><td colspan=5 class=r>Total value</td><td class=r>{M(t.TotalValue)}</td></tr>
            </table>
            {(string.IsNullOrEmpty(t.Remarks) ? "" : $"<div>Remarks: {E(t.Remarks)}</div>")}
            {Signatures($"Issued by: {E(await FullName(t.CreatedBy))}", "Received by (name &amp; sign)")}
            """;
        return Page("STN " + t.TransferNo, body);
    }

    /// <summary>Staff full name for a username (falls back to the username).</summary>
    private async Task<string?> FullName(string? username) =>
        username == null ? null : await _db.Users.AsNoTracking().Where(u => u.Username == username).Select(u => u.FullName).FirstOrDefaultAsync() ?? username;

    private static string E(object? s) => WebUtility.HtmlEncode(s?.ToString() ?? "");
    private static string M(decimal v) => v.ToString("#,##0.00");

    private async Task<HospitalSettingDto> Hospital()
    {
        var s = await _db.HospitalSettings.AsNoTracking().FirstAsync();
        return new HospitalSettingDto
        {
            Name = s.Name, Tagline = s.Tagline, Address = s.Address, Phone = s.Phone, Email = s.Email,
            Gstin = s.Gstin, RegistrationNo = s.RegistrationNo, DrugLicenseNo = s.DrugLicenseNo, ReceiptFooter = s.ReceiptFooter, Website = s.Website
        };
    }

    private static string Page(string title, string body, string size = "A4", string extraCss = "") => $$"""
        <!DOCTYPE html><html><head><meta charset="utf-8"><title>{{E(title)}}</title>
        <style>
          @page { size: {{size}}; margin: 10mm; }
          body { font-family: 'Segoe UI', Arial, sans-serif; font-size: 12px; color: #111; margin: 0; }
          .hdr { text-align: center; border-bottom: 2px solid #0b6e6e; padding-bottom: 6px; margin-bottom: 8px; }
          .hdr h1 { margin: 0; font-size: 20px; color: #0b6e6e; } .hdr div { font-size: 11px; color: #444; }
          h2 { text-align: center; font-size: 14px; margin: 6px 0; letter-spacing: 1px; }
          table { width: 100%; border-collapse: collapse; }
          .info td { padding: 2px 4px; vertical-align: top; } .info td.l { color: #555; width: 15%; }
          .items th, .items td { border: 1px solid #999; padding: 4px; } .items th { background: #e8f3f3; }
          .r { text-align: right; } .c { text-align: center; } .b { font-weight: 600; }
          .tot td { padding: 3px 4px; } .foot { margin-top: 18px; font-size: 11px; color: #444; }
          .sign { margin-top: 40px; display: flex; justify-content: space-between; }
          .stamp { border: 2px solid #c00; color: #c00; padding: 4px 10px; display: inline-block; font-weight: 700; transform: rotate(-8deg); }
          .noprint { margin: 10px 0; text-align: center; } @media print { .noprint { display: none; } }
          {{extraCss}}
        </style></head><body>
        <div class="noprint"><button onclick="window.print()" style="padding:6px 20px;font-size:14px">Print</button></div>
        {{body}}
        </body></html>
        """;

    private static string Header(HospitalSettingDto h) => $"""
        <div class="hdr"><h1>{E(h.Name)}</h1>
        {(string.IsNullOrEmpty(h.Tagline) ? "" : $"<div><i>{E(h.Tagline)}</i></div>")}
        <div>{E(h.Address)}</div>
        <div>{(string.IsNullOrEmpty(h.Phone) ? "" : "Ph: " + E(h.Phone))} {(string.IsNullOrEmpty(h.Email) ? "" : " | " + E(h.Email))}
        {(string.IsNullOrEmpty(h.Gstin) ? "" : " | GSTIN: " + E(h.Gstin))}</div></div>
        """;

    public async Task<string> TokenAsync(int visitId)
    {
        var v = await _visits.GetAsync(visitId);
        var h = await Hospital();
        var room = await _db.DoctorSchedules.Where(s => s.DoctorId == v.DoctorId && s.DayOfWeek == v.VisitDate.DayOfWeek)
            .Select(s => s.Room).FirstOrDefaultAsync();
        var body = $"""
            <div style="width:72mm;margin:auto;text-align:center">
            <div class="b" style="font-size:14px">{E(h.Name)}</div>
            <div style="font-size:11px">OP TOKEN</div><hr>
            <div style="font-size:44px;font-weight:800;line-height:1.1">{v.TokenNo}</div>
            <div class="b">{E(v.DoctorName)}</div><div>{E(v.DepartmentName)}{(room == null ? "" : " &middot; Room " + E(room))}</div><hr>
            <table class="info" style="font-size:11px;text-align:left">
              <tr><td class="l">Name</td><td class="b">{E(v.PatientName)} {(v.IsVip ? "&#9733;" : "")}</td></tr>
              <tr><td class="l">UHID</td><td>{E(v.Uhid)}</td></tr>
              <tr><td class="l">Age/Sex</td><td>{E(v.PatientAgeGender)}</td></tr>
              <tr><td class="l">Visit</td><td>{E(v.VisitNo)} ({v.VisitType})</td></tr>
              <tr><td class="l">Time</td><td>{v.VisitTime:dd-MM-yyyy hh:mm tt}</td></tr>
              {(v.BillNo == null ? "" : $"<tr><td class=\"l\">Bill</td><td>{E(v.BillNo)}{(v.BillBalance > 0 ? $" &middot; <b>Due {M(v.BillBalance.Value)}</b>" : " &middot; Paid")}</td></tr>")}
            </table><hr><div style="font-size:10px">Please wait for your token number to be called.</div></div>
            """;
        return Page("Token " + v.TokenNo, body, "80mm 120mm", "@page{margin:3mm}");
    }

    public async Task<string> BillAsync(int billId)
    {
        var b = await _billing.GetAsync(billId);
        var h = await Hospital();
        var p = await _patients.GetAsync(b.PatientId);
        var rows = new StringBuilder();
        int n = 1;
        var medicines = b.Items.Any(i => i.DrugBatchId != null);
        foreach (var i in b.Items)
            rows.Append($"<tr><td class=c>{n++}</td><td>{E(i.Description)}{(i.ServiceCode == null ? "" : $" <small>[{E(i.ServiceCode)}]</small>")}" +
                        $"{(i.BatchNo == null ? "" : $"<br><small>Batch {E(i.BatchNo)} · Exp {i.ExpiryDate:MM/yy}{(i.ReturnedQuantity > 0 ? $" · returned {i.ReturnedQuantity:0.##}" : "")}</small>")}</td>" +
                        $"<td class=r>{i.Quantity:0.##}</td><td class=r>{M(i.Rate)}</td><td class=r>{M(i.DiscountAmount)}</td>" +
                        $"<td class=r>{(i.TaxPercent > 0 ? $"{M(i.TaxAmount)} <small>({i.TaxPercent:0.##}%)</small>" : "-")}</td><td class=r>{M(i.Amount)}</td></tr>");
        var pays = string.Join("", b.Payments.Select(x =>
            $"<tr><td>{E(x.ReceiptNo)}</td><td>{x.ReceivedAt:dd-MM-yyyy hh:mm tt}</td><td>{x.Type}</td><td>{x.Mode}{(string.IsNullOrEmpty(x.Reference) ? "" : " / " + E(x.Reference))}</td><td class=r>{(x.Type == PaymentType.Refund ? "-" : "")}{M(x.Amount)}</td></tr>"));
        var title = b.Status == BillStatus.Draft ? "PROFORMA / DRAFT BILL" : b.BillType switch
        {
            BillType.IP => "IN-PATIENT BILL", BillType.Pharmacy => "PHARMACY BILL",
            BillType.Hospitality => "SERVICES BILL", _ => "OUT-PATIENT BILL"
        };
        var body = $"""
            {Header(h)}
            <h2>{title}</h2>
            {(medicines && !string.IsNullOrEmpty(h.DrugLicenseNo) ? $"<div class=c style='font-size:11px'>Drug Licence No: {E(h.DrugLicenseNo)}</div>" : "")}
            {(b.Status == BillStatus.Cancelled ? $"<div class=c><span class=stamp>CANCELLED</span><div>{E(b.CancelReason)}</div></div>" : "")}
            <table class="info">
              <tr><td class=l>Bill No</td><td class=b>{E(b.BillNo)}</td><td class=l>Date</td><td>{b.BillDate:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>Patient</td><td class=b>{E(p.FullName)}</td><td class=l>UHID</td><td>{E(p.Uhid)}</td></tr>
              <tr><td class=l>Age / Sex</td><td>{E(p.AgeText)} / {p.Gender}</td><td class=l>Category</td><td>{E(b.PatientCategoryName)}</td></tr>
              <tr><td class=l>Phone</td><td>{E(p.Phone)}</td><td class=l>Visit</td><td>{E(b.VisitNo)}</td></tr>
            </table>
            <table class="items" style="margin-top:8px">
              <tr><th style="width:4%">#</th><th>Particulars</th><th style="width:7%">Qty</th><th style="width:11%">{(medicines ? "MRP" : "Rate")}</th><th style="width:11%">Discount</th><th style="width:12%">{(medicines ? "GST incl." : "Tax")}</th><th style="width:13%">Amount</th></tr>
              {rows}
            </table>
            <table class="tot" style="width:45%;margin-left:auto;margin-top:6px">
              <tr><td>Gross</td><td class=r>{M(b.GrossAmount)}</td></tr>
              <tr><td>Discount</td><td class=r>- {M(b.DiscountAmount)}</td></tr>
              {(medicines ? $"<tr><td>GST (included in MRP)</td><td class=r>{M(b.TaxAmount)}</td></tr>" : $"<tr><td>Tax</td><td class=r>{M(b.TaxAmount)}</td></tr>")}
              <tr class=b style="border-top:1px solid #333"><td>Net Amount</td><td class=r>{M(b.NetAmount)}</td></tr>
              {(b.ReturnedAmount > 0 ? $"<tr><td>Medicines returned</td><td class=r>- {M(b.ReturnedAmount)}</td></tr>" : "")}
              <tr><td>Paid</td><td class=r>{M(b.PaidAmount)}</td></tr>
              {(b.RefundedAmount > 0 ? $"<tr><td>Refunded</td><td class=r>- {M(b.RefundedAmount)}</td></tr>" : "")}
              <tr class=b><td>Balance Due</td><td class=r>{M(b.Balance)}</td></tr>
            </table>
            <div><b>Amount in words:</b> {E(AmountInWords.Rupees(b.NetAmount))}</div>
            {(string.IsNullOrEmpty(b.DiscountReason) ? "" : $"<div>Discount reason: {E(b.DiscountReason)}</div>")}
            {(string.IsNullOrEmpty(b.PrescriberName) ? "" : $"<div>Prescribed by: {E(b.PrescriberName)}{(string.IsNullOrEmpty(b.PrescriptionRef) ? "" : $" · Rx No {E(b.PrescriptionRef)}")}</div>")}
            {(medicines ? "<div><small>Medicines once sold are taken back only within 30 days, unopened, with this bill. Check the expiry before use.</small></div>" : "")}
            {(pays.Length == 0 ? "" : $"<h3 style='font-size:12px;margin:10px 0 4px'>Payments</h3><table class=items><tr><th>Receipt</th><th>Date</th><th>Type</th><th>Mode</th><th>Amount</th></tr>{pays}</table>")}
            <div class="sign"><div>Prepared by: {E(b.CreatedBy)}</div><div>Authorised Signatory</div></div>
            <div class="foot c">{E(h.ReceiptFooter)}</div>
            """;
        return Page("Bill " + b.BillNo, body);
    }

    public async Task<string> ReceiptAsync(int paymentId)
    {
        var x = await _billing.GetPaymentAsync(paymentId);
        var h = await Hospital();
        var title = x.Type switch
        {
            PaymentType.Refund => "REFUND VOUCHER", PaymentType.AdvanceDeposit => "ADVANCE RECEIPT",
            PaymentType.AdvanceRefund => "ADVANCE REFUND VOUCHER", _ => "PAYMENT RECEIPT"
        };
        var body = $"""
            <div style="width:140mm;margin:auto">
            {Header(h)}<h2>{title}</h2>
            <table class="info">
              <tr><td class=l>No</td><td class=b>{E(x.ReceiptNo)}</td><td class=l>Date</td><td>{x.ReceivedAt:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>Patient</td><td class=b>{E(x.PatientName)}</td><td class=l>UHID</td><td>{E(x.Uhid)}</td></tr>
              <tr><td class=l>Against</td><td>{(x.BillNo == null ? "Advance / Deposit" : "Bill " + E(x.BillNo))}</td><td class=l>Mode</td><td>{x.Mode}{(string.IsNullOrEmpty(x.Reference) ? "" : " / " + E(x.Reference))}</td></tr>
            </table>
            <div style="font-size:18px;margin:12px 0" class="b c">&#8377; {M(x.Amount)}</div>
            <div class=c>{E(AmountInWords.Rupees(x.Amount))}</div>
            {(string.IsNullOrEmpty(x.Remarks) ? "" : $"<div>Remarks: {E(x.Remarks)}</div>")}
            <div class="sign"><div>{(x.Type is PaymentType.Refund or PaymentType.AdvanceRefund ? "Receiver's signature" : "")}</div><div>Cashier: {E(x.ReceivedBy)}</div></div>
            </div>
            """;
        return Page("Receipt " + x.ReceiptNo, body, "A5 landscape");
    }

    public async Task<string> OpSheetAsync(int visitId)
    {
        var v = await _visits.GetAsync(visitId);
        var p = await _patients.GetAsync(v.PatientId);
        var h = await Hospital();
        var doc = await _db.Doctors.AsNoTracking().FirstAsync(d => d.Id == v.DoctorId);
        var vt = v.Vitals;
        var emr = await _emr.GetSummaryAsync(v.PatientId, visitId);
        var allergyText = string.Join(", ", emr.Allergies.Select(a => a.Allergen + (string.IsNullOrWhiteSpace(a.Reaction) ? "" : $" ({a.Reaction})"))
            .Concat(string.IsNullOrWhiteSpace(p.Allergies) ? Array.Empty<string>() : new[] { p.Allergies! }));
        var problems = string.Join(", ", emr.Problems.Where(x => !x.IsResolved).Select(x => x.Problem));
        var rx = new StringBuilder();
        if (v.Prescription.Count > 0)
        {
            rx.Append("<table class='items' style='margin:4px 0 10px'><tr><th>#</th><th>Medicine</th><th>Dose</th><th>Frequency</th><th>Duration</th><th>Instructions</th></tr>");
            var n = 0;
            foreach (var m in v.Prescription)
                rx.Append($"<tr><td>{++n}</td><td class=b>{E(m.DrugName)}</td><td>{E(m.Dose)}</td><td>{E(m.Frequency)}</td><td>{E(m.Duration)}</td><td>{E(m.Instructions)}</td></tr>");
            rx.Append("</table>");
        }
        string Val(object? o, string unit = "") => o == null ? "____" : $"{o}{unit}";
        var body = $"""
            {Header(h)}
            <table class="info">
              <tr><td class=l>Patient</td><td class=b>{E(p.FullName)}{(p.IsVip ? " &#9733; VIP" : "")}</td><td class=l>UHID</td><td class=b>{E(p.Uhid)}</td></tr>
              <tr><td class=l>Age / Sex</td><td>{E(p.AgeText)} / {p.Gender}</td><td class=l>Date</td><td>{v.VisitTime:dd-MM-yyyy hh:mm tt}</td></tr>
              <tr><td class=l>Doctor</td><td>{E(v.DoctorName)}, {E(doc.Qualification)}</td><td class=l>Token / Visit</td><td>{v.TokenNo} / {E(v.VisitNo)}</td></tr>
              <tr><td class=l>Allergies</td><td colspan=3 style="color:#c00">{E(allergyText.Length == 0 ? "None known" : allergyText)}</td></tr>
              {(problems.Length == 0 ? "" : $"<tr><td class=l>Problems</td><td colspan=3>{E(problems)}</td></tr>")}
            </table>
            <table class="items" style="margin:8px 0"><tr>
              <td>Temp: {Val(vt?.TemperatureF, "°F")}</td><td>Pulse: {Val(vt?.Pulse, "/min")}</td><td>BP: {(vt?.BpSystolic == null ? "____" : $"{vt.BpSystolic}/{vt.BpDiastolic}")} mmHg</td>
              <td>SpO2: {Val(vt?.SpO2, "%")}</td><td>RR: {Val(vt?.RespiratoryRate, "/min")}</td><td>Wt: {Val(vt?.WeightKg, " kg")}</td><td>BMI: {Val(vt?.Bmi)}</td>
            </tr></table>
            <div><b>Chief complaint:</b> {E(v.ChiefComplaint)}</div>
            <div style="min-height:60px"><b>Diagnosis:</b> {E(v.Diagnosis)}</div>
            <div style="min-height:80px;white-space:pre-wrap"><b>Notes:</b> {E(v.ClinicalNotes)}</div>
            <div style="font-size:22px;font-weight:700">&#8478;</div>
            {rx}
            <div style="min-height:{(v.Prescription.Count > 0 ? 80 : 260)}px;white-space:pre-wrap">{(v.Prescription.Count > 0 && !string.IsNullOrWhiteSpace(v.Advice) ? "<b>Advice:</b> " : "")}{E(v.Advice)}</div>
            <div><b>Review on:</b> {(v.FollowUpDate is { } f ? f.ToString("dd-MM-yyyy") : "________")}</div>
            <div class="sign"><div></div><div>{E(v.DoctorName)}<br><small>Reg. No: {E(doc.RegistrationNo)}</small></div></div>
            """;
        return Page("OP Sheet " + v.VisitNo, body);
    }

    private string PatientBlock(PatientDto p, OrderItemDto first, string extraRight = "") => $"""
        <table class="info">
          <tr><td class=l>Patient</td><td class=b>{E(p.FullName)}</td><td class=l>UHID</td><td class=b>{E(p.Uhid)}</td></tr>
          <tr><td class=l>Age / Sex</td><td>{E(p.AgeText)} / {p.Gender}</td><td class=l>Order No</td><td>{E(first.OrderNo)}</td></tr>
          <tr><td class=l>Referred by</td><td>{E(first.DoctorName == null ? "Self" : first.DoctorName.StartsWith("Dr", StringComparison.OrdinalIgnoreCase) ? first.DoctorName : "Dr. " + first.DoctorName)}</td><td class=l>Ordered</td><td>{first.OrderedAt:dd-MM-yyyy hh:mm tt}</td></tr>
          {extraRight}
        </table>
        """;

    /// <summary>Tube labels (about 50 x 25 mm): one per sample type, all with the order's sample number as a barcode.</summary>
    public async Task<string> SampleLabelsAsync(int orderId)
    {
        var order = await _inv.GetOrderAsync(orderId);
        if (order.Type != InvestigationType.Laboratory) throw new BusinessException("Labels are only for lab samples.");
        var items = order.Items.Where(i => i.Status is not (OrderItemStatus.Cancelled or OrderItemStatus.Ordered)).ToList();
        var sampleNo = items.Select(i => i.SampleNo).FirstOrDefault(n => !string.IsNullOrEmpty(n));
        if (sampleNo == null || items.All(i => i.CollectedAt == null))
            throw new BusinessException("Collect the sample first; the label carries the sample number.");
        var p = await _patients.GetAsync(order.PatientId);
        var sb = new StringBuilder();
        foreach (var tube in items.GroupBy(i => i.SampleType ?? "Sample"))
        {
            var tests = string.Join(", ", tube.Select(i => string.IsNullOrEmpty(i.TestCode) ? i.TestName : i.TestCode));
            var collected = tube.Max(i => i.CollectedAt);
            sb.Append($"""
                <div class="lbl">
                  <div class="n">{E(p.FullName)}</div>
                  <div class="m">{E(p.Uhid)} &middot; {E(p.AgeText)}/{p.Gender.ToString()[..1]}{(order.Priority != OrderPriority.Routine ? $" &middot; <b>{order.Priority.ToString().ToUpperInvariant()}</b>" : "")}</div>
                  <div class="bc">{Barcode128.Svg(sampleNo)}</div>
                  <div class="m"><b>{E(sampleNo)}</b> &middot; {E(tube.Key)} &middot; {collected:dd-MM HH:mm}</div>
                  <div class="t">{E(tests)}</div>
                </div>
                """);
        }
        const string css = """
            @page { margin: 0; }
            body { font-family: Arial, sans-serif; }
            .lbl { width: 48mm; height: 23mm; padding: 1mm; overflow: hidden; page-break-after: always; box-sizing: border-box; }
            .lbl .n { font-size: 10px; font-weight: 700; white-space: nowrap; overflow: hidden; }
            .lbl .m { font-size: 8px; white-space: nowrap; overflow: hidden; }
            .lbl .t { font-size: 7.5px; white-space: nowrap; overflow: hidden; }
            .lbl .bc svg { width: 46mm; height: 9mm; display: block; margin: 0.5mm 0; }
            @media screen { .lbl { border: 1px dashed #aaa; margin: 4px auto; } }
            """;
        return Page("Labels " + sampleNo, sb.ToString(), "50mm 25mm", css);
    }

    public async Task<string> LabReportAsync(int orderId)
    {
        var order = await _inv.GetOrderAsync(orderId);
        if (order.Type != InvestigationType.Laboratory) throw new BusinessException("This is not a lab order.");
        var done = order.Items.Where(i => i.Status == OrderItemStatus.Validated).ToList();
        if (done.Count == 0) throw new BusinessException("No validated results in this order yet.");
        var p = await _patients.GetAsync(order.PatientId);
        var h = await Hospital();
        var first = done[0];
        var sb = new StringBuilder();
        sb.Append(Header(h)).Append("<h2>LABORATORY REPORT</h2>");
        sb.Append(PatientBlock(p, first, $"<tr><td class=l>Sample No</td><td>{E(first.SampleNo)}</td><td class=l>Collected</td><td>{first.CollectedAt:dd-MM-yyyy hh:mm tt}</td></tr>"));
        foreach (var item in done)
        {
            var sheet = await _inv.GetLabResultsAsync(item.Id);
            sb.Append($"<h3 style='margin:12px 0 4px;color:#0b6e6e'>{E(item.TestName)} <small style='color:#666;font-weight:400'>({E(item.SampleType)})</small></h3>");
            sb.Append("<table class='items'><tr><th style='width:38%'>Investigation</th><th>Result</th><th>Flag</th><th>Unit</th><th>Reference range</th></tr>");
            string? section = null;
            foreach (var r in sheet.Results.Where(r => !string.IsNullOrEmpty(r.Value)))
            {
                if (r.Section != section && !string.IsNullOrEmpty(r.Section))
                    sb.Append($"<tr><td colspan=5 class=b style='background:#f6f6f6'>{E(r.Section)}</td></tr>");
                section = r.Section;
                var critical = r.Flag is ResultFlag.CriticalLow or ResultFlag.CriticalHigh;
                var style = critical ? " style='color:#c00;font-weight:700'" : r.Flag != ResultFlag.None ? " class=b" : "";
                sb.Append($"<tr><td>{E(r.Name)}</td><td{style}>{E(r.Value)}</td><td{style}>{InvestigationPrint.FlagText(r.Flag)}</td><td>{E(r.Unit)}</td><td>{E(r.ReferenceText)}</td></tr>");
            }
            sb.Append("</table>");
            if (!string.IsNullOrWhiteSpace(item.Remarks)) sb.Append($"<div style='margin-top:4px'><b>Remarks:</b> {E(item.Remarks)}</div>");
            sb.Append($"<div style='font-size:10px;color:#555;margin-top:2px'>Entered by {E(await FullName(item.ResultEnteredBy))} &middot; Validated by {E(await FullName(item.ValidatedBy))} on {item.ValidatedAt:dd-MM-yyyy hh:mm tt}</div>");
        }
        var pending = order.Items.Where(i => i.Status is not (OrderItemStatus.Validated or OrderItemStatus.Cancelled)).ToList();
        if (pending.Count > 0)
            sb.Append($"<div style='margin-top:10px'><i>Pending: {E(string.Join(", ", pending.Select(i => i.TestName)))}</i></div>");
        sb.Append("<div class='foot'>H / L = above / below the reference range; * = abnormal finding. Results relate only to the sample tested. Interpret with clinical findings.</div>");
        sb.Append("<div class='sign'><div>Lab Technician</div><div>Pathologist</div></div>");
        sb.Append("<div class='c' style='margin-top:8px;font-size:11px'>*** End of report ***</div>");
        return Page("Lab Report " + order.OrderNo, sb.ToString());
    }

    public async Task<string> RadiologyReportAsync(int itemId)
    {
        var rep = await _inv.GetRadiologyReportAsync(itemId);
        var signedBy = await FullName(rep.Item.ValidatedBy);
        if (rep.Item.Status != OrderItemStatus.Validated) throw new BusinessException("The report is not final yet.");
        var p = await _patients.GetAsync(rep.Item.PatientId);
        var h = await Hospital();
        var body = $"""
            {Header(h)}
            <h2>{E(rep.Item.TestName.ToUpperInvariant())}</h2>
            {PatientBlock(p, rep.Item, $"<tr><td class=l>Study done</td><td>{rep.Item.PerformedAt:dd-MM-yyyy hh:mm tt}</td><td class=l>Reported</td><td>{rep.Item.ValidatedAt:dd-MM-yyyy hh:mm tt}</td></tr>")}
            {(string.IsNullOrWhiteSpace(rep.Technique) ? "" : $"<p><b>Technique:</b> {E(rep.Technique)}</p>")}
            <p><b>Findings:</b></p><div style="white-space:pre-wrap;margin-left:10px">{E(rep.Findings)}</div>
            <p><b>Impression:</b></p><div style="white-space:pre-wrap;margin-left:10px;font-weight:600">{E(rep.Impression)}</div>
            <div class="sign"><div></div><div>{E(signedBy)}<br><small>Radiologist</small></div></div>
            <div class='c' style='margin-top:8px;font-size:11px'>*** End of report ***</div>
            """;
        return Page("Radiology Report " + rep.Item.OrderNo, body);
    }
}

public static class InvestigationPrint
{
    public static string FlagText(ResultFlag f) => f switch
    {
        ResultFlag.Low => "L", ResultFlag.High => "H", ResultFlag.Abnormal => "*",
        ResultFlag.CriticalLow => "CRITICAL L", ResultFlag.CriticalHigh => "CRITICAL H", _ => ""
    };
}

public static class AmountInWords
{
    private static readonly string[] Ones = { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten",
        "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
    private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

    /// <summary>Indian numbering: lakh, crore.</summary>
    public static string Rupees(decimal amount)
    {
        amount = Math.Round(Math.Abs(amount), 2);
        var rupees = (long)Math.Floor(amount);
        var paise = (int)((amount - rupees) * 100);
        var s = rupees == 0 ? "Zero" : Words(rupees);
        return "Rupees " + s + (paise > 0 ? " and " + Words(paise) + " Paise" : "") + " Only";
    }

    private static string Words(long n)
    {
        if (n < 20) return Ones[n];
        if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? " " + Ones[n % 10] : "");
        if (n < 1000) return Ones[n / 100] + " Hundred" + (n % 100 > 0 ? " " + Words(n % 100) : "");
        if (n < 100000) return Words(n / 1000) + " Thousand" + (n % 1000 > 0 ? " " + Words(n % 1000) : "");
        if (n < 10000000) return Words(n / 100000) + " Lakh" + (n % 100000 > 0 ? " " + Words(n % 100000) : "");
        return Words(n / 10000000) + " Crore" + (n % 10000000 > 0 ? " " + Words(n % 10000000) : "");
    }
}
