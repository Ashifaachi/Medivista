# MediVista — Hospital Management System

A Django hospital management system covering the full patient journey:

**Reception → OP (vitals) → Doctor → Lab / X-Ray / Scanning → Pharmacy → Admission / ICU → Accounts**

## Modules

| Module | What it does |
|---|---|
| Reception | Patient registration (auto `PAT000001` IDs), OP tokens per department, appointments, token print |
| Out Patient | Today's queue, vital signs entry |
| Doctor | Patient queue, consultation (notes, prescription, referrals to lab / X-ray / scan / admission / ICU), schedule, reports |
| Laboratory | Test orders from referrals, sample collection, results, abnormal flagging, printable reports |
| X-Ray / Scanning | Orders, status workflow, findings, image & video uploads, printable reports, patient history |
| Pharmacy | Medicines, batches with expiry (first-expiry-first-out dispensing), prescription dispensing, counter sales, returns, low-stock & expiry alerts, bills |
| Admission / ICU | Admit, room transfer, treatments, ICU vitals, discharge with automatic bill (days × room charge + treatments) |
| Accounts | Vendors, medicine purchases (creates stock batches), ledgers, income / expense / profit reports |
| Administration | Dashboard, departments, doctors, staff & roles, rooms, expenses |

Each staff role only sees its own modules (e.g. the pharmacist sees only Pharmacy). Doctors land on their own dashboard.

## Setup

```bash
cd medivista
python -m venv venv
venv\Scripts\activate          # Windows  (Linux/macOS: source venv/bin/activate)
pip install -r requirements.txt
python manage.py migrate
python manage.py seed_demo     # optional: demo hospital data and users
python manage.py runserver
```

Open http://127.0.0.1:8000/ and log in.

## Demo logins (after `seed_demo`)

| Role | Username | Password |
|---|---|---|
| Administrator | `admin` | `admin@123` |
| Doctors | `dr.anil`, `dr.meera`, `dr.rahul`, `dr.fathima`, `dr.lakshmi`, `dr.joseph` | `medivista123` |
| Receptionist | `reception` | `medivista123` |
| Nurse | `nurse` | `medivista123` |
| Pharmacist | `pharmacist` | `medivista123` |
| Lab technician | `labtech` | `medivista123` |
| Radiologist | `radiology` | `medivista123` |
| Accountant | `accountant` | `medivista123` |

These are demo passwords — change them (or skip `seed_demo`) for any real use.

## Tests

```bash
python manage.py test
```

The tests walk a full outpatient visit (registration → vitals → consultation → lab & X-ray → pharmacy), stock handling, purchases, admission/transfer/discharge and role access.

## Project layout

- `core/` — shared pieces: module & role registry, access middleware, generic list/form views, report helpers, revenue totals, `seed_demo` command, tests
- `templates/core/layout.html` — the single layout every page extends
- One Django app per department (`reception`, `op`, `docter`, `lab`, `x_ray`, `scaning`, `pharmacy`, `admit`, `icu`, `accounts`, `admin_dashboard`)
