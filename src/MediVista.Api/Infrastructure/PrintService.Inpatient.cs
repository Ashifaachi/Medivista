using System.Text;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Api.Infrastructure;

/// <summary>In-patient prints: admission slip with consent, interim (running) bill.</summary>
public partial class PrintService
{
    private static string AdmissionInfo(AdmissionDto a, string extraRows = "") => $"""
        <table class="info">
          <tr><td class=l>Patient</td><td class=b>{E(a.PatientName)}</td><td class=l>IP No</td><td class=b>{E(a.IpNo)}</td></tr>
          <tr><td class=l>UHID</td><td>{E(a.Uhid)}</td><td class=l>Age / Sex</td><td>{E(a.AgeText)} / {a.Gender}</td></tr>
          <tr><td class=l>Admitted</td><td>{a.AdmittedAt:dd-MM-yyyy hh:mm tt} ({a.Type})</td><td class=l>Category</td><td>{E(a.PatientCategoryName)}</td></tr>
          <tr><td class=l>Consultant</td><td>{E(a.DoctorName)}</td><td class=l>Department</td><td>{E(a.DepartmentName)}</td></tr>
          <tr><td class=l>Bed</td><td colspan=3>{E(a.BedText)}</td></tr>
          {extraRows}
        </table>
        """;

    public async Task<string> AdmissionSlipAsync(int admissionId)
    {
        var a = await _ip.GetAsync(admissionId);
        var p = await _patients.GetAsync(a.PatientId);
        var h = await Hospital();
        var emr = await _emr.GetSummaryAsync(a.PatientId, null);
        var allergy = string.Join(", ", emr.Allergies.Select(x => x.Allergen)
            .Concat(string.IsNullOrWhiteSpace(p.Allergies) ? Array.Empty<string>() : new[] { p.Allergies! }));
        var advance = (await _ip.AccountAsync(admissionId)).AdvanceBalance;
        var body = $"""
            {Header(h)}
            <h2>ADMISSION RECORD</h2>
            {AdmissionInfo(a, $"""
              <tr><td class=l>Address</td><td colspan=3>{E(p.Address)}</td></tr>
              <tr><td class=l>Phone</td><td>{E(p.Phone)}</td><td class=l>Blood group</td><td>{E(p.BloodGroup)}</td></tr>
              <tr><td class=l>Attendant</td><td>{E(a.AttendantName)} {(string.IsNullOrEmpty(a.AttendantRelation) ? "" : $"({E(a.AttendantRelation)})")}</td><td class=l>Attendant ph</td><td>{E(a.AttendantPhone)}</td></tr>
              <tr><td class=l>Allergies</td><td colspan=3 style="color:#c00">{E(allergy.Length == 0 ? "None known" : allergy)}</td></tr>
              <tr><td class=l>Provisional diagnosis</td><td colspan=3>{E(a.ProvisionalDiagnosis)}</td></tr>
              {(a.IsMlc ? $"<tr><td class=l>MLC</td><td colspan=3 style='color:#c00' class=b>MEDICO-LEGAL CASE · No: {E(a.MlcNo)}</td></tr>" : "")}
              {(advance > 0 ? $"<tr><td class=l>Advance with hospital</td><td colspan=3>&#8377; {M(advance)}</td></tr>" : "")}
              """)}
            <h2 style="margin-top:14px">GENERAL CONSENT FOR ADMISSION AND TREATMENT</h2>
            <div style="text-align:justify;line-height:1.5">
              I, the undersigned, give my consent for the admission of the above patient to {E(h.Name)} and for such
              examinations, investigations, nursing care and medical treatment as the treating doctors consider necessary.
              The nature of the illness and the treatment plan have been explained to me in a language I understand.
              I understand that separate written consent will be taken for any surgery, anaesthesia, blood transfusion
              or high-risk procedure. I agree to follow the hospital rules, to pay the hospital charges as per the
              tariff, and to make interim payments when requested. The hospital is not responsible for valuables kept
              with the patient.
            </div>
            <table class="info" style="margin-top:30px">
              <tr><td style="width:50%">Signature of patient / attendant: ____________________</td><td>Name &amp; relation: ____________________</td></tr>
              <tr><td style="padding-top:24px">Witness (staff): ____________________</td><td style="padding-top:24px">Date &amp; time: ____________________</td></tr>
            </table>
            <div class="foot">Admitted by: {E(await FullName(a.CreatedBy))}</div>
            """;
        return Page("Admission " + a.IpNo, body);
    }

