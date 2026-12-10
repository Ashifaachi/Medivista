namespace MediVista.Shared;

public enum Gender { Male, Female, Other }

public enum DepartmentType { Clinical, Diagnostic, Support, Administrative, Hospitality }

public enum AppointmentStatus { Booked, CheckedIn, Completed, Cancelled, NoShow }

public enum AppointmentSource { WalkIn, Phone, Online, Referral }

public enum VisitType { New, FollowUp, FreeFollowUp, Emergency }

public enum VisitStatus { Waiting, VitalsDone, InConsultation, Completed, Cancelled }

public enum ServiceCategory
{
    Consultation, Procedure, Laboratory, Radiology, Room, Nursing,
    Pharmacy, Hospitality, Package, Miscellaneous
}

public enum BillType { OP, IP, Pharmacy, Hospitality }

public enum BillStatus { Draft, Finalized, Cancelled }

public enum PaymentMode { Cash, Card, UPI, BankTransfer, Cheque, Insurance, Advance }

public enum PaymentType { Receipt, Refund, AdvanceDeposit, AdvanceRefund }

public enum InvestigationType { Laboratory, Radiology }

public enum OrderPriority { Routine, Urgent, Stat }

/// <summary>
/// Life of one ordered test. Lab: Billed -> SampleCollected -> ResultEntered -> Validated.
/// Radiology: Billed -> Performed -> ResultEntered (report drafted) -> Validated (report final).
/// </summary>
public enum OrderItemStatus { Ordered, Billed, SampleCollected, Performed, ResultEntered, Validated, Cancelled }

public enum LabResultType { Numeric, Text, Option }

/// <summary>Flag on a lab result compared with its reference range.</summary>
public enum ResultFlag { None, Low, High, CriticalLow, CriticalHigh, Abnormal }

/// <summary>Staff roles. Each role sees only its own modules.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Receptionist = "Receptionist";
    public const string Nurse = "Nurse";
    public const string Doctor = "Doctor";
    public const string Cashier = "Cashier";
    public const string Accountant = "Accountant";
    public const string LabTechnician = "LabTechnician";
    public const string Radiographer = "Radiographer";
    public const string Pharmacist = "Pharmacist";
    public const string StoreKeeper = "StoreKeeper";

    public static readonly string[] All =
        { Admin, Manager, Receptionist, Nurse, Doctor, Cashier, Accountant, LabTechnician, Radiographer, Pharmacist, StoreKeeper };
}

/// <summary>Named authorization policies shared by the API and the desktop client.</summary>
public static class Policies
{
    public const string Masters = "Masters";           // departments, doctors, services, settings
    public const string Users = "Users";               // staff accounts
    public const string FrontOffice = "FrontOffice";   // registration, appointments, OP visits
    public const string ClinicalQueue = "ClinicalQueue"; // OP queue, vitals
    public const string Consultation = "Consultation"; // doctor notes
    public const string Billing = "Billing";           // bills, payments
    public const string BillApproval = "BillApproval"; // cancel bills, refunds, big discounts
    public const string Reports = "Reports";
    public const string PatientRead = "PatientRead";
    public const string OrderTests = "OrderTests";     // doctors order lab / radiology tests
    public const string Lab = "Lab";                   // sample collection, result entry
    public const string LabValidate = "LabValidate";   // approve lab results (not one's own)
    public const string Radiology = "Radiology";       // mark scans done, draft reports
    public const string RadiologyReport = "RadiologyReport"; // sign radiology reports
    public const string Investigations = "Investigations"; // read results / reports
    public const string ClinicalRecord = "ClinicalRecord"; // allergies and problem list
    public const string Pharmacy = "Pharmacy";         // pharmacy sales and returns
    public const string Inventory = "Inventory";       // vendors, purchase orders, GRN, transfers, indents
    public const string PurchaseApproval = "PurchaseApproval"; // approve POs, stock adjustments
    public const string StockView = "StockView";       // see stock, batches and expiry
    public const string WardStock = "WardStock";       // raise indents, issue consumables to patients
    public const string PharmacyReports = "PharmacyReports";
    public const string InpatientView = "InpatientView"; // bed board, admitted patients, running bill
    public const string Admission = "Admission";       // admit, transfer bed, discharge, bed status
    public const string IpCharges = "IpCharges";       // post services / procedures to an in-patient's account
    public const string OtSchedule = "OtSchedule";
    public const string Emergency = "Emergency";       // casualty registration, triage, disposition, MLC register     // book / cancel operation theatre slots
    public const string DischargeAdvice = "DischargeAdvice"; // doctor advises discharge // pharmacy sales / GST, purchase register, stock value, H1 register

