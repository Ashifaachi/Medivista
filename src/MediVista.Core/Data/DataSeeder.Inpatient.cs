using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    /// <summary>Starter bed tariff (the hospital changes the rates in Masters). Runs once.</summary>
    public static async Task SeedInpatientEssentialsAsync(AppDbContext db)
    {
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
    }
}
