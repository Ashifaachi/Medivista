# MediVista ERP progress

Development runs nightly (12 AM to 5 AM IST) on the `medivista-erp` branch.

## Phase 1: Core, OP and billing ✅

Delivered: patients, OP visits, appointments, billing, reports, admin, REST API, Docker kit and the Windows app.

## Phase 2: Clinical and diagnostics ✅ (10 Dec 2026)

### Doctor orders
- [x] Order lab and radiology tests from the consultation; split into lab and radiology orders
- [x] Same test cannot be ordered twice in one visit; doctors order only for their own patients
- [x] New Bill shows the patient's unbilled orders; "Add ordered tests to bill"
- [x] Walk-in tests billed at the counter create orders automatically
- [x] Cancelling a bill or visit returns or cancels the linked tests (blocked once a test has been processed)

### Laboratory
- [x] Test master: parameters, units, sections, numeric / text / option results, normal and critical ranges by gender and age
- [x] Masters > Lab tests editor
- [x] Worklist with pending, date, status and search filters
- [x] Sample collection with a sample number and Code 128 barcode tube labels; sample rejection with reason
- [x] Result entry with automatic H / L / CRITICAL / abnormal flags
- [x] Validation by a different person (Admin excepted), critical-value warning, amend with reason
- [x] Lab report print (validated tests only, critical values in red, staff names)
- [ ] Analyser machine interface (later)

### Radiology
- [x] Worklist; book a scan date and time (no double booking of the same study within 15 minutes)
- [x] Scan done, report from templates, draft by radiographer, finalize by radiologist, amend with reason
- [x] Radiology report print
- [ ] PACS image link (later)

### EMR
- [x] Allergies (drug / food / other, severity) with a red banner on the doctor's screen; nurses and doctors can record them
- [x] Problem list with ICD-10 code, onset and resolved
- [x] Previous visits with diagnosis and prescription; "Copy last prescription"
- [x] Drug master (seeded with 36 common OP medicines) and Masters > Drugs
- [x] Structured prescription (dose, frequency, days, instructions) printed as a table on the OP sheet
- [x] Allergy check on every prescription, including classes (penicillin, sulfa, NSAID, cephalosporin, quinolone...) and the free-text allergy note; doctor must confirm to override, and the override is audited
- [x] Prescription templates: own templates per doctor, shared ones by Admin

### Quality
- [x] Database migrations (additive only): Phase2Investigations, Phase2Emr, Phase2RxTemplates, Phase2ScanSchedule
- [x] 32 automated API workflow tests passing (23 → 32 this phase)
- [x] Desktop screens checked with headless screenshots

### Fixed along the way
- OP queue auto-refresh (every 30 s) no longer wipes a doctor's unsaved notes, vitals or medicines
- Empty consultation card no longer shows when no patient is selected
- Time zone fallback ("India Standard Time") for Windows servers

### New demo logins (password `Demo@123`)
| Login | Role |
|---|---|
| lab, lab2 | Lab technician |
| radiology | Radiographer |

## Phase 3: Pharmacy and inventory ✅ (11 Dec 2026)

### Masters
- [x] Drug master: manufacturer, Schedule (none / H / H1 / X), HSN, GST %, unit, reorder level, consumable flag
- [x] Stores (Main Pharmacy, Central Store, ward sub-stores) and vendors (GSTIN check, drug licence, credit days)
- [x] Hospital settings: drug licence number, printed on pharmacy bills
- [x] New roles: Pharmacist and Store keeper

### Purchase
- [x] Purchase orders: draft → approved by a Manager (not the person who made it) → partly received → received; cancel with reason
- [x] "Add items below reorder level" fills a PO with quantities (up to twice the reorder level) and the last purchase rate
- [x] Goods receipt (GRN) against a PO or as a direct purchase: batch, expiry, free quantity, rate, MRP, GST
- [x] GRN rules: one invoice number per vendor, no future invoice dates, no expired stock, short expiry (< 90 days) only with a Manager, MRP must cover rate + GST, no more than ordered
- [x] Purchase return to vendor (debit note) at the purchase rate, only to the vendor the batch came from
- [x] Prints: purchase order, GRN, debit note

### Stock
- [x] Batch-wise stock per store with a full stock ledger (every receipt, sale, return, transfer, adjustment)
- [x] Expiry tab (30 / 60 / 90 / 180 / 365 days), write off expired batches, return them to the vendor
- [x] Stock adjustment by a Manager with reason (ADJ number)
- [x] Ward indents → issue from the central store (earliest expiry first) → stock transfer note (print); reject with reason
- [x] Ward Stock screen for nurses: raise indents, issue consumables to a patient (charged on a bill automatically)

### Pharmacy counter
- [x] Sale from the doctor's prescription ("Add prescribed medicines"; quantity worked out from dose × days)
- [x] Earliest-expiry batch first, never expired; MRP with GST inside; category discount; manual discount needs a reason (over 20 % needs a Manager)
- [x] Schedule H / H1 / X: prescriber name needed unless the hospital doctor prescribed it; Schedule X also needs the Rx number
- [x] Allergy check on medicines the doctor did not prescribe; the pharmacist confirms with the doctor and the override is audited
- [x] Returns within 30 days into the same batch; money back (RFD receipt) or the due amount reduced
- [x] Pharmacy bill print: batch, expiry, GST included, prescriber, drug licence no., returns
- [x] Cancelling a bill puts the medicines back in stock

### Reports and dashboard
- [x] Pharmacy Reports page: sales & GST by rate (returns on the day they came back), sales by medicine, purchase register with input GST less returns, stock value at cost and MRP, Schedule H1 / X register; CSV export
- [x] Dashboard: pharmacy sales today, batches near expiry / expired, medicines below reorder level, pending indents, POs to approve

### Quality
- [x] Migrations (additive only): Phase3Pharmacy, DrugLicenseSetting, PurchaseReturns
- [x] 41 automated API workflow tests passing (32 → 41 this phase)
- [x] Desktop screens checked with headless screenshots; prints checked in a browser

### Please check
- **Schedules:** each medicine's Schedule (H / H1 / X) and GST % were filled with starting values. The pharmacist should check them in Masters > Drugs.
- **Walk-in customers:** OTC customers must be registered as patients first (quick registration).
- **In-patient sales:** these come with Phase 4. Today every sale is billed at once.

### New demo logins (password `Demo@123`)
| Login | Role |
|---|---|
| pharmacist | Pharmacist |
| store | Store keeper |

## Next: Phase 4, Inpatient
Wards, rooms and beds with tariffs; admission, transfer and discharge; bed board; nursing station; IP pharmacy issues; the final IP bill.