    public async Task<string> IpInterimBillAsync(int admissionId)
    {
        var acc = await _ip.AccountAsync(admissionId);
        var a = acc.Admission;
        var h = await Hospital();
        var sb = new StringBuilder();
        sb.Append("<table class='items' style='margin-top:8px'><tr><th>#</th><th>Date</th><th>Particulars</th><th class=r>Qty</th><th class=r>Rate</th><th class=r>Amount</th></tr>");
        var n = 0;
        foreach (var g in acc.Charges.Where(c => !c.IsCancelled).GroupBy(c => c.Category).OrderBy(g => g.Key))
        {
            sb.Append($"<tr><td colspan=6 class=b style='background:#f4f4f4'>{E(g.Key)}</td></tr>");
            foreach (var c in g.OrderBy(c => c.ChargedAt))
                sb.Append($"<tr><td>{++n}</td><td>{c.ChargedAt:dd-MM-yy}</td><td>{E(c.Description)}{(string.IsNullOrEmpty(c.DoctorName) ? "" : $" <small>({E(c.DoctorName)})</small>")}</td>" +
                          $"<td class=r>{c.Quantity:0.##}</td><td class=r>{M(c.Rate)}</td><td class=r>{M(c.Amount)}</td></tr>");
            sb.Append($"<tr><td colspan=5 class=r>Sub-total</td><td class='r b'>{M(g.Sum(c => c.Amount))}</td></tr>");
        }
        sb.Append("</table>");
        if (acc.PharmacyBills.Count > 0)
        {
            sb.Append("<table class='items' style='margin-top:8px'><tr><th colspan=2>Pharmacy bills</th><th class=r>Net</th><th class=r>Returned</th><th class=r>Paid</th><th class=r>Due</th></tr>");
            foreach (var b in acc.PharmacyBills)
                sb.Append($"<tr><td>{E(b.BillNo)}</td><td>{b.BillDate:dd-MM-yy}</td><td class=r>{M(b.NetAmount)}</td><td class=r>{M(b.ReturnedAmount)}</td><td class=r>{M(b.PaidAmount)}</td><td class='r b'>{M(b.Balance)}</td></tr>");
            sb.Append("</table>");
        }
        var body = $"""
            {Header(h)}
            <h2>INTERIM BILL (NOT A FINAL BILL)</h2>
            {AdmissionInfo(a)}
            {sb}
            <table class="tot" style="width:45%;margin-left:auto;margin-top:8px">
              <tr><td>Charges till now</td><td class="r b">&#8377; {M(acc.ChargesTotal)}</td></tr>
              {(acc.PharmacyBills.Count > 0 ? $"<tr><td>Pharmacy due</td><td class=r>&#8377; {M(acc.PharmacyDue)}</td></tr>" : "")}
              <tr><td>Advance available</td><td class=r>&#8377; {M(acc.AdvanceBalance)}</td></tr>
              <tr><td class=b>{(acc.EstimatedDue >= 0 ? "Estimated due" : "Advance in excess")}</td><td class="r b">&#8377; {M(Math.Abs(acc.EstimatedDue))}</td></tr>
            </table>
            <div class="foot">Bed and nursing charges are counted till now. Category discounts and pending investigation charges
            are applied on the final bill. Pharmacy bills are settled separately.</div>
            """;
        return Page("Interim bill " + a.IpNo, body);
    }

