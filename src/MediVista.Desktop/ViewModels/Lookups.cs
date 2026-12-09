using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Master lists cached for the session (refreshed when masters change).</summary>
public static class Lookups
{
    private static List<DoctorDto>? _doctors;
    private static List<DepartmentDto>? _departments;
    private static List<PatientCategoryDto>? _categories;
    private static List<ServiceItemDto>? _services;

    public static async Task<List<DoctorDto>> Doctors() => _doctors ??= await Session.Api.GetAsync<List<DoctorDto>>("api/doctors");
    public static async Task<List<DepartmentDto>> Departments() => _departments ??= await Session.Api.GetAsync<List<DepartmentDto>>("api/departments");
    public static async Task<List<PatientCategoryDto>> Categories() => _categories ??= await Session.Api.GetAsync<List<PatientCategoryDto>>("api/patient-categories");
    public static async Task<List<ServiceItemDto>> Services() => _services ??= await Session.Api.GetAsync<List<ServiceItemDto>>("api/services");

    public static void Clear() { _doctors = null; _departments = null; _categories = null; _services = null; }

    public static readonly string[] Titles = { "", "Mr", "Mrs", "Ms", "Master", "Baby", "Dr" };
    public static readonly string[] BloodGroups = { "", "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };
    public static readonly string[] MaritalStatuses = { "", "Single", "Married", "Widowed", "Divorced" };
    public static readonly string[] IdProofs = { "", "Aadhaar", "PAN", "Passport", "Driving Licence", "Voter ID", "Employee ID" };
    public static readonly Gender[] Genders = Enum.GetValues<Gender>();
    public static readonly PaymentMode[] PayModes = { PaymentMode.Cash, PaymentMode.UPI, PaymentMode.Card, PaymentMode.BankTransfer, PaymentMode.Cheque, PaymentMode.Insurance, PaymentMode.Advance };
    public static readonly PaymentMode[] RefundModes = { PaymentMode.Cash, PaymentMode.UPI, PaymentMode.BankTransfer, PaymentMode.Cheque, PaymentMode.Advance };
    public static readonly ServiceCategory[] ServiceCategories = Enum.GetValues<ServiceCategory>();
    public static readonly DepartmentType[] DepartmentTypes = Enum.GetValues<DepartmentType>();
    public static readonly string[] RoleList = Roles.All;
}
