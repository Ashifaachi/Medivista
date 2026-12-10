using MediVista.Core.Entities;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    /// <summary>
    /// Pharmacy basics: the main pharmacy and central store, pharmacy details on the starter drug list,
    /// and common consumables. Safe to run every start; each part runs only once.
    /// </summary>
    public static async Task SeedPharmacyEssentialsAsync(AppDbContext db)
    {
        if (!await db.Stores.AnyAsync())
        {
            db.Stores.AddRange(
                new Store { Code = "PHARM", Name = "Main Pharmacy", Type = StoreType.Pharmacy, CreatedBy = "system" },
                new Store { Code = "CSTORE", Name = "Central Store", Type = StoreType.CentralStore, CreatedBy = "system" });
        }

        // Drugs added before Phase 3 have no unit yet: fill unit, GST and schedule once.
        var old = await db.Drugs.Where(d => d.Unit == "").ToListAsync();
        foreach (var d in old)
        {
            d.Unit = UnitFor(d.Form);
            d.GstPercent = 12;
            d.Schedule = ScheduleFor(d.Name);
            d.ReorderLevel = d.Form is "Tablet" or "Capsule" ? 100 : 10;
        }

        if (!await db.Drugs.AnyAsync(d => d.IsConsumable))
        {
            var items = new (string Name, string Unit, decimal Gst, decimal Reorder)[]
            {
                ("Disposable Syringe 5 ml", "Piece", 12, 100),
                ("Disposable Syringe 2 ml", "Piece", 12, 100),
                ("IV Cannula 20G", "Piece", 12, 50),
                ("IV Infusion Set", "Piece", 12, 50),
                ("Examination Gloves (pair)", "Pair", 12, 200),
                ("Sterile Gauze Swab", "Packet", 12, 50),
                ("Cotton Roll 100 g", "Roll", 12, 20),
                ("Normal Saline 500 ml", "Bottle", 12, 50),
                ("Adhesive Plaster Roll", "Roll", 12, 20),
            };
            foreach (var c in items)
                if (!await db.Drugs.AnyAsync(d => d.Name == c.Name))
                    db.Drugs.Add(new Drug
                    {
                        Name = c.Name, Unit = c.Unit, GstPercent = c.Gst, ReorderLevel = c.Reorder, IsConsumable = true,
                        Form = c.Unit == "Bottle" ? "IV fluid" : "Consumable", CreatedBy = "system"
                    });
        }
        await db.SaveChangesAsync();
    }

    private static string UnitFor(string? form) => form switch
    {
        "Tablet" => "Tablet", "Capsule" => "Capsule", "Syrup" => "Bottle", "Eye drops" => "Bottle",
        "Inhaler" => "Inhaler", "Ointment" or "Cream" => "Tube", "Sachet" => "Sachet", "Injection" => "Vial",
        _ => "Unit"
    };

    /// <summary>Starter values only — the pharmacist should check each drug in Masters.</summary>
    private static DrugSchedule ScheduleFor(string name)
    {
        string[] otc = { "Paracetamol", "ORS", "Calcium", "Vitamin", "Ferrous", "Cetirizine", "Clotrimazole" };
        string[] h1 = { "Cefixime", "Alprazolam", "Tramadol", "Zolpidem" };
        if (h1.Any(x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase))) return DrugSchedule.H1;
        if (otc.Any(x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase))) return DrugSchedule.None;
        return DrugSchedule.H;
    }

    /// <summary>Demo pharmacy: logins, a ward store, vendors and opening stock (demo databases only).</summary>
    public static async Task SeedDemoPhase3Async(AppDbContext db)
    {
        var staff = new (string User, string Name, string Role)[]
        {
            ("pharmacist", "Pharmacist", Roles.Pharmacist),
            ("store", "Store Keeper", Roles.StoreKeeper),
        };
        foreach (var s in staff)
            if (!await db.Users.AnyAsync(u => u.Username == s.User))
                db.Users.Add(new AppUser { Username = s.User, FullName = s.Name, Role = s.Role, PasswordHash = Hash("Demo@123") });

        if (!await db.Stores.AnyAsync(s => s.Code == "WARD-OPD"))
            db.Stores.Add(new Store { Code = "WARD-OPD", Name = "OPD / Casualty Store", Type = StoreType.SubStore, CreatedBy = "system" });
        if (!await db.Vendors.AnyAsync())
            db.Vendors.AddRange(
                new Vendor { Code = "V001", Name = "Malabar Pharma Distributors", Gstin = "32AABCM1234F1Z5", DrugLicenseNo = "KL-KZD-20B-1234", Phone = "0495 2700000", CreditDays = 30, CreatedBy = "system" },
                new Vendor { Code = "V002", Name = "Kerala Surgicals", Gstin = "32AAFCK5678K1Z2", Phone = "0484 2300000", CreditDays = 15, CreatedBy = "system" });
        await db.SaveChangesAsync();

        if (await db.DrugBatches.AnyAsync()) return;
        var pharmacy = await db.Stores.FirstAsync(s => s.Code == "PHARM");
        var central = await db.Stores.FirstAsync(s => s.Code == "CSTORE");
        var vendor = await db.Vendors.OrderBy(v => v.Id).FirstAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        DateOnly Exp(int months) { var d = today.AddMonths(months); return new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month)); }
        var rnd = new Random(7);
        var n = 0;
        foreach (var d in await db.Drugs.Where(x => x.IsActive).OrderBy(x => x.Id).ToListAsync())
        {
            n++;
            var countable = d.Unit is "Tablet" or "Capsule" or "Piece" or "Pair" or "Sachet";
            var cost = countable ? Math.Round((decimal)(rnd.NextDouble() * 8 + 1), 2) : Math.Round((decimal)(rnd.NextDouble() * 120 + 30), 2);
            var mrp = Math.Round(cost * (1 + d.GstPercent / 100m) * 1.25m, 2);
            var qty = countable ? 300 : 40;
            var store = d.IsConsumable ? central : pharmacy;
            void Add(Store s, string batch, DateOnly exp, decimal q)
            {
                var b = new DrugBatch
                {
                    StoreId = s.Id, DrugId = d.Id, BatchNo = batch, ExpiryDate = exp, PurchaseRate = cost, Mrp = mrp,
                    GstPercent = d.GstPercent, Quantity = q, VendorId = vendor.Id, CreatedBy = "system"
                };
                db.DrugBatches.Add(b);
                db.StockMovements.Add(new StockMovement
                {
                    At = DateTime.UtcNow, Username = "system", StoreId = s.Id, DrugBatch = b, Type = StockMovementType.Receipt,
                    Quantity = q, BalanceAfter = q, RefNo = "OPENING", Remarks = "Opening stock (demo)"
                });
            }
            Add(store, $"B{n:D3}A", Exp(18 + n % 12), qty);
            if (n % 5 == 0) Add(store, $"B{n:D3}N", Exp(2), countable ? 40 : 5);       // expiring soon → alert
            if (n % 11 == 0) Add(store, $"B{n:D3}X", Exp(-1), countable ? 20 : 2);     // already expired → write off
            if (d.IsConsumable) Add(pharmacy, $"B{n:D3}A", Exp(18 + n % 12), qty / 3); // some at the pharmacy too
        }
        await db.SaveChangesAsync();
    }
}
