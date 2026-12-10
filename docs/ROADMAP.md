# MediVista ERP roadmap

Each phase is delivered working and tested before the next one starts. The modules are built on the same patient (UHID), billing, numbering, audit and role system.

## ✅ Phase 1: Core, OP and billing (done)

- **Patients:** registration, UHID, duplicate check, categories, VIP and preferences
- **OP:** visits, tokens, follow-up rules, vitals, consultation, prescription, case sheet
- **Appointments:** slots, leave, booking, check-in
- **Billing:**
  - OP, IP, pharmacy and hospitality bills
  - Tariffs by category, discounts with approval, GST
  - Payments in all modes, advances, refunds, cancellation
- **Reports:** dashboard, collection, OP census, revenue
- **Admin:** masters, users and 7 roles, audit log, account lockout
- **Online:** REST API, Docker deployment, Windows exe

## ✅ Phase 2: Clinical and diagnostics (done)

- **EMR:** allergies (with a red banner), problem list with ICD-10, previous visits, structured prescriptions from a drug master, allergy check on every prescription (incl. drug classes), prescription templates per doctor or shared
- **Laboratory (LIS):**
  - Test master with parameters and normal / critical ranges by gender and age
  - Sample collection with barcode labels, rejection, result entry with H/L/CRITICAL flags, validation by a second person, amend, report print
  - Machine interface (later)
- **Radiology (RIS):** X-ray, USG, CT and MRI orders, scan booking, report templates, draft by radiographer, finalize by radiologist, report print. PACS link (later)
- **Doctor orders:** lab and radiology orders from the consultation straight into the bill

## ✅ Phase 3: Pharmacy and inventory (done)

- **Pharmacy:** drug master (generic, brand, schedule H/H1/X), batches and expiry, OP and IP sales, returns, GST
- **Inventory:**
  - Stores: purchase indents, purchase orders, GRN, vendor master
  - Stock transfers to wards and departments, reorder levels, expiry alerts
- **Consumables:** charged to the patient bill automatically

## 🚧 Phase 4: Inpatient (in progress)

- ✅ **Admission:** ADT (admission, transfer, discharge), bed board, ward, room and bed masters, bed tariff
- ✅ **Nursing station:** vitals chart, medication administration (MAR), nursing notes, intake/output
- 🚧 **Doctor rounds:** progress notes and ward orders done; rounds list to do
- ⏳ **ICU and HDU:** flowsheets
- ✅ **Operation theatre:** OT scheduling, surgeon and anaesthesia notes, implant tracking, OT charges
- ✅ **Discharge:** discharge summary, final IP bill, package billing
- ✅ **Emergency:** triage, MLC register

## Phase 5: Insurance, finance and HR

- **Insurance / TPA:**
  - Pre-authorisation, claim submission, settlement and deduction tracking
  - Corporate credit billing
- **Accounts:** chart of accounts, vouchers, day book, ledgers, Tally export, receivables
- **HR and payroll:** employee master, attendance, leave, salary, PF/ESI, doctor revenue sharing

## Phase 6: Hospitality and support services

- **Guest relations:** VIP and international patient desk, interpreter, concierge, feedback and complaints
- **Rooms:** room categories (suite, deluxe, private, sharing), upgrade requests, attendant passes
- **Dietary:**
  - Diet orders from doctors and nurses, kitchen production list
  - Patient menu choice, attendant meals billing
- **Housekeeping:** bed cleaning status (feeds the bed board), linen and laundry
- **Other support:** ambulance, transport, maintenance tickets
- **Blood bank and CSSD**

## Phase 7: Patient-facing and analytics

- Patient app or web portal: online appointments, reports download, bill payment
- SMS and WhatsApp notifications (appointments, reports ready)
- MIS dashboards for management, NABH quality indicators
- Web version of the staff app (browser access) using the same API
