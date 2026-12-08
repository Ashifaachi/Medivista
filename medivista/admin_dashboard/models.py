from django.db import models
from django.contrib.auth.models import User

# Create your models here.

class Department(models.Model):
    name = models.CharField(max_length=50, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

class Specialization(models.Model):
    name = models.CharField(max_length=100)
    code = models.CharField(max_length=20, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

class StaffRole(models.Model):
    name = models.CharField(max_length=100)
    code = models.CharField(max_length=20, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

class RoomType(models.Model):
    name = models.CharField(max_length=100)
    code = models.CharField(max_length=20, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

class ExpenseCategory(models.Model):
    name = models.CharField(max_length=100)
    code = models.CharField(max_length=20, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

class Doctor(models.Model):
    user = models.OneToOneField(User, on_delete=models.PROTECT)
    doctor_id = models.CharField(max_length=10, unique=True, editable=False)
    department = models.ForeignKey(Department, on_delete=models.PROTECT, related_name='doctors')
    specialization = models.ForeignKey(Specialization, on_delete=models.PROTECT, related_name='doctors')
    qualification = models.CharField(max_length=100)
    experience_years = models.PositiveIntegerField()
    phone = models.CharField(max_length=15)
    address = models.TextField()
    joining_date = models.DateField()
    consultation_fee = models.DecimalField(max_digits=10, decimal_places=2)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['user__first_name']

    def __str__(self):
        return f"Dr. {self.name} ({self.specialization})"

    @property
    def name(self):
        return self.user.get_full_name() or self.user.username

    def save(self, *args, **kwargs):
        if not self.doctor_id:
            last = Doctor.objects.order_by('-id').first()
            self.doctor_id = f"DOC{(last.id + 1) if last else 1:04d}"
        super().save(*args, **kwargs)

class Staff(models.Model):
    user = models.OneToOneField(User, on_delete=models.PROTECT)
    staff_id = models.CharField(max_length=10, unique=True, editable=False)
    department = models.ForeignKey(Department, on_delete=models.PROTECT, related_name='staff_members')
    role = models.ForeignKey(StaffRole, on_delete=models.PROTECT, related_name='staff_members')
    phone = models.CharField(max_length=15)
    address = models.TextField()
    joining_date = models.DateField()
    salary = models.DecimalField(max_digits=10, decimal_places=2)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['staff_id']

    def __str__(self):
        return f"{self.staff_id} - {self.user.get_full_name()}"

    @property
    def full_name(self):
        return self.user.get_full_name()
    
    @classmethod
    def get_staff_by_role(cls, role_code):
        return cls.objects.filter(role__code=role_code, is_active=True)

    def save(self, *args, **kwargs):
        if not self.staff_id:
            last = Staff.objects.order_by('-id').first()
            self.staff_id = f"STF{(last.id + 1) if last else 1:04d}"
        super().save(*args, **kwargs)

class Room(models.Model):
    room_number = models.CharField(max_length=10, unique=True)
    department = models.ForeignKey(Department, on_delete=models.PROTECT, related_name='rooms')
    room_type = models.ForeignKey(RoomType, on_delete=models.PROTECT, related_name='rooms')
    floor = models.CharField(max_length=20)
    capacity = models.PositiveIntegerField(default=1)
    daily_charge = models.DecimalField(max_digits=10, decimal_places=2)
    is_occupied = models.BooleanField(default=False)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['room_number']

    def __str__(self):
        return f"{self.room_number} - {self.room_type}"

    @property
    def is_icu(self):
        return self.room_type.code.upper() == 'ICU'

    @classmethod
    def available(cls, icu=False):
        qs = cls.objects.filter(is_active=True, is_occupied=False).select_related('room_type')
        return qs.filter(room_type__code__iexact='ICU') if icu else qs.exclude(room_type__code__iexact='ICU')

class Expense(models.Model):
    class Meta:
        ordering = ['-date']

    title = models.CharField(max_length=100)
    department = models.ForeignKey(Department, on_delete=models.PROTECT, related_name='expenses')
    category = models.ForeignKey(ExpenseCategory, on_delete=models.PROTECT, related_name='expenses')
    amount = models.DecimalField(max_digits=10, decimal_places=2)
    date = models.DateField()
    description = models.TextField()
    bill_number = models.CharField(max_length=50, blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)
    
    def __str__(self):
        return f"{self.title} - {self.amount}"

class DoctorSchedule(models.Model):
    doctor = models.ForeignKey(Doctor, on_delete=models.CASCADE, related_name='schedules')
    day_of_week = models.IntegerField(choices=[
        (0, 'Monday'),
        (1, 'Tuesday'),
        (2, 'Wednesday'),
        (3, 'Thursday'),
        (4, 'Friday'),
        (5, 'Saturday'),
        (6, 'Sunday')
    ])
    start_time = models.TimeField()
    end_time = models.TimeField()
    is_active = models.BooleanField(default=True)

    class Meta:
        unique_together = ['doctor', 'day_of_week']
        ordering = ['day_of_week', 'start_time']

    def __str__(self):
        return f"{self.doctor.user.get_full_name()} - {self.get_day_of_week_display()}"

class DoctorAvailability(models.Model):
    doctor = models.ForeignKey(Doctor, on_delete=models.CASCADE, related_name='availability')
    date = models.DateField()
    is_available = models.BooleanField(default=True)
    reason = models.TextField(blank=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        unique_together = ['doctor', 'date']
        ordering = ['-date']

    def __str__(self):
        status = 'Available' if self.is_available else 'Not Available'
        return f"{self.doctor.user.get_full_name()} - {self.date} - {status}"

class DoctorRating(models.Model):
    doctor = models.ForeignKey(Doctor, on_delete=models.CASCADE, related_name='ratings')
    patient = models.ForeignKey('reception.Patient', on_delete=models.CASCADE)
    rating = models.IntegerField(choices=[(i, i) for i in range(1, 6)])
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        unique_together = ['doctor', 'patient']

    def __str__(self):
        return f"{self.doctor.user.get_full_name()} - {self.rating} stars"

class DoctorReview(models.Model):
    doctor = models.ForeignKey(Doctor, on_delete=models.CASCADE, related_name='reviews')
    patient = models.ForeignKey('reception.Patient', on_delete=models.CASCADE)
    review = models.TextField()
    created_at = models.DateTimeField(auto_now_add=True)
    is_public = models.BooleanField(default=False)

    def __str__(self):
        return f"Review for {self.doctor.name} by {self.patient.name}"

class DoctorProfile(models.Model):
    doctor = models.OneToOneField(Doctor, on_delete=models.CASCADE, related_name='profile')
    bio = models.TextField(blank=True)
    education = models.TextField(blank=True)
    experience = models.TextField(blank=True)
    achievements = models.TextField(blank=True)
    publications = models.TextField(blank=True)
    languages = models.CharField(max_length=200, blank=True)
    profile_image = models.ImageField(upload_to='doctor_profiles/', blank=True, null=True)

    def __str__(self):
        return f"Profile of {self.doctor.user.get_full_name()}"