    public static readonly Dictionary<string, string[]> Map = new()
    {
        [Masters] = new[] { Roles.Admin, Roles.Manager },
        [Users] = new[] { Roles.Admin },
        [FrontOffice] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist },
        [ClinicalQueue] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Doctor },
        [Consultation] = new[] { Roles.Admin, Roles.Doctor },
        [Billing] = new[] { Roles.Admin, Roles.Manager, Roles.Cashier, Roles.Receptionist },
        [BillApproval] = new[] { Roles.Admin, Roles.Manager },
        [Reports] = new[] { Roles.Admin, Roles.Manager, Roles.Accountant },
        [PatientRead] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Doctor, Roles.Cashier, Roles.Accountant, Roles.LabTechnician, Roles.Radiographer, Roles.Pharmacist },
        [OrderTests] = new[] { Roles.Admin, Roles.Doctor },
        [Lab] = new[] { Roles.Admin, Roles.Manager, Roles.LabTechnician },
        [LabValidate] = new[] { Roles.Admin, Roles.Doctor, Roles.LabTechnician },
        [Radiology] = new[] { Roles.Admin, Roles.Manager, Roles.Radiographer, Roles.Doctor },
        [RadiologyReport] = new[] { Roles.Admin, Roles.Doctor },
        [ClinicalRecord] = new[] { Roles.Admin, Roles.Doctor, Roles.Nurse },
        [Pharmacy] = new[] { Roles.Admin, Roles.Manager, Roles.Pharmacist },
        [Inventory] = new[] { Roles.Admin, Roles.Manager, Roles.Pharmacist, Roles.StoreKeeper },
        [PurchaseApproval] = new[] { Roles.Admin, Roles.Manager },
        [StockView] = new[] { Roles.Admin, Roles.Manager, Roles.Pharmacist, Roles.StoreKeeper, Roles.Nurse, Roles.Doctor, Roles.Accountant },
        [InpatientView] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Doctor, Roles.Cashier, Roles.Accountant, Roles.Pharmacist },
        [Admission] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist },
        [IpCharges] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Cashier },
        [DischargeAdvice] = new[] { Roles.Admin, Roles.Doctor },
        [Emergency] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Doctor, Roles.Nurse },
        [OtSchedule] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Doctor, Roles.Nurse },
        [PharmacyReports] = new[] { Roles.Admin, Roles.Manager, Roles.Accountant, Roles.Pharmacist },
        [WardStock] = new[] { Roles.Admin, Roles.Manager, Roles.Nurse, Roles.Pharmacist, Roles.StoreKeeper },
        [Investigations] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Doctor, Roles.LabTechnician, Roles.Radiographer },
    };

    public static bool Allows(string policy, string? role) =>
        role != null && Map.TryGetValue(policy, out var roles) && roles.Contains(role);
}

public enum AllergyType { Drug, Food, Other }
public enum AllergySeverity { Mild, Moderate, Severe }

// ---------------- Phase 3: Pharmacy and inventory ----------------

/// <summary>Drugs and Cosmetics Rules schedule. H, H1 and X need a prescription; H1 and X go into the register.</summary>
public enum DrugSchedule { None, H, H1, X }

public enum StoreType { Pharmacy, CentralStore, SubStore }

public enum PurchaseOrderStatus { Draft, Approved, PartlyReceived, Received, Cancelled }

public enum StockMovementType
{
    Receipt, Sale, SaleReturn, TransferOut, TransferIn, Adjustment, PatientIssue, PurchaseReturn
}

public enum IndentStatus { Pending, PartlyIssued, Issued, Rejected, Cancelled }


// ---------------- Phase 4: Inpatient ----------------

public enum BedStatus { Available, Occupied, Cleaning, Blocked }
public enum AdmissionType { Planned, Emergency, DayCare }
public enum AdmissionStatus { Admitted, DischargeAdvised, Discharged, Cancelled }
public enum DischargeType { Normal, OnRequest, LAMA, Referred, Death, Absconded }
public enum IpNoteType { Nursing, DoctorProgress, Handover }
public enum MedOrderStatus { Active, Stopped, Completed }
public enum DoseStatus { Given, Held, Refused, NotAvailable }
public enum SurgeryStatus { Scheduled, InProgress, Completed, Cancelled }
public enum AnaesthesiaType { General, Spinal, Epidural, RegionalBlock, Local, Sedation }
/// <summary>Casualty triage: Red immediate, Orange very urgent (10 min), Yellow urgent (60 min), Green standard, Black dead on arrival.</summary>
public enum TriageLevel { Red, Orange, Yellow, Green, Black }
public enum ArrivalMode { WalkIn, Ambulance, Police, Referred }
public enum ErStatus { Waiting, InTreatment, Closed }
public enum ErDisposition { None, Discharged, Admitted, Referred, LAMA, Death, Absconded }
