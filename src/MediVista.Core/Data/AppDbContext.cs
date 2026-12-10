using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MediVista.Core.Data;

public class AppDbContext : DbContext
{
    private readonly ICurrentUser? _user;
    private readonly IClock? _clock;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser? user = null, IClock? clock = null)
        : base(options)
    {
        _user = user;
        _clock = clock;
    }

    public DbSet<HospitalSetting> HospitalSettings => Set<HospitalSetting>();
    public DbSet<IpPackage> IpPackages => Set<IpPackage>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<PatientCategory> PatientCategories => Set<PatientCategory>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorSchedule> DoctorSchedules => Set<DoctorSchedule>();
    public DbSet<DoctorLeave> DoctorLeaves => Set<DoctorLeave>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<OpVisit> OpVisits => Set<OpVisit>();
    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<ServiceTariff> ServiceTariffs => Set<ServiceTariff>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillItem> BillItems => Set<BillItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LabParameter> LabParameters => Set<LabParameter>();
    public DbSet<LabReferenceRange> LabReferenceRanges => Set<LabReferenceRange>();
    public DbSet<InvestigationOrder> InvestigationOrders => Set<InvestigationOrder>();
    public DbSet<InvestigationOrderItem> InvestigationOrderItems => Set<InvestigationOrderItem>();
    public DbSet<LabResult> LabResults => Set<LabResult>();
    public DbSet<RadiologyTemplate> RadiologyTemplates => Set<RadiologyTemplate>();
    public DbSet<PatientAllergy> PatientAllergies => Set<PatientAllergy>();
    public DbSet<PatientProblem> PatientProblems => Set<PatientProblem>();
    public DbSet<Drug> Drugs => Set<Drug>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<PrescriptionTemplate> PrescriptionTemplates => Set<PrescriptionTemplate>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<DrugBatch> DrugBatches => Set<DrugBatch>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<Grn> Grns => Set<Grn>();
    public DbSet<GrnItem> GrnItems => Set<GrnItem>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<Indent> Indents => Set<Indent>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<BedCategory> BedCategories => Set<BedCategory>();
    public DbSet<Ward> Wards => Set<Ward>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<Admission> Admissions => Set<Admission>();
    public DbSet<BedStay> BedStays => Set<BedStay>();
    public DbSet<IpCharge> IpCharges => Set<IpCharge>();
    public DbSet<DischargeSummary> DischargeSummaries => Set<DischargeSummary>();
    public DbSet<IpVital> IpVitals => Set<IpVital>();
    public DbSet<IpNote> IpNotes => Set<IpNote>();
    public DbSet<IpMedicationOrder> IpMedicationOrders => Set<IpMedicationOrder>();
    public DbSet<IpMedicationDose> IpMedicationDoses => Set<IpMedicationDose>();
    public DbSet<OperationTheatre> OperationTheatres => Set<OperationTheatre>();
    public DbSet<Surgery> Surgeries => Set<Surgery>();
    public DbSet<EmergencyVisit> EmergencyVisits => Set<EmergencyVisit>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(14, 2);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Department>().HasIndex(x => x.Code).IsUnique();
        m.Entity<PatientAllergy>().HasIndex(x => x.PatientId);
        m.Entity<PatientAllergy>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PatientProblem>().HasIndex(x => x.PatientId);
        m.Entity<PatientProblem>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Drug>().HasIndex(x => x.Name).IsUnique();
        m.Entity<PrescriptionItem>().HasIndex(x => x.OpVisitId);
        m.Entity<PrescriptionTemplate>().HasIndex(x => x.DoctorId);
        m.Entity<PrescriptionTemplate>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Cascade);
        m.Entity<PrescriptionItem>().HasOne(x => x.OpVisit).WithMany().OnDelete(DeleteBehavior.Cascade);
        m.Entity<PrescriptionItem>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.SetNull);
        m.Entity<AppUser>().HasIndex(x => x.Username).IsUnique();
        m.Entity<PatientCategory>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Doctor>().HasIndex(x => x.Code).IsUnique();
        m.Entity<IpPackage>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Doctor>().HasIndex(x => x.UserId).IsUnique();
        m.Entity<Doctor>().HasMany(x => x.Schedules).WithOne().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);

        m.Entity<Patient>().HasIndex(x => x.Uhid).IsUnique();
        m.Entity<Patient>().HasIndex(x => x.Phone);
        m.Entity<Patient>().HasIndex(x => new { x.FirstName, x.LastName });
        m.Entity<Patient>().HasOne(x => x.PatientCategory).WithMany().OnDelete(DeleteBehavior.Restrict);

        m.Entity<Appointment>().HasIndex(x => x.AppointmentNo).IsUnique();
        m.Entity<Appointment>().HasIndex(x => new { x.DoctorId, x.Date, x.SlotTime });

        m.Entity<OpVisit>().HasIndex(x => x.VisitNo).IsUnique();
        m.Entity<OpVisit>().HasIndex(x => new { x.DoctorId, x.VisitDate, x.TokenNo }).IsUnique();
        m.Entity<OpVisit>().HasIndex(x => new { x.PatientId, x.VisitDate });
        m.Entity<OpVisit>().HasOne(x => x.Bill).WithMany().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.SetNull);
        m.Entity<OpVisit>().HasOne(x => x.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<OpVisit>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<OpVisit>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);

        m.Entity<ServiceItem>().HasIndex(x => x.Code).IsUnique();
        m.Entity<ServiceItem>().HasMany(x => x.Tariffs).WithOne().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<ServiceTariff>().HasIndex(x => new { x.ServiceItemId, x.PatientCategoryId }).IsUnique();

        m.Entity<Bill>().HasIndex(x => x.BillNo).IsUnique();
        m.Entity<Bill>().HasIndex(x => x.BillDate);
        m.Entity<Bill>().HasOne(x => x.OpVisit).WithMany().HasForeignKey(x => x.OpVisitId).OnDelete(DeleteBehavior.SetNull);
        m.Entity<Bill>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Bill>().HasOne(x => x.PatientCategory).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Bill>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<Bill>().HasMany(x => x.Payments).WithOne(x => x.Bill).HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Bill>().Ignore(x => x.Balance);

        m.Entity<Payment>().HasIndex(x => x.ReceiptNo).IsUnique();
        m.Entity<Payment>().HasIndex(x => x.ReceivedAt);
        m.Entity<Payment>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);

        m.Entity<AuditLog>().HasIndex(x => x.Timestamp);

        // ---- Investigations
        m.Entity<ServiceItem>().HasMany(x => x.LabParameters).WithOne(x => x.ServiceItem)
            .HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<LabParameter>().HasIndex(x => new { x.ServiceItemId, x.SortOrder });
        m.Entity<LabParameter>().HasMany(x => x.Ranges).WithOne().HasForeignKey(x => x.LabParameterId).OnDelete(DeleteBehavior.Cascade);

        m.Entity<InvestigationOrder>().HasIndex(x => x.OrderNo).IsUnique();
        m.Entity<InvestigationOrder>().HasIndex(x => x.SampleNo).IsUnique();
        m.Entity<InvestigationOrder>().HasIndex(x => new { x.PatientId, x.OrderedAt });
        m.Entity<InvestigationOrder>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<InvestigationOrder>().HasOne(x => x.OpVisit).WithMany().OnDelete(DeleteBehavior.SetNull);
        m.Entity<InvestigationOrder>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<InvestigationOrder>().HasMany(x => x.Items).WithOne(x => x.Order).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);

        m.Entity<InvestigationOrderItem>().HasIndex(x => x.Status);
        m.Entity<InvestigationOrderItem>().HasIndex(x => x.BillItemId);
        m.Entity<InvestigationOrderItem>().HasOne(x => x.ServiceItem).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<InvestigationOrderItem>().HasOne(x => x.Bill).WithMany().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.SetNull);
        m.Entity<InvestigationOrderItem>().HasOne<BillItem>().WithMany().HasForeignKey(x => x.BillItemId).OnDelete(DeleteBehavior.SetNull);
        m.Entity<InvestigationOrderItem>().HasMany(x => x.Results).WithOne().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Cascade);

        m.Entity<LabResult>().HasIndex(x => new { x.OrderItemId, x.LabParameterId }).IsUnique();
        m.Entity<LabResult>().HasOne(x => x.LabParameter).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Patient>().Ignore(x => x.FullName);

        // ---- Pharmacy and inventory
        m.Entity<Store>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Vendor>().HasIndex(x => x.Code).IsUnique();
        m.Entity<DrugBatch>().HasIndex(x => new { x.StoreId, x.DrugId, x.BatchNo }).IsUnique();
        m.Entity<DrugBatch>().HasIndex(x => x.ExpiryDate);
        m.Entity<DrugBatch>().HasOne(x => x.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<DrugBatch>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<DrugBatch>().Property(x => x.Quantity).HasPrecision(14, 3);
        m.Entity<DrugBatch>().Property(x => x.PurchaseRate).HasPrecision(14, 4);
        m.Entity<StockMovement>().HasIndex(x => new { x.DrugBatchId, x.At });
        m.Entity<StockMovement>().HasIndex(x => x.At);
        m.Entity<StockMovement>().HasOne(x => x.DrugBatch).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<StockMovement>().Property(x => x.Quantity).HasPrecision(14, 3);
        m.Entity<StockMovement>().Property(x => x.BalanceAfter).HasPrecision(14, 3);
        m.Entity<PurchaseOrder>().HasIndex(x => x.PoNo).IsUnique();
        m.Entity<PurchaseOrder>().HasOne(x => x.Vendor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseOrder>().HasOne(x => x.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseOrder>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<PurchaseOrderItem>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseOrderItem>().Property(x => x.Rate).HasPrecision(14, 4);
        m.Entity<Grn>().HasIndex(x => x.GrnNo).IsUnique();
        m.Entity<Grn>().HasIndex(x => new { x.VendorId, x.InvoiceNo }).IsUnique();
        m.Entity<Grn>().HasOne(x => x.Vendor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Grn>().HasOne(x => x.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Grn>().HasOne(x => x.PurchaseOrder).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Grn>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.GrnId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<GrnItem>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<GrnItem>().Property(x => x.PurchaseRate).HasPrecision(14, 4);
        m.Entity<StockTransfer>().HasIndex(x => x.TransferNo).IsUnique();
        m.Entity<StockTransfer>().HasOne(x => x.FromStore).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<StockTransfer>().HasOne(x => x.ToStore).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<StockTransfer>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.StockTransferId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<StockTransferItem>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<StockTransferItem>().Property(x => x.PurchaseRate).HasPrecision(14, 4);
        m.Entity<Indent>().HasIndex(x => x.IndentNo).IsUnique();
        m.Entity<Indent>().HasOne(x => x.FromStore).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Indent>().HasOne(x => x.ToStore).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Indent>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.IndentId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<IndentItem>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<StockAdjustment>().HasIndex(x => x.AdjustmentNo).IsUnique();
        m.Entity<PurchaseReturn>().HasIndex(x => x.ReturnNo).IsUnique();
        m.Entity<BedCategory>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Ward>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Ward>().HasOne(x => x.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Ward>().HasMany(x => x.Beds).WithOne(x => x.Ward).HasForeignKey(x => x.WardId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Bed>().HasIndex(x => new { x.WardId, x.BedNo }).IsUnique();
        m.Entity<Bed>().HasOne(x => x.BedCategory).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Admission>().HasIndex(x => x.IpNo).IsUnique();
        m.Entity<Admission>().HasIndex(x => new { x.PatientId, x.Status });
        m.Entity<Admission>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Admission>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Admission>().HasOne(x => x.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Admission>().HasOne(x => x.Bed).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Admission>().HasMany(x => x.Stays).WithOne().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<Admission>().HasMany(x => x.Charges).WithOne().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Cascade);
        // only one patient per occupied bed, only one open admission per patient
        m.Entity<Admission>().HasIndex(x => x.BedId).IsUnique().HasFilter("\"Status\" IN (0, 1)").HasDatabaseName("IX_Admissions_OpenBed");
        m.Entity<Admission>().HasIndex(x => x.PatientId).IsUnique().HasFilter("\"Status\" IN (0, 1)").HasDatabaseName("IX_Admissions_OpenPatient");
        m.Entity<BedStay>().HasOne(x => x.Bed).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<BedStay>().HasOne(x => x.BedCategory).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpCharge>().HasOne(x => x.ServiceItem).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpCharge>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpCharge>().Property(x => x.Quantity).HasPrecision(14, 3);
        m.Entity<DischargeSummary>().HasIndex(x => x.AdmissionId).IsUnique();
        m.Entity<DischargeSummary>().HasOne(x => x.Admission).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<DischargeSummary>().HasMany(x => x.Medications).WithOne().HasForeignKey(x => x.DischargeSummaryId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<DischargeMedication>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpVital>().HasIndex(x => new { x.AdmissionId, x.RecordedAt });
        m.Entity<IpVital>().HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpNote>().HasIndex(x => new { x.AdmissionId, x.NotedAt });
        m.Entity<IpNote>().HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpMedicationOrder>().HasIndex(x => new { x.AdmissionId, x.Status });
        m.Entity<IpMedicationOrder>().HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpMedicationOrder>().HasOne(x => x.Drug).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpMedicationOrder>().HasMany(x => x.Doses).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<IpMedicationDose>().HasIndex(x => new { x.AdmissionId, x.GivenAt });
        m.Entity<OperationTheatre>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Surgery>().HasIndex(x => x.SurgeryNo).IsUnique();
        m.Entity<Surgery>().HasIndex(x => new { x.TheatreId, x.ScheduledAt });
        m.Entity<Surgery>().HasOne(x => x.Admission).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Surgery>().HasOne(x => x.Theatre).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Surgery>().HasOne(x => x.ProcedureService).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Surgery>().HasOne(x => x.Surgeon).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Surgery>().HasOne(x => x.Anaesthetist).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<Surgery>().HasMany(x => x.Implants).WithOne().HasForeignKey(x => x.SurgeryId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<SurgeryImplant>().Property(x => x.Quantity).HasPrecision(14, 3);
        m.Entity<EmergencyVisit>().HasIndex(x => x.CasualtyNo).IsUnique();
        m.Entity<EmergencyVisit>().HasIndex(x => x.MlcNo).IsUnique().HasFilter("\"MlcNo\" IS NOT NULL");
        m.Entity<EmergencyVisit>().HasIndex(x => new { x.Status, x.ArrivedAt });
        m.Entity<EmergencyVisit>().HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<EmergencyVisit>().HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<EmergencyVisit>().HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseReturn>().HasOne(x => x.Vendor).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseReturn>().HasOne(x => x.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseReturn>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PurchaseReturnId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<PurchaseReturnItem>().HasOne(x => x.DrugBatch).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<PurchaseReturnItem>().Property(x => x.Rate).HasPrecision(14, 4);
        m.Entity<PurchaseReturnItem>().Property(x => x.Quantity).HasPrecision(14, 3);
        m.Entity<StockAdjustment>().HasOne(x => x.DrugBatch).WithMany().OnDelete(DeleteBehavior.Restrict);
        m.Entity<BillItem>().HasOne(x => x.DrugBatch).WithMany().HasForeignKey(x => x.DrugBatchId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Bill>().HasIndex(x => x.StoreId);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = _clock?.UtcNow ?? DateTime.UtcNow;
        var who = _user?.Username;
        foreach (var e in ChangeTracker.Entries<Entity>())
        {
            if (e.State == EntityState.Added)
            {
                e.Entity.CreatedAt = now;
                e.Entity.CreatedBy ??= who;
            }
            else if (e.State == EntityState.Modified)
            {
                e.Entity.UpdatedAt = now;
                e.Entity.UpdatedBy = who;
            }
        }
        return base.SaveChangesAsync(ct);
    }
}
