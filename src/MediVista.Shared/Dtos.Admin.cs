namespace MediVista.Shared;

public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class ApiError
{
    public string? Title { get; set; }
    public string? Detail { get; set; }
    public int Status { get; set; }
}

// ---------- Auth ----------
public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public class LoginResponse
{
    public string Token { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public UserDto User { get; set; } = new();
}

public class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = "";
    public string NewPassword { get; set; } = "";
}

// ---------- Users ----------
public class UserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Role { get; set; } = "";
    public int? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public int? DoctorId { get; set; }
    public bool IsActive { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public class SaveUserRequest
{
    public string Username { get; set; } = "";
    /// <summary>Required when creating; ignored when updating.</summary>
    public string? Password { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Role { get; set; } = Roles.Receptionist;
    public int? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ResetPasswordRequest
{
    public string NewPassword { get; set; } = "";
}

// ---------- Hospital settings ----------
public class HospitalSettingDto
{
    public string Name { get; set; } = "";
    public string? Tagline { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? Gstin { get; set; }
    public string? RegistrationNo { get; set; }
    public string? DrugLicenseNo { get; set; }
    public string UhidPrefix { get; set; } = "MV";
    public string? ReceiptFooter { get; set; }
}

// ---------- Departments ----------
public class DepartmentDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public DepartmentType Type { get; set; }
    public string? Description { get; set; }
    public string? Location { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---------- Patient categories (tariff groups) ----------
public class PatientCategoryDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal DefaultDiscountPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---------- Doctors ----------
public class DoctorScheduleDto
{
    public int Id { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotMinutes { get; set; } = 10;
    public int MaxPatients { get; set; } = 30;
    public string? Room { get; set; }
}

public class DoctorDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Qualification { get; set; }
    public string? Specialization { get; set; }
    public string? RegistrationNo { get; set; }
    public int DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public decimal ConsultationFee { get; set; }
    public decimal FollowUpFee { get; set; }
    /// <summary>Revisit within this many days is free.</summary>
    public int FreeFollowUpDays { get; set; } = 7;
    /// <summary>Revisit within this many days is charged the follow-up fee.</summary>
    public int FollowUpValidDays { get; set; } = 30;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public int? UserId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<DoctorScheduleDto> Schedules { get; set; } = new();

    public string DisplayName => $"Dr. {FullName}" + (string.IsNullOrEmpty(Specialization) ? "" : $" ({Specialization})");
}

public class DoctorLeaveDto
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public string? Reason { get; set; }
}

// ---------- Services & tariffs ----------
public class ServiceItemDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public ServiceCategory Category { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public decimal Rate { get; set; }
    public decimal TaxPercent { get; set; }
    public string? HsnSac { get; set; }
    public bool DiscountAllowed { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public List<ServiceTariffDto> Tariffs { get; set; } = new();
}

public class ServiceTariffDto
{
    public int PatientCategoryId { get; set; }
    public string? PatientCategoryName { get; set; }
    public decimal Rate { get; set; }
}

public class AuditLogDto
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string? Username { get; set; }
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string? EntityId { get; set; }
    public string? Details { get; set; }
}
