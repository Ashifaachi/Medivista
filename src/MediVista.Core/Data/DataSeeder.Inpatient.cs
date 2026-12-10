using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    /// <summary>Starter bed tariff (the hospital changes the rates in Masters). Runs once.</summary>
    /// <summary>Sample packages (prices are placeholders: the hospital sets its own in Masters).</summary>
    public static async Task SeedIpPackagesAsync(AppDbContext db)
    {
        if (await db.IpPackages.AnyAsync()) return;
        db.IpPackages.AddRange(
            new IpPackage { Code = "NVD", Name = "Normal delivery", Amount = 18000, StayDays = 2, IncludesRadiology = false, Notes = "Mother's stay, labour room, delivery, routine lab. Baby care extra.", CreatedBy = "system" },
            new IpPackage { Code = "LSCS", Name = "Caesarean section (LSCS)", Amount = 45000, StayDays = 4, Notes = "Surgery, OT, anaesthesia, routine lab. Implants and blood extra.", CreatedBy = "system" },
            new IpPackage { Code = "LAPAPPX", Name = "Laparoscopic appendicectomy", Amount = 55000, StayDays = 3, IncludesRadiology = true, CreatedBy = "system" },
            new IpPackage { Code = "HERNIA", Name = "Hernia repair (with mesh extra)", Amount = 40000, StayDays = 2, CreatedBy = "system" },
            new IpPackage { Code = "PHACO", Name = "Cataract (phaco) — day care", Amount = 22000, StayDays = 1, IncludesLab = true, Notes = "Lens (IOL) billed as implant.", CreatedBy = "system" });
        await db.SaveChangesAsync();
    }

    public static async Task SeedInpatientEssentialsAsync(AppDbContext db)
    {
        await SeedIpPackagesAsync(db);
        if (await db.BedCategories.AnyAsync()) return;
        db.BedCategories.AddRange(
            new BedCategory { Code = "GEN", Name = "General Ward", DailyRate = 800, NursingRate = 300, CreatedBy = "system" },
            new BedCategory { Code = "SEMI", Name = "Semi-Private Room", DailyRate = 1800, NursingRate = 400, CreatedBy = "system" },
            new BedCategory { Code = "PVT", Name = "Private Room", DailyRate = 3500, NursingRate = 500, CreatedBy = "system" },
            new BedCategory { Code = "DLX", Name = "Deluxe Suite", DailyRate = 6500, NursingRate = 600, CreatedBy = "system" },
            new BedCategory { Code = "ICU", Name = "ICU", DailyRate = 7500, NursingRate = 1500, IsIntensive = true, CreatedBy = "system" },
            new BedCategory { Code = "DAY", Name = "Day Care", DailyRate = 1000, NursingRate = 200, CreatedBy = "system" });
        await db.SaveChangesAsync();
    }

    /// <summary>Demo wards and beds, and the in-patient services (doctor visits, oxygen, monitor...).</summary>
    /// <summary>Quick-registered demo patients (fresh demo databases have none).</summary>
    private static async Task<List<Patient>> NewDemoPatientsAsync(AppDbContext db, params (string First, string Last, Gender Sex, int Age, string Phone)[] people)
    {
        var prefix = (await db.HospitalSettings.Select(h => h.UhidPrefix).FirstOrDefaultAsync()) ?? "MV";
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));
        var gen = await db.PatientCategories.Where(c => c.Code == "GEN").Select(c => c.Id).FirstAsync();
        var numbers = new Infrastructure.NumberingService(db);
        var list = new List<Patient>();
        foreach (var x in people)
        {
            var p = new Patient
            {
                FirstName = x.First, LastName = x.Last, Gender = x.Sex, DateOfBirth = today.AddYears(-x.Age), IsDobEstimated = true, Phone = x.Phone,
                City = "Kozhikode", PatientCategoryId = gen, CreatedBy = "reception", Uhid = $"{prefix}{await numbers.NextAsync("UHID"):D7}"
            };
            db.Patients.Add(p);
            list.Add(p);
        }
        await db.SaveChangesAsync();
        return list;
    }

    public static async Task SeedDemoPhase4Async(AppDbContext db)
    {
        if (await db.Wards.AnyAsync()) return;
        var cats = await db.BedCategories.ToDictionaryAsync(c => c.Code);
        var wardStore = await db.Stores.FirstOrDefaultAsync(s => s.Code == "WARD-OPD");
        var wards = new (string Code, string Name, string Floor, string Cat, int Beds, string Prefix, bool Rooms)[]
        {
            ("GW-M", "General Ward (Male)", "1st floor", "GEN", 8, "M", false),
            ("GW-F", "General Ward (Female)", "1st floor", "GEN", 8, "F", false),
            ("SEMI", "Semi-Private Rooms", "2nd floor", "SEMI", 6, "S", true),
            ("PVT", "Private Rooms", "3rd floor", "PVT", 6, "P", true),
            ("ICU", "Medical ICU", "Ground floor", "ICU", 6, "ICU-", false),
            ("DCU", "Day Care Unit", "Ground floor", "DAY", 4, "D", false),
        };
        foreach (var w in wards)
        {
            var ward = new Ward { Code = w.Code, Name = w.Name, Floor = w.Floor, CreatedBy = "system", StoreId = w.Code == "GW-M" ? wardStore?.Id : null };
            for (int i = 1; i <= w.Beds; i++)
                ward.Beds.Add(new Bed
                {
                    BedNo = $"{w.Prefix}{i}", RoomNo = w.Rooms ? $"{w.Floor[0]}{(w.Cat == "SEMI" ? (i + 1) / 2 : i):00}" : null,
                    BedCategoryId = cats[w.Cat].Id, Status = BedStatus.Available, CreatedBy = "system"
                });
            db.Wards.Add(ward);
        }

        var services = new (string Code, string Name, ServiceCategory Cat, decimal Rate)[]
        {
            ("IPV", "Doctor Visit (in-patient)", ServiceCategory.Consultation, 500),
            ("IPV-SPL", "Specialist Visit (in-patient)", ServiceCategory.Consultation, 800),
            ("ICU-VISIT", "Intensivist Visit (ICU)", ServiceCategory.Consultation, 1000),
            ("O2-HR", "Oxygen (per hour)", ServiceCategory.Nursing, 100),
            ("MON-DAY", "Cardiac Monitor (per day)", ServiceCategory.Nursing, 800),
            ("VENT-DAY", "Ventilator (per day)", ServiceCategory.Procedure, 4500),
            ("INF-PUMP", "Infusion Pump (per day)", ServiceCategory.Nursing, 400),
            ("CATH", "Urinary Catheterisation", ServiceCategory.Procedure, 500),
            ("RT-INS", "Ryles Tube Insertion", ServiceCategory.Procedure, 400),
            ("BT", "Blood Transfusion Charges", ServiceCategory.Procedure, 1200),
            ("DIET-IP", "In-patient Diet (per day)", ServiceCategory.Hospitality, 350),
        };
        var dept = await db.Departments.Where(d => d.Code == "NUR").Select(d => (int?)d.Id).FirstOrDefaultAsync();
        foreach (var s in services.Where(s => !db.ServiceItems.Any(x => x.Code == s.Code)))
            db.ServiceItems.Add(new ServiceItem { Code = s.Code, Name = s.Name, Category = s.Cat, Rate = s.Rate, DepartmentId = dept, CreatedBy = "system",
                TaxPercent = s.Cat == ServiceCategory.Hospitality ? 5 : 0 });
        await db.SaveChangesAsync();

        // a few patients already in the wards
        var patients = await db.Patients.OrderBy(p => p.Id).Take(3).ToListAsync();
        var doctors = await db.Doctors.Where(d => d.IsActive).OrderBy(d => d.Id).Take(2).ToListAsync();
        if (doctors.Count == 0) return;
        if (patients.Count < 3)
            patients.AddRange((await NewDemoPatientsAsync(db, ("Abdul", "Kareem", Gender.Male, 64, "9447011111"), ("Lakshmi", "Nair", Gender.Female, 58, "9447022222"),
                ("Joseph", "Mathew", Gender.Male, 49, "9447033333"))).Take(3 - patients.Count));
        var ipv = await db.ServiceItems.FirstAsync(x => x.Code == "IPV");
        var mon = await db.ServiceItems.FirstAsync(x => x.Code == "MON-DAY");
        var numbers = new Infrastructure.NumberingService(db);
        var yy = DateTime.UtcNow.AddHours(5.5).ToString("yy");
        var plan = new (string Ward, int DaysAgo, string Diagnosis, bool Advised)[]
        {
            ("GW-M", 2, "Acute gastroenteritis with dehydration", true),
            ("PVT", 1, "Type 2 diabetes, uncontrolled — insulin started", false),
            ("ICU", 0, "Acute coronary syndrome — under observation", false),
        };
        for (int i = 0; i < plan.Count(); i++)
        {
            var (wardCode, daysAgo, diagnosis, advised) = plan[i];
            var bed = await db.Beds.Include(b => b.Ward).Where(b => b.Ward.Code == wardCode && b.Status == BedStatus.Available).OrderBy(b => b.Id).FirstAsync();
            var doc = doctors[i % doctors.Count];
            var at = DateTime.UtcNow.AddDays(-daysAgo).AddHours(-3);
            var adm = new Admission
            {
                IpNo = $"IP{yy}{await numbers.NextAsync($"IP-{yy}"):D6}", PatientId = patients[i].Id, Type = i == 2 ? AdmissionType.Emergency : AdmissionType.Planned,
                Status = advised ? AdmissionStatus.DischargeAdvised : AdmissionStatus.Admitted, AdmittedAt = at, DoctorId = doc.Id,
                DepartmentId = doc.DepartmentId, BedId = bed.Id, ProvisionalDiagnosis = diagnosis, AttendantName = "Bystander " + (i + 1),
                AttendantPhone = "94470" + (10000 + i), AttendantRelation = "Spouse", CreatedBy = "reception",
                DischargeAdvisedAt = advised ? DateTime.UtcNow.AddHours(-1) : null, DischargeAdvisedBy = advised ? "dr.anil" : null,
                DischargeType = advised ? DischargeType.Normal : null
            };
            adm.Stays.Add(new BedStay { BedId = bed.Id, BedCategoryId = bed.BedCategoryId, FromAt = at, Reason = "Admission", By = "reception" });
            for (int d = 0; d <= daysAgo; d++)
                adm.Charges.Add(new IpCharge { ChargedAt = at.AddDays(d).AddHours(1), ServiceItemId = ipv.Id, Description = ipv.Name, Category = ipv.Category,
                    DoctorId = doc.Id, Quantity = 1, Rate = ipv.Rate, CreatedBy = "nurse" });
            if (wardCode == "ICU")
                adm.Charges.Add(new IpCharge { ChargedAt = at.AddHours(1), ServiceItemId = mon.Id, Description = mon.Name, Category = mon.Category,
                    Quantity = 1, Rate = mon.Rate, CreatedBy = "nurse" });
            bed.Status = BedStatus.Occupied;
            db.Admissions.Add(adm);
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Demo: a nursing chart for the admitted demo patients (vitals every 6 hours, notes, a drug chart with doses).</summary>
    public static async Task SeedDemoNursingAsync(AppDbContext db)
    {
        if (await db.IpVitals.AnyAsync()) return;
        var open = await db.Admissions.Include(a => a.Doctor)
            .Where(a => a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised).OrderBy(a => a.Id).Take(5).ToListAsync();
        var rnd = new Random(7);
        var now = DateTime.UtcNow;
        foreach (var a in open)
        {
            var n = 0;
            for (var t = a.AdmittedAt.AddMinutes(20); t < now && n < 10; t = t.AddHours(6), n++)
                db.IpVitals.Add(new IpVital
                {
                    AdmissionId = a.Id, RecordedAt = t, CreatedBy = "nurse", TemperatureF = Math.Round(98.4m + (n == 0 ? 2.6m : rnd.Next(0, 12) / 10m), 1),
                    Pulse = n == 0 ? 112 : rnd.Next(72, 96), BpSystolic = rnd.Next(112, 138), BpDiastolic = rnd.Next(70, 88), SpO2 = rnd.Next(95, 100),
                    RespiratoryRate = rnd.Next(14, 20), IntakeMl = n % 2 == 0 ? 500 : null, OutputMl = n % 2 == 1 ? 350 : null
                });
            db.IpNotes.Add(new IpNote { AdmissionId = a.Id, Type = IpNoteType.Nursing, NotedAt = a.AdmittedAt.AddMinutes(30), CreatedBy = "nurse", AuthorName = "Staff Nurse",
                Text = "Received in the ward. Oriented to the ward and call bell. IV line secured. Vitals charted." });
            db.IpNotes.Add(new IpNote { AdmissionId = a.Id, Type = IpNoteType.DoctorProgress, NotedAt = a.AdmittedAt.AddHours(2), CreatedBy = "dr.anil",
                AuthorName = a.Doctor.FullName, Text = $"{a.ProvisionalDiagnosis}. Plan: IV fluids, monitor vitals 6th hourly, review with reports." });
            var orders = new[]
            {
                new IpMedicationOrder { AdmissionId = a.Id, DrugName = "Inj. Pantoprazole", Dose = "40 mg", Route = "IV", Frequency = "Once daily", StartAt = a.AdmittedAt.AddHours(1),
                    Status = MedOrderStatus.Active, OrderedByName = a.Doctor.FullName, CreatedBy = "dr.anil", Instructions = "before breakfast" },
                new IpMedicationOrder { AdmissionId = a.Id, DrugName = "Inj. Ondansetron", Dose = "4 mg", Route = "IV", Frequency = "SOS", IsPrn = true, StartAt = a.AdmittedAt.AddHours(1),
                    Status = MedOrderStatus.Active, OrderedByName = a.Doctor.FullName, CreatedBy = "dr.anil", Instructions = "if vomiting" },
                new IpMedicationOrder { AdmissionId = a.Id, DrugName = "Tab. Paracetamol", Dose = "650 mg", Route = "Oral", Frequency = "1-1-1", StartAt = a.AdmittedAt.AddHours(1),
                    Status = MedOrderStatus.Active, OrderedByName = a.Doctor.FullName, CreatedBy = "dr.anil", Instructions = "after food" },
            };
            db.IpMedicationOrders.AddRange(orders);
            await db.SaveChangesAsync();
            db.IpMedicationDoses.Add(new IpMedicationDose { OrderId = orders[0].Id, AdmissionId = a.Id, GivenAt = a.AdmittedAt.AddHours(1.5), Status = DoseStatus.Given, GivenByName = "Staff Nurse", CreatedBy = "nurse" });
            db.IpMedicationDoses.Add(new IpMedicationDose { OrderId = orders[2].Id, AdmissionId = a.Id, GivenAt = a.AdmittedAt.AddHours(1.5), Status = DoseStatus.Given, GivenByName = "Staff Nurse", CreatedBy = "nurse" });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Operation theatres, anaesthesia charges and a starting list of surgical procedures (edit in Masters).</summary>
    public static async Task SeedOtEssentialsAsync(AppDbContext db)
    {
        if (!await db.OperationTheatres.AnyAsync())
            db.OperationTheatres.AddRange(
                new OperationTheatre { Code = "OT-1", Name = "Main OT 1", HourlyRate = 2500, CreatedBy = "system" },
                new OperationTheatre { Code = "OT-2", Name = "Main OT 2", HourlyRate = 2500, CreatedBy = "system" },
                new OperationTheatre { Code = "MOT", Name = "Minor OT", HourlyRate = 800, CreatedBy = "system" });
        var services = new (string Code, string Name, decimal Rate)[]
        {
            ("ANAES-GA", "Anaesthesia charges — general", 6000),
            ("ANAES-RA", "Anaesthesia charges — spinal / regional", 4000),
            ("ANAES-LA", "Anaesthesia charges — local / sedation", 1000),
            ("SX-APPX", "Appendicectomy (laparoscopic)", 35000),
            ("SX-CHOLE", "Cholecystectomy (laparoscopic)", 45000),
            ("SX-HERNIA", "Inguinal hernia repair (mesh)", 28000),
            ("SX-LSCS", "Caesarean section (LSCS)", 30000),
            ("SX-ORIF", "Fracture fixation (ORIF)", 40000),
            ("SX-PHACO", "Cataract surgery (phaco + IOL)", 18000),
            ("SX-DEBR", "Wound debridement", 6000),
        };
        foreach (var x in services)
            if (!await db.ServiceItems.AnyAsync(s => s.Code == x.Code))
                db.ServiceItems.Add(new ServiceItem { Code = x.Code, Name = x.Name, Category = ServiceCategory.Procedure, Rate = x.Rate, CreatedBy = "system", IsActive = true });
        await db.SaveChangesAsync();
    }

    /// <summary>Demo: a surgery booked for today for an admitted diabetic patient.</summary>
    public static async Task SeedDemoOtAsync(AppDbContext db)
    {
        if (await db.Surgeries.AnyAsync()) return;
        var a = await db.Admissions.Where(x => x.Status == AdmissionStatus.Admitted && x.ProvisionalDiagnosis!.Contains("diabetes")).FirstOrDefaultAsync();
        var ot = await db.OperationTheatres.FirstOrDefaultAsync(t => t.Code == "OT-1");
        var svc = await db.ServiceItems.FirstOrDefaultAsync(x => x.Code == "SX-DEBR");
        var doctors = await db.Doctors.Where(d => d.IsActive).OrderBy(d => d.Id).Take(2).ToListAsync();
        if (a == null || ot == null || svc == null || doctors.Count < 2) return;
        var ist = DateTime.UtcNow.AddHours(5.5).Date;   // today 3 PM IST
        var yy = DateTime.UtcNow.AddHours(5.5).ToString("yy");
        db.Surgeries.Add(new Surgery
        {
            SurgeryNo = $"OT{yy}{await new Infrastructure.NumberingService(db).NextAsync($"OT-{yy}"):D5}", AdmissionId = a.Id, TheatreId = ot.Id,
            ProcedureServiceId = svc.Id, ProcedureName = "Wound debridement — left foot", SurgeonId = doctors[0].Id, AnaesthetistId = doctors[1].Id,
            AnaesthesiaType = AnaesthesiaType.Spinal, ScheduledAt = ist.AddHours(15 - 5.5), ExpectedMinutes = 45, Status = SurgeryStatus.Scheduled,
            PreOpDiagnosis = "Diabetic foot ulcer, left", AssistantName = "Dr. Resident", CreatedBy = "reception"
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Demo: two patients waiting in casualty (one MLC).</summary>
    public static async Task SeedDemoEmergencyAsync(AppDbContext db)
    {
        if (await db.EmergencyVisits.AnyAsync()) return;
        var busy = await db.Admissions.Where(a => a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeAdvised).Select(a => a.PatientId).ToListAsync();
        var patients = await db.Patients.Where(p => !busy.Contains(p.Id)).OrderBy(p => p.Id).Take(2).ToListAsync();
        var numbers = new Infrastructure.NumberingService(db);
        if (patients.Count < 2)
            // casualty walk-ins are usually new registrations
            patients.AddRange((await NewDemoPatientsAsync(db, ("Mohammed", "Rafi", Gender.Male, 56, "9447012345"), ("Anil", "Kumar", Gender.Male, 29, "9447054321")))
                .Take(2 - patients.Count));
        var yy = DateTime.UtcNow.AddHours(5.5).ToString("yy");
        var now = DateTime.UtcNow;
        db.EmergencyVisits.Add(new EmergencyVisit
        {
            CasualtyNo = $"ER{yy}{await numbers.NextAsync($"ER-{yy}"):D6}", PatientId = patients[0].Id, ArrivedAt = now.AddMinutes(-18), ArrivalMode = ArrivalMode.Ambulance,
            Triage = TriageLevel.Red, ChiefComplaint = "Chest pain radiating to left arm, sweating", Pulse = 108, BpSystolic = 92, BpDiastolic = 60, SpO2 = 93,
            RespiratoryRate = 24, Status = ErStatus.Waiting, BroughtBy = "Son", BroughtByPhone = "9447012345", CreatedBy = "reception"
        });
        db.EmergencyVisits.Add(new EmergencyVisit
        {
            CasualtyNo = $"ER{yy}{await numbers.NextAsync($"ER-{yy}"):D6}", PatientId = patients[1].Id, ArrivedAt = now.AddMinutes(-42), ArrivalMode = ArrivalMode.Police,
            Triage = TriageLevel.Yellow, ChiefComplaint = "Cut injury on forearm, alleged assault", Pulse = 92, BpSystolic = 128, BpDiastolic = 82, SpO2 = 98,
            Status = ErStatus.Waiting, IsMlc = true, MlcNo = $"MLC/{yy}/{await numbers.NextAsync($"MLC-{yy}"):D5}", PoliceStation = "Kasaba",
            InjuryDetails = "5 cm incised wound, right forearm", BroughtBy = "CPO Suresh", BroughtByPhone = "9447054321", CreatedBy = "reception"
        });
        await db.SaveChangesAsync();
    }
}
