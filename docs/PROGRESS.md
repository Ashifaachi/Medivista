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

## Next: Phase 3, Pharmacy and inventory
Drug master is already in place; next come batches and expiry, pharmacy sales linked to prescriptions, purchase and stock.
