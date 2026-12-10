using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;

namespace MediVista.Core.Services;

public static class Mapping
{
    public static string AgeText(DateOnly? dob, DateOnly today)
    {
        if (dob is null) return "";
        var d = dob.Value;
        int years = today.Year - d.Year - (today < d.AddYears(today.Year - d.Year) ? 1 : 0);
        if (years >= 1) return $"{years} Y";
        int months = (today.Year - d.Year) * 12 + today.Month - d.Month - (today.Day < d.Day ? 1 : 0);
        if (months >= 1) return $"{months} M";
        return $"{Math.Max(0, today.DayNumber - d.DayNumber)} D";
    }

    public static string GenderShort(Gender g) => g switch { Gender.Male => "M", Gender.Female => "F", _ => "O" };

    public static PatientDto ToDto(this Patient p, DateOnly today) => new()
    {
        Id = p.Id, Uhid = p.Uhid, Title = p.Title, FirstName = p.FirstName, LastName = p.LastName,
        Gender = p.Gender, DateOfBirth = p.DateOfBirth, IsDobEstimated = p.IsDobEstimated,
        BloodGroup = p.BloodGroup, MaritalStatus = p.MaritalStatus, Phone = p.Phone, AltPhone = p.AltPhone,
        Email = p.Email, Address = p.Address, City = p.City, District = p.District, State = p.State,
        Pincode = p.Pincode, Nationality = p.Nationality, Occupation = p.Occupation,
        IdProofType = p.IdProofType, IdProofNumber = p.IdProofNumber, GuardianName = p.GuardianName,
        GuardianRelation = p.GuardianRelation, EmergencyContactName = p.EmergencyContactName,
        EmergencyContactPhone = p.EmergencyContactPhone, Allergies = p.Allergies, Notes = p.Notes,
        PatientCategoryId = p.PatientCategoryId, PatientCategoryName = p.PatientCategory?.Name,
        IsVip = p.IsVip, PreferredLanguage = p.PreferredLanguage, DietPreference = p.DietPreference,
        RegisteredAt = p.CreatedAt, IsActive = p.IsActive, AgeText = AgeText(p.DateOfBirth, today)
    };

    public static PatientListItem ToListItem(this Patient p, DateOnly today) => new()
    {
        Id = p.Id, Uhid = p.Uhid, FullName = p.FullName, Gender = p.Gender,
        AgeText = AgeText(p.DateOfBirth, today), Phone = p.Phone, City = p.City,
        PatientCategoryName = p.PatientCategory?.Name, IsVip = p.IsVip, RegisteredAt = p.CreatedAt
    };

    public static DepartmentDto ToDto(this Department d) => new()
    {
        Id = d.Id, Code = d.Code, Name = d.Name, Type = d.Type, Description = d.Description,
        Location = d.Location, Phone = d.Phone, IsActive = d.IsActive
    };

    public static PatientCategoryDto ToDto(this PatientCategory c) => new()
    {
        Id = c.Id, Code = c.Code, Name = c.Name, DefaultDiscountPercent = c.DefaultDiscountPercent, IsActive = c.IsActive
    };

    public static UserDto ToDto(this AppUser u, int? doctorId = null) => new()
    {
        Id = u.Id, Username = u.Username, FullName = u.FullName, Email = u.Email, Phone = u.Phone,
        Role = u.Role, DepartmentId = u.DepartmentId, DepartmentName = u.Department?.Name,
        DoctorId = doctorId, IsActive = u.IsActive, MustChangePassword = u.MustChangePassword,
        LastLoginAt = u.LastLoginAt
    };