    public async Task<string> DischargeSummaryAsync(int admissionId)
    {
        var a = await _ip.GetAsync(admissionId);
        var d = await _summary.GetAsync(admissionId);
        var h = await Hospital();
        var doc = await _db.Doctors.AsNoTracking().FirstAsync(x => x.Id == a.DoctorId);
        var emr = await _emr.GetSummaryAsync(a.PatientId, null);
        var allergy = string.Join(", ", emr.Allergies.Select(x => x.Allergen));
        var death = a.DischargeType == DischargeType.Death;
        string Sec(string title, string? text) => string.IsNullOrWhiteSpace(text) ? "" :
            $"<div style='margin-top:8px'><div class=b style='color:#0b6e6e;border-bottom:1px solid #cde'>{title}</div><div style='white-space:pre-wrap;margin-top:2px'>{E(text)}</div></div>";
        var rx = new StringBuilder();
        if (d.Medications.Count > 0)
        {
            rx.Append("<div style='margin-top:8px'><div class=b style='color:#0b6e6e;border-bottom:1px solid #cde'>Medicines on discharge</div>");
            rx.Append("<table class='items' style='margin-top:4px'><tr><th>#</th><th>Medicine</th><th>Dose</th><th>Route</th><th>Frequency</th><th>Duration</th><th>Instructions</th></tr>");
            var n = 0;
            foreach (var m in d.Medications)
                rx.Append($"<tr><td>{++n}</td><td class=b>{E(m.DrugName)}</td><td>{E(m.Dose)}</td><td>{E(m.Route)}</td><td>{E(m.Frequency)}</td><td>{E(m.Duration)}</td><td>{E(m.Instructions)}</td></tr>");
            rx.Append("</table></div>");
        }
        var stays = string.Join("<br>", a.Stays.Select(s => $"{E(s.BedText)} — {s.FromAt:dd-MM-yy hh:mm tt} to {(s.ToAt is { } t ? t.ToString("dd-MM-yy hh:mm tt") : "now")}"));
        var draft = d.IsFinal ? "" : "<div style='position:fixed;top:40%;left:15%;font-size:110px;color:rgba(200,0,0,.12);transform:rotate(-30deg)'>DRAFT</div>";
        var body = $"""
            {draft}
            {Header(h)}
            <h2>{(death ? "DEATH SUMMARY" : "DISCHARGE SUMMARY")}</h2>
            {AdmissionInfo(a, $"""
              <tr><td class=l>Discharged</td><td>{(a.DischargedAt is { } dt ? dt.ToString("dd-MM-yyyy hh:mm tt") : "—")}</td><td class=l>Type</td><td>{(a.DischargeType is { } ty ? ty.ToString() : "—")}</td></tr>
              <tr><td class=l>Allergies</td><td colspan=3 style="color:#c00">{E(allergy.Length == 0 ? "None known" : allergy)}</td></tr>
              {(a.IsMlc ? $"<tr><td class=l>MLC</td><td colspan=3 class=b style='color:#c00'>Medico-legal case · No: {E(a.MlcNo)}</td></tr>" : "")}
              """)}
            <div style="margin-top:8px"><b>Final diagnosis:</b> {E(d.FinalDiagnosis)}</div>
            {Sec("Presenting complaints", d.PresentingComplaints)}
            {Sec("Examination findings", d.Findings)}
            {Sec("Key investigations", d.KeyInvestigations)}
            {Sec("Procedures done", d.Procedures)}
            {Sec("Course in hospital", d.CourseInHospital)}
            {(a.Stays.Count > 1 ? $"<div style='margin-top:6px;font-size:11px;color:#555'><b>Bed movements:</b><br>{stays}</div>" : "")}
            {Sec(death ? "Cause / condition" : "Condition at discharge", d.ConditionAtDischarge)}
            {rx}
            {Sec("Advice", d.Advice)}
            {(d.FollowUpDate is { } f ? $"<div style='margin-top:8px'><b>Review on:</b> {f:dd-MM-yyyy} {E(d.FollowUpNote)}</div>" : Sec("Follow-up", d.FollowUpNote))}
            <div style="margin-top:10px;font-size:11px">In an emergency (fever, breathlessness, chest pain, bleeding, unconsciousness) come to the casualty at once{(string.IsNullOrEmpty(h.Phone) ? "" : $" or call {E(h.Phone)}")}.</div>
            <div class="sign"><div>{(d.IsFinal ? $"<small>Finalised {d.FinalizedAt:dd-MM-yyyy hh:mm tt}</small>" : "<small>DRAFT — not valid until finalised</small>")}</div>
            <div>Dr. {E(a.DoctorName)}, {E(doc.Qualification)}<br><small>Reg. No: {E(doc.RegistrationNo)}</small></div></div>
            """;
        return Page((death ? "Death summary " : "Discharge summary ") + a.IpNo, body);
    }

    public async Task<string> MlcRegisterAsync(DateOnly from, DateOnly to)
    {
        var rows = await _er.MlcRegisterAsync(from, to);
        var h = await Hospital();
        var sb = new StringBuilder("<table class='items' style='font-size:11px'><tr><th>MLC no</th><th>Date &amp; time</th><th>Ref</th><th>Patient</th><th>Age / sex</th><th>Address</th><th>Brought by</th><th>Police stn</th><th>Details</th><th>Police informed</th><th>Outcome</th></tr>");
        foreach (var r in rows)
            sb.Append($"<tr><td class=b>{E(r.MlcNo)}</td><td>{r.At:dd-MM-yy hh:mm tt}</td><td>{E(r.RefNo)}</td><td>{E(r.PatientName)}<br><small>{E(r.Uhid)}</small></td><td>{E(r.AgeSex)}</td>" +
                      $"<td>{E(r.Address)}</td><td>{E(r.BroughtBy)}</td><td>{E(r.PoliceStation)}</td><td>{E(r.Details)}</td><td>{(r.PoliceInformedAt is { } p ? p.ToString("dd-MM-yy hh:mm tt") : "")}</td><td>{E(r.Outcome)}</td></tr>");
        if (rows.Count == 0) sb.Append("<tr><td colspan=11 class=c>No medico-legal cases in this period.</td></tr>");
        sb.Append("</table>");
        var body = $"""
            {Header(h)}
            <h2>MEDICO-LEGAL CASE REGISTER</h2>
            <div class=c style="margin-bottom:6px">{from:dd-MM-yyyy} to {to:dd-MM-yyyy} · {rows.Count} cases</div>
            {sb}
            {Signatures("Casualty Medical Officer", "Medical Superintendent")}
            """;
        return Page("MLC register", body, "A4 landscape");
    }
}
