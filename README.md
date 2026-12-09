# MediVista Hospital ERP

A multi-speciality **hospital ERP** with clinical, business and hospitality services.
It is built with .NET 8 / C# and has three parts:

| Part | What it is |
|---|---|
| **MediVista.exe** | Windows desktop app used by hospital staff |
| **MediVista API** | Online REST API (ASP.NET Core, JWT login) |
| **PostgreSQL** | Online database |

Many computers in the hospital, or in other branches, connect to **one online server** through the internet or LAN.

---

## മലയാളം — ചുരുക്കത്തിൽ

**ഇപ്പോൾ തയ്യാറായത് (Phase 1):**

- **Patient registration:** UHID (MV0000001…), duplicate check, VIP, ഭാഷ, diet preference, allergy alert
- **OP:** OP visit, ഓരോ doctor-നും ദിവസേന token, New / Follow-up / Free follow-up എന്നിവ automatic ആയി കണ്ടെത്തും, Emergency
- **OP Queue:** vitals (BP, pulse, SpO2, BMI…), doctor consultation, diagnosis, prescription, OP case sheet print
- **Appointments:** doctor slot, leave block, walk-in / phone / online
- **Billing:**
  - OP, IP, Pharmacy, Hospitality bills
  - Patient category അനുസരിച്ച് tariff (General / Senior / Staff / Corporate / Insurance)
  - Discount (20%-ൽ കൂടിയാൽ Manager അനുമതി വേണം), GST
  - Cash / Card / UPI / Cheque / Bank payment, advance deposit, refund, bill cancel
- **Hospitality services:** VIP lounge, attendant, special diet, room upgrade തുടങ്ങിയവ
- **Reports:** dashboard, daily collection (cashier തിരിച്ച്), OP census, revenue (department / doctor / category തിരിച്ച്), CSV export
- **Masters:** 27 departments, doctors + schedule + leave, services + tariff, patient categories, hospital settings
- **Users & security:**
  - 7 roles: Admin, Manager, Receptionist, Nurse, Doctor, Cashier, Accountant. ഓരോരുത്തർക്കും അവരുടെ screen മാത്രമേ കാണൂ
  - Password lock (5 തവണ തെറ്റിയാൽ 15 മിനിറ്റ് lock)
  - Audit log: ആര് എന്ത് ചെയ്തു എന്ന് രേഖപ്പെടുത്തും
- **Print:** token (80mm thermal), bill (A4), receipt (A5), OP case sheet. തുക അക്ഷരത്തിൽ ("Rupees One Lakh…") വരും

**ഉപയോഗിക്കുന്ന വിധം:**

1. Server online ആക്കുക. ഇതിന് താഴെയുള്ള *Online deployment* കാണുക.
2. `MediVista.exe` എല്ലാ computer-ലും copy ചെയ്യുക. Install ചെയ്യേണ്ട ആവശ്യമില്ല.
3. Exe തുറന്ന് login screen-ലെ **Server settings** ക്ലിക്ക് ചെയ്ത് server address കൊടുക്കുക, ഉദാ: `https://erp.yourhospital.com`.
   - Exe ഇരിക്കുന്ന അതേ folder-ൽ `server.txt` എന്ന file-ൽ address എഴുതി വെച്ചാൽ അത് താനേ വരും.
4. ആദ്യ login: **admin / Admin@123**. ആദ്യ login-ൽ തന്നെ password മാറ്റാൻ ആവശ്യപ്പെടും.
5. Masters-ൽ hospital-ന്റെ പേര്, departments, doctors, services, rates എന്നിവ ചേർക്കുക. പിന്നെ Users-ൽ staff-നെ ചേർക്കുക.

> ⚠ Real patients-ൽ ഉപയോഗിക്കുന്നതിന് മുമ്പ് hospital staff കുറച്ച് ദിവസം test ചെയ്യണം. Rates, GST, bill format എന്നിവ നിങ്ങളുടെ hospital-ന് അനുസരിച്ച് മാറ്റണം.

---

## Quick start for developers

Requirements: .NET 8 SDK and PostgreSQL 14 or later.

```bash
# API (development mode loads demo data and enables Swagger)
cd src/MediVista.Api
dotnet run            # http://localhost:5080  ->  /swagger

# Desktop app
cd src/MediVista.Desktop
dotnet run

# Tests (need a local Postgres; they create and drop the medivista_test database)
dotnet test
```

The connection string is in `src/MediVista.Api/appsettings.json`.

### Demo logins (only when `Seed:DemoData=true`)

The `admin` account always exists. All other demo accounts use the password **Demo@123**.

| User | Role | Password |
|---|---|---|
| admin | Admin | Admin@123 (must be changed at first login) |
| manager | Manager | Demo@123 |
| reception | Receptionist | Demo@123 |
| nurse | Nurse | Demo@123 |
| cashier | Cashier | Demo@123 |
| accounts | Accountant | Demo@123 |
| dr.anil | Doctor (General Medicine) | Demo@123 |
| dr.fathima | Doctor (Paediatrics) | Demo@123 |

### Build the Windows exe

```bash
dotnet publish src/MediVista.Desktop -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The result is a single `publish/MediVista.exe` of about 90 MB. It needs no .NET install and runs on Windows 10 and 11, 64-bit.

---

## Online deployment

See **[docs/DEPLOYMENT.md](docs/DEPLOYMENT.md)**. The short version, on any Linux VPS with Docker:

```bash
cp .env.example .env     # set DOMAIN, DB_PASSWORD, JWT_KEY
docker compose up -d --build
```

This starts PostgreSQL, the API, automatic HTTPS (Caddy with Let's Encrypt) and nightly backups.

## Project layout

```
src/MediVista.Shared    DTOs, enums, roles & permission map (shared by API and desktop)
src/MediVista.Core      EF Core entities, business services, numbering, migrations
src/MediVista.Api       REST API, JWT auth, printing (HTML), error handling
src/MediVista.Desktop   Avalonia desktop client  ->  MediVista.exe
tests/MediVista.Tests   End-to-end API workflow tests (real PostgreSQL)
tools/UiSnapshots       Headless screenshot tool for the desktop UI
deploy/                 Caddy (HTTPS) config
docs/                   Deployment guide, roadmap
```

## Roadmap

Phase 1 (this release) covers the core, OP and billing. Next come EMR, Lab, Radiology, Pharmacy, IP/Ward, OT, Insurance, Accounts, HR and the full hospitality modules. See **[docs/ROADMAP.md](docs/ROADMAP.md)**.