    public static DoctorDto ToDto(this Doctor d) => new()
    {
        Id = d.Id, Code = d.Code, FullName = d.FullName, Qualification = d.Qualification,
        Specialization = d.Specialization, RegistrationNo = d.RegistrationNo, DepartmentId = d.DepartmentId,
        DepartmentName = d.Department?.Name, ConsultationFee = d.ConsultationFee, FollowUpFee = d.FollowUpFee,
        FreeFollowUpDays = d.FreeFollowUpDays, FollowUpValidDays = d.FollowUpValidDays, Phone = d.Phone,
        Email = d.Email, UserId = d.UserId, IsActive = d.IsActive,
        Schedules = d.Schedules.OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).Select(s => new DoctorScheduleDto
        {
            Id = s.Id, DayOfWeek = s.DayOfWeek, StartTime = s.StartTime, EndTime = s.EndTime,
            SlotMinutes = s.SlotMinutes, MaxPatients = s.MaxPatients, Room = s.Room
        }).ToList()
    };

    public static ServiceItemDto ToDto(this ServiceItem s) => new()
    {
        Id = s.Id, Code = s.Code, Name = s.Name, Category = s.Category, DepartmentId = s.DepartmentId,
        DepartmentName = s.Department?.Name, Rate = s.Rate, TaxPercent = s.TaxPercent, HsnSac = s.HsnSac,
        DiscountAllowed = s.DiscountAllowed, IsActive = s.IsActive,
        Tariffs = s.Tariffs.Select(t => new ServiceTariffDto
        {
            PatientCategoryId = t.PatientCategoryId, PatientCategoryName = t.PatientCategory?.Name, Rate = t.Rate
        }).ToList()
    };

    public static AppointmentDto ToDto(this Appointment a) => new()
    {
        Id = a.Id, AppointmentNo = a.AppointmentNo, PatientId = a.PatientId, Uhid = a.Patient?.Uhid,
        PatientName = a.PatientName, Phone = a.Phone, DoctorId = a.DoctorId,
        DoctorName = a.Doctor != null ? "Dr. " + a.Doctor.FullName : null,
        DepartmentName = a.Doctor?.Department?.Name, Date = a.Date, SlotTime = a.SlotTime,
        Status = a.Status, Source = a.Source, Remarks = a.Remarks, OpVisitId = a.OpVisitId
    };

    public static OpVisitDto ToDto(this OpVisit v, IClock clock)
    {
        var today = clock.Today;
        return new OpVisitDto
        {
            Id = v.Id, VisitNo = v.VisitNo, TokenNo = v.TokenNo, PatientId = v.PatientId,
            Uhid = v.Patient?.Uhid ?? "", PatientName = v.Patient?.FullName ?? "",
            PatientAgeGender = v.Patient == null ? null :
                $"{AgeText(v.Patient.DateOfBirth, today)} / {GenderShort(v.Patient.Gender)}".Trim(' ', '/'),
            IsVip = v.Patient?.IsVip ?? false,
            DoctorId = v.DoctorId, DoctorName = v.Doctor != null ? "Dr. " + v.Doctor.FullName : "",
            DepartmentId = v.DepartmentId, DepartmentName = v.Department?.Name ?? "",
            VisitDate = v.VisitDate, VisitTime = clock.ToLocal(v.VisitTime), VisitType = v.VisitType,
            Status = v.Status, ChiefComplaint = v.ChiefComplaint, ReferredBy = v.ReferredBy,
            AppointmentId = v.AppointmentId, BillId = v.BillId, BillNo = v.Bill?.BillNo,
            BillBalance = v.Bill?.Balance,
            Vitals = v.VitalsRecordedAt == null ? null : new VitalsDto
            {
                TemperatureF = v.TemperatureF, Pulse = v.Pulse, RespiratoryRate = v.RespiratoryRate,
                BpSystolic = v.BpSystolic, BpDiastolic = v.BpDiastolic, SpO2 = v.SpO2,
                WeightKg = v.WeightKg, HeightCm = v.HeightCm, BloodSugar = v.BloodSugar, PainScore = v.PainScore,
                Bmi = Bmi(v.WeightKg, v.HeightCm), RecordedBy = v.VitalsRecordedBy,
                RecordedAt = v.VitalsRecordedAt is { } r ? clock.ToLocal(r) : null
            },
            Diagnosis = v.Diagnosis, ClinicalNotes = v.ClinicalNotes, Advice = v.Advice,
            FollowUpDate = v.FollowUpDate,
            CompletedAt = v.CompletedAt is { } c ? clock.ToLocal(c) : null
        };
    }

    public static decimal? Bmi(decimal? weightKg, decimal? heightCm)
    {
        if (weightKg is not > 0 || heightCm is not > 0) return null;
        var m = heightCm.Value / 100m;
        return Math.Round(weightKg.Value / (m * m), 1);
    }

    public static PaymentDto ToDto(this Payment p, IClock clock) => new()
    {
        Id = p.Id, ReceiptNo = p.ReceiptNo, Type = p.Type, Mode = p.Mode, Amount = p.Amount,
        Reference = p.Reference, Remarks = p.Remarks, BillId = p.BillId, BillNo = p.Bill?.BillNo,
        PatientId = p.PatientId, Uhid = p.Patient?.Uhid, PatientName = p.Patient?.FullName,
        ReceivedAt = clock.ToLocal(p.ReceivedAt), ReceivedBy = p.CreatedBy
    };

    public static BillDto ToDto(this Bill b, IClock clock) => new()
    {
        Id = b.Id, BillNo = b.BillNo, BillType = b.BillType, Status = b.Status, PatientId = b.PatientId,
        Uhid = b.Patient?.Uhid ?? "", PatientName = b.Patient?.FullName ?? "",
        PatientCategoryName = b.PatientCategory?.Name, OpVisitId = b.OpVisitId, VisitNo = b.OpVisit?.VisitNo,
        BillDate = clock.ToLocal(b.BillDate), GrossAmount = b.GrossAmount, DiscountAmount = b.DiscountAmount,
        TaxAmount = b.TaxAmount, NetAmount = b.NetAmount, PaidAmount = b.PaidAmount,
        RefundedAmount = b.RefundedAmount, ReturnedAmount = b.ReturnedAmount, Balance = b.Balance, DiscountReason = b.DiscountReason,
        StoreId = b.StoreId, PrescriberName = b.PrescriberName, PrescriptionRef = b.PrescriptionRef,
        CreatedBy = b.CreatedBy, CancelReason = b.CancelReason, CancelledBy = b.CancelledBy,
        CancelledAt = b.CancelledAt is { } c ? clock.ToLocal(c) : null,
        Items = b.Items.OrderBy(i => i.Id).Select(i => new BillItemDto
        {
            Id = i.Id, ServiceItemId = i.ServiceItemId, ServiceCode = i.ServiceItem?.Code,
            Description = i.Description, Category = i.Category, DoctorId = i.DoctorId,
            DoctorName = i.Doctor != null ? "Dr. " + i.Doctor.FullName : null, Quantity = i.Quantity,
            Rate = i.Rate, GrossAmount = i.GrossAmount, DiscountAmount = i.DiscountAmount,
            TaxPercent = i.TaxPercent, TaxAmount = i.TaxAmount, Amount = i.Amount,
            DrugBatchId = i.DrugBatchId, BatchNo = i.DrugBatch?.BatchNo, ExpiryDate = i.DrugBatch?.ExpiryDate,
            ReturnedQuantity = i.ReturnedQuantity
        }).ToList(),
        Payments = b.Payments.OrderBy(p => p.Id).Select(p => p.ToDto(clock)).ToList()
    };

    public static BillListItem ToListItem(this Bill b, IClock clock) => new()
    {
        Id = b.Id, BillNo = b.BillNo, BillType = b.BillType, Status = b.Status,
        Uhid = b.Patient?.Uhid ?? "", PatientName = b.Patient?.FullName ?? "",
        BillDate = clock.ToLocal(b.BillDate), NetAmount = b.NetAmount,
        PaidAmount = b.PaidAmount - b.RefundedAmount, Balance = b.Balance, CreatedBy = b.CreatedBy
    };
}
