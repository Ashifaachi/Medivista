using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, 11);

    /// <summary>Always-needed data: settings, admin login, patient categories. Safe to run every start.</summary>
    /// <summary>
    /// Emergency recovery: sets the 'admin' login back to the given password, unlocks it and asks for a new
    /// password at the next login. Runs only when the server is started with Seed:ResetAdminPassword=true.
    /// </summary>
    public static async Task<bool> ResetAdminPasswordAsync(AppDbContext db, string password)
    {
        var admin = await db.Users.FirstOrDefaultAsync(u => u.Username == "admin");
        if (admin == null) return false;
        admin.PasswordHash = Hash(password);
        admin.IsActive = true;
        admin.MustChangePassword = true;
        admin.FailedLoginCount = 0;
        admin.LockoutUntil = null;
        db.AuditLogs.Add(new AuditLog { Timestamp = DateTime.UtcNow, Username = "system", Action = "ResetAdminPassword", Entity = "User", EntityId = admin.Id.ToString() });
        await db.SaveChangesAsync();
        return true;
    }

    public static async Task SeedEssentialsAsync(AppDbContext db, string adminPassword)
    {
        if (!await db.HospitalSettings.AnyAsync())
            db.HospitalSettings.Add(new HospitalSetting
            {
                Name = "MediVista Multi-Speciality Hospital", Tagline = "Care with Compassion",
                UhidPrefix = "MV", ReceiptFooter = "Thank you. Wishing you good health."
            });

        if (!await db.Users.AnyAsync(u => u.Role == Roles.Admin))
            db.Users.Add(new AppUser
            {
                Username = "admin", FullName = "System Administrator", Role = Roles.Admin,
                PasswordHash = Hash(adminPassword), MustChangePassword = true
            });

        if (!await db.PatientCategories.AnyAsync())
            db.PatientCategories.AddRange(
                new PatientCategory { Code = "GEN", Name = "General" },
                new PatientCategory { Code = "SNR", Name = "Senior Citizen", DefaultDiscountPercent = 10 },
                new PatientCategory { Code = "STF", Name = "Staff & Family", DefaultDiscountPercent = 25 },
                new PatientCategory { Code = "CORP", Name = "Corporate" },
                new PatientCategory { Code = "INS", Name = "Insurance / TPA" });

        await db.SaveChangesAsync();
    }

    /// <summary>Sample departments, doctors, services and staff logins for training / demo.</summary>
    public static async Task SeedDemoAsync(AppDbContext db)
    {
        if (await db.Departments.AnyAsync()) return;

        var depts = new (string Code, string Name, DepartmentType Type)[]
        {
            ("GM", "General Medicine", DepartmentType.Clinical),
            ("PED", "Paediatrics", DepartmentType.Clinical),
            ("OBG", "Obstetrics & Gynaecology", DepartmentType.Clinical),
            ("ORT", "Orthopaedics", DepartmentType.Clinical),
            ("CAR", "Cardiology", DepartmentType.Clinical),
            ("NEU", "Neurology", DepartmentType.Clinical),
            ("GS", "General Surgery", DepartmentType.Clinical),
            ("ENT", "ENT", DepartmentType.Clinical),
            ("OPH", "Ophthalmology", DepartmentType.Clinical),
            ("DER", "Dermatology", DepartmentType.Clinical),
            ("DEN", "Dental", DepartmentType.Clinical),
            ("URO", "Urology", DepartmentType.Clinical),
            ("NEP", "Nephrology", DepartmentType.Clinical),
            ("PUL", "Pulmonology", DepartmentType.Clinical),
            ("PSY", "Psychiatry", DepartmentType.Clinical),
            ("ER", "Emergency & Casualty", DepartmentType.Clinical),
            ("LAB", "Laboratory", DepartmentType.Diagnostic),
            ("RAD", "Radiology & Imaging", DepartmentType.Diagnostic),
            ("PHY", "Physiotherapy", DepartmentType.Clinical),
            ("PHA", "Pharmacy", DepartmentType.Support),
            ("NUR", "Nursing", DepartmentType.Support),
            ("FO", "Front Office", DepartmentType.Administrative),
            ("BIL", "Billing & Accounts", DepartmentType.Administrative),
            ("HR", "Human Resources", DepartmentType.Administrative),
            ("GR", "Guest Relations", DepartmentType.Hospitality),
            ("FNB", "Dietary & Food Service", DepartmentType.Hospitality),
            ("HK", "Housekeeping", DepartmentType.Hospitality),
        };
        foreach (var d in depts) db.Departments.Add(new Department { Code = d.Code, Name = d.Name, Type = d.Type });
        await db.SaveChangesAsync();
        var dep = await db.Departments.ToDictionaryAsync(d => d.Code, d => d.Id);

        var docs = new (string Code, string Name, string Qual, string Spec, string Dept, decimal Fee, decimal Fu)[]
        {
            ("D001", "Anil Kumar", "MBBS, MD", "General Physician", "GM", 300, 150),
            ("D002", "Fathima Rahman", "MBBS, DCH, MD", "Paediatrician", "PED", 400, 200),
            ("D003", "Sreelakshmi Nair", "MBBS, MS (OBG)", "Gynaecologist", "OBG", 500, 250),
            ("D004", "Joseph Mathew", "MBBS, MS (Ortho)", "Orthopaedic Surgeon", "ORT", 500, 250),
            ("D005", "Rajesh Menon", "MBBS, MD, DM (Cardio)", "Cardiologist", "CAR", 700, 350),
            ("D006", "Ayesha Siddiqui", "MBBS, MS (ENT)", "ENT Surgeon", "ENT", 400, 200),
            ("D007", "Vivek Varma", "MBBS, MD (Derm)", "Dermatologist", "DER", 450, 200),
            ("D008", "Casualty Medical Officer", "MBBS", "Emergency Physician", "ER", 300, 150),
        };
        foreach (var d in docs)
        {
            var doc = new Doctor
            {
                Code = d.Code, FullName = d.Name, Qualification = d.Qual, Specialization = d.Spec,
                DepartmentId = dep[d.Dept], ConsultationFee = d.Fee, FollowUpFee = d.Fu,
                RegistrationNo = $"TCMC-{40000 + int.Parse(d.Code[1..])}"
            };
            foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
            {
                doc.Schedules.Add(new DoctorSchedule { DayOfWeek = day, StartTime = new(9, 0), EndTime = new(13, 0), SlotMinutes = 10, MaxPatients = 24, Room = $"OP-{d.Code[1..]}" });
                if (d.Dept is "GM" or "PED" or "ER")
                    doc.Schedules.Add(new DoctorSchedule { DayOfWeek = day, StartTime = new(16, 0), EndTime = new(19, 0), SlotMinutes = 10, MaxPatients = 18, Room = $"OP-{d.Code[1..]}" });
            }
            db.Doctors.Add(doc);
        }

        var services = new (string Code, string Name, ServiceCategory Cat, string? Dept, decimal Rate, decimal Tax)[]
        {
            ("REG", "Registration Fee", ServiceCategory.Miscellaneous, "FO", 50, 0),
            ("CARD", "Patient ID Card (Smart Card)", ServiceCategory.Miscellaneous, "FO", 100, 18),
            ("DRS-S", "Dressing - Small", ServiceCategory.Procedure, "NUR", 150, 0),
            ("DRS-L", "Dressing - Large", ServiceCategory.Procedure, "NUR", 350, 0),
            ("INJ-IM", "Injection Charges (IM/IV)", ServiceCategory.Nursing, "NUR", 50, 0),
            ("NEB", "Nebulization", ServiceCategory.Procedure, "NUR", 150, 0),
            ("ECG", "ECG", ServiceCategory.Procedure, "CAR", 250, 0),
            ("ECHO", "2D Echocardiogram", ServiceCategory.Procedure, "CAR", 1800, 0),
            ("TMT", "Treadmill Test (TMT)", ServiceCategory.Procedure, "CAR", 2000, 0),
            ("SUT", "Suturing (per wound)", ServiceCategory.Procedure, "ER", 500, 0),
            ("POP", "Plaster of Paris Application", ServiceCategory.Procedure, "ORT", 900, 0),
            ("CBC", "Complete Blood Count", ServiceCategory.Laboratory, "LAB", 300, 0),
            ("FBS", "Blood Sugar - Fasting", ServiceCategory.Laboratory, "LAB", 80, 0),
            ("PPBS", "Blood Sugar - Post Prandial", ServiceCategory.Laboratory, "LAB", 80, 0),
            ("LFT", "Liver Function Test", ServiceCategory.Laboratory, "LAB", 650, 0),
            ("RFT", "Renal Function Test", ServiceCategory.Laboratory, "LAB", 600, 0),
            ("LIPID", "Lipid Profile", ServiceCategory.Laboratory, "LAB", 550, 0),
            ("TFT", "Thyroid Profile (T3, T4, TSH)", ServiceCategory.Laboratory, "LAB", 600, 0),
            ("HBA1C", "HbA1c", ServiceCategory.Laboratory, "LAB", 500, 0),
            ("URINE", "Urine Routine", ServiceCategory.Laboratory, "LAB", 150, 0),
            ("XR-CH", "X-Ray Chest PA", ServiceCategory.Radiology, "RAD", 400, 0),
            ("XR-LS", "X-Ray Lumbar Spine AP/Lat", ServiceCategory.Radiology, "RAD", 600, 0),
            ("USG-AB", "USG Abdomen & Pelvis", ServiceCategory.Radiology, "RAD", 1200, 0),
            ("CT-BR", "CT Brain (Plain)", ServiceCategory.Radiology, "RAD", 2800, 0),
            ("MRI-BR", "MRI Brain (Plain)", ServiceCategory.Radiology, "RAD", 6500, 0),
            ("PHYSIO", "Physiotherapy Session", ServiceCategory.Procedure, "PHY", 400, 0),
            ("HC-BASIC", "Master Health Check-up - Basic", ServiceCategory.Package, null, 2500, 0),
            ("HC-EXEC", "Executive Health Check-up", ServiceCategory.Package, null, 6000, 0),
            ("AMB", "Ambulance Service (within 10 km)", ServiceCategory.Miscellaneous, "ER", 800, 0),
            ("GR-VIP", "VIP Lounge & Concierge", ServiceCategory.Hospitality, "GR", 1000, 18),
            ("FNB-MEAL", "Patient Attendant Meal", ServiceCategory.Hospitality, "FNB", 150, 5),
            ("FNB-DIET", "Special Diet Meal (Dietitian)", ServiceCategory.Hospitality, "FNB", 250, 5),
            ("GR-PICK", "Airport / Station Pick-up", ServiceCategory.Hospitality, "GR", 1200, 18),
        };
        foreach (var s in services)
            db.ServiceItems.Add(new ServiceItem
            {
                Code = s.Code, Name = s.Name, Category = s.Cat, DepartmentId = s.Dept == null ? null : dep[s.Dept],
                Rate = s.Rate, TaxPercent = s.Tax, DiscountAllowed = s.Cat != ServiceCategory.Hospitality
            });
        await db.SaveChangesAsync();

        // Corporate tariff example: lab tests 15% cheaper.
        var corp = await db.PatientCategories.FirstAsync(c => c.Code == "CORP");
        foreach (var s in await db.ServiceItems.Where(s => s.Category == ServiceCategory.Laboratory).ToListAsync())
            db.ServiceTariffs.Add(new ServiceTariff { ServiceItemId = s.Id, PatientCategoryId = corp.Id, Rate = Math.Round(s.Rate * 0.85m) });

        var staff = new (string User, string Name, string Role, string? Dept)[]
        {
            ("manager", "Hospital Manager", Roles.Manager, "BIL"),
            ("reception", "Front Office Executive", Roles.Receptionist, "FO"),
            ("nurse", "OP Staff Nurse", Roles.Nurse, "NUR"),
            ("cashier", "Billing Cashier", Roles.Cashier, "BIL"),
            ("accounts", "Accountant", Roles.Accountant, "BIL"),
            ("dr.anil", "Dr. Anil Kumar", Roles.Doctor, "GM"),
            ("dr.fathima", "Dr. Fathima Rahman", Roles.Doctor, "PED"),
        };
        foreach (var s in staff)
            db.Users.Add(new AppUser
            {
                Username = s.User, FullName = s.Name, Role = s.Role, DepartmentId = s.Dept == null ? null : dep[s.Dept],
                PasswordHash = Hash("Demo@123")
            });
        await db.SaveChangesAsync();

        var users = await db.Users.ToDictionaryAsync(u => u.Username, u => u.Id);
        (await db.Doctors.FirstAsync(d => d.Code == "D001")).UserId = users["dr.anil"];
        (await db.Doctors.FirstAsync(d => d.Code == "D002")).UserId = users["dr.fathima"];
        await db.SaveChangesAsync();
    }
}
