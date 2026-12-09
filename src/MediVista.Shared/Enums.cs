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

    public static readonly string[] All =
        { Admin, Manager, Receptionist, Nurse, Doctor, Cashier, Accountant };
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
        [PatientRead] = new[] { Roles.Admin, Roles.Manager, Roles.Receptionist, Roles.Nurse, Roles.Doctor, Roles.Cashier, Roles.Accountant },
    };

    public static bool Allows(string policy, string? role) =>
        role != null && Map.TryGetValue(policy, out var roles) && roles.Contains(role);
}
