using MediVista.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public static partial class DataSeeder
{
    /// <summary>A starter drug list for prescriptions. Added only when the drug master is empty; edit it in Masters.</summary>
    public static async Task SeedDrugMasterAsync(AppDbContext db)
    {
        if (await db.Drugs.AnyAsync()) return;
        // name, generic, form, strength, dose, frequency, duration, route
        var list = new (string, string, string, string, string, string, string, string)[]
        {
            ("Paracetamol 500", "Paracetamol", "Tablet", "500 mg", "1 tab", "1-1-1", "3 days", "Oral"),
            ("Paracetamol 650", "Paracetamol", "Tablet", "650 mg", "1 tab", "1-0-1", "3 days", "Oral"),
            ("Paracetamol Syrup", "Paracetamol", "Syrup", "250 mg/5 ml", "5 ml", "SOS", "3 days", "Oral"),
            ("Ibuprofen 400", "Ibuprofen", "Tablet", "400 mg", "1 tab", "1-0-1 after food", "3 days", "Oral"),
            ("Diclofenac 50", "Diclofenac", "Tablet", "50 mg", "1 tab", "1-0-1 after food", "3 days", "Oral"),
            ("Amoxicillin 500", "Amoxicillin", "Capsule", "500 mg", "1 cap", "1-1-1", "5 days", "Oral"),
            ("Amoxicillin + Clavulanate 625", "Amoxicillin + Clavulanic acid", "Tablet", "625 mg", "1 tab", "1-0-1", "5 days", "Oral"),
            ("Azithromycin 500", "Azithromycin", "Tablet", "500 mg", "1 tab", "1-0-0", "3 days", "Oral"),
            ("Cefixime 200", "Cefixime", "Tablet", "200 mg", "1 tab", "1-0-1", "5 days", "Oral"),
            ("Ciprofloxacin 500", "Ciprofloxacin", "Tablet", "500 mg", "1 tab", "1-0-1", "5 days", "Oral"),
            ("Metronidazole 400", "Metronidazole", "Tablet", "400 mg", "1 tab", "1-1-1", "5 days", "Oral"),
            ("Doxycycline 100", "Doxycycline", "Capsule", "100 mg", "1 cap", "1-0-1", "7 days", "Oral"),
            ("Cetirizine 10", "Cetirizine", "Tablet", "10 mg", "1 tab", "0-0-1", "5 days", "Oral"),
            ("Levocetirizine 5", "Levocetirizine", "Tablet", "5 mg", "1 tab", "0-0-1", "5 days", "Oral"),
            ("Montelukast + Levocetirizine", "Montelukast + Levocetirizine", "Tablet", "10/5 mg", "1 tab", "0-0-1", "10 days", "Oral"),
            ("Pantoprazole 40", "Pantoprazole", "Tablet", "40 mg", "1 tab", "1-0-0 before food", "14 days", "Oral"),
            ("Omeprazole 20", "Omeprazole", "Capsule", "20 mg", "1 cap", "1-0-0 before food", "14 days", "Oral"),
            ("Ondansetron 4", "Ondansetron", "Tablet", "4 mg", "1 tab", "SOS", "3 days", "Oral"),
            ("Domperidone 10", "Domperidone", "Tablet", "10 mg", "1 tab", "1-1-1 before food", "3 days", "Oral"),
            ("ORS", "Oral rehydration salts", "Sachet", "21 g", "1 sachet in 1 L water", "after each loose stool", "3 days", "Oral"),
            ("Metformin 500", "Metformin", "Tablet", "500 mg", "1 tab", "1-0-1 after food", "30 days", "Oral"),
            ("Glimepiride 1", "Glimepiride", "Tablet", "1 mg", "1 tab", "1-0-0 before food", "30 days", "Oral"),
            ("Amlodipine 5", "Amlodipine", "Tablet", "5 mg", "1 tab", "1-0-0", "30 days", "Oral"),
            ("Telmisartan 40", "Telmisartan", "Tablet", "40 mg", "1 tab", "1-0-0", "30 days", "Oral"),
            ("Atorvastatin 10", "Atorvastatin", "Tablet", "10 mg", "1 tab", "0-0-1", "30 days", "Oral"),
            ("Aspirin 75", "Aspirin", "Tablet", "75 mg", "1 tab", "0-1-0 after food", "30 days", "Oral"),
            ("Thyroxine 50", "Levothyroxine", "Tablet", "50 mcg", "1 tab", "1-0-0 empty stomach", "30 days", "Oral"),
            ("Salbutamol Inhaler", "Salbutamol", "Inhaler", "100 mcg/puff", "2 puffs", "SOS", "30 days", "Inhalation"),
            ("Budesonide + Formoterol Inhaler", "Budesonide + Formoterol", "Inhaler", "200/6 mcg", "2 puffs", "1-0-1", "30 days", "Inhalation"),
            ("Ferrous sulphate + Folic acid", "Iron + Folic acid", "Tablet", "", "1 tab", "0-1-0", "30 days", "Oral"),
            ("Calcium + Vitamin D3", "Calcium carbonate + Cholecalciferol", "Tablet", "500 mg/250 IU", "1 tab", "0-1-0", "30 days", "Oral"),
            ("Vitamin B-complex", "Vitamin B-complex", "Capsule", "", "1 cap", "0-1-0", "15 days", "Oral"),
            ("Prednisolone 10", "Prednisolone", "Tablet", "10 mg", "1 tab", "1-0-0", "5 days", "Oral"),
            ("Mupirocin Ointment", "Mupirocin", "Ointment", "2%", "local application", "1-0-1", "7 days", "Topical"),
            ("Clotrimazole Cream", "Clotrimazole", "Cream", "1%", "local application", "1-0-1", "14 days", "Topical"),
            ("Ciprofloxacin Eye Drops", "Ciprofloxacin", "Eye drops", "0.3%", "1 drop", "1-1-1-1", "5 days", "Eye"),
        };
        foreach (var (n, g, f, s, dose, freq, dur, route) in list)
            db.Drugs.Add(new Drug
            {
                Name = n, GenericName = g, Form = f, Strength = string.IsNullOrEmpty(s) ? null : s, DefaultDose = dose,
                DefaultFrequency = freq, DefaultDuration = dur, Route = route, CreatedBy = "system",
                Unit = UnitFor(f), GstPercent = 12, Schedule = ScheduleFor(n), ReorderLevel = f is "Tablet" or "Capsule" ? 100 : 10
            });
        await db.SaveChangesAsync();
    }
}
