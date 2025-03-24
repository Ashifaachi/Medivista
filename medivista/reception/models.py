from django.db import models
from django.utils import timezone
from django.contrib.auth.models import User
from django.core.exceptions import ValidationError
from admin_dashboard.models import Department

# Create your models here.

class Patient(models.Model):
    GENDER_CHOICES = [
        ('M', 'Male'),
        ('F', 'Female'),
        ('O', 'Other')
    ]
    
    BLOOD_GROUP_CHOICES = [
        ('A+', 'A+'),
        ('A-', 'A-'),
        ('B+', 'B+'),
        ('B-', 'B-'),
        ('O+', 'O+'),
        ('O-', 'O-'),
        ('AB+', 'AB+'),
        ('AB-', 'AB-'),
    ]
    
    patient_id = models.CharField(max_length=10, unique=True)
    first_name = models.CharField(max_length=50)
    last_name = models.CharField(max_length=50)
    date_of_birth = models.DateField()
    gender = models.CharField(max_length=1, choices=GENDER_CHOICES)
    blood_group = models.CharField(max_length=3, choices=BLOOD_GROUP_CHOICES)
    phone = models.CharField(max_length=15)
    email = models.EmailField(blank=True)
    address = models.TextField()
    emergency_contact = models.CharField(max_length=15)
    registration_date = models.DateField(auto_now_add=True)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.patient_id} - {self.first_name} {self.last_name}"
    
    def save(self, *args, **kwargs):
        if not self.patient_id:
            last_patient = Patient.objects.order_by('-id').first()
            if last_patient:
                last_id = int(last_patient.patient_id[3:])
                new_id = last_id + 1
            else:
                new_id = 1
            self.patient_id = f'PAT{new_id:06d}'
        super().save(*args, **kwargs)

class Token(models.Model):
    DEPARTMENT_CHOICES = [
        ('GENERAL', 'General Medicine'),
        ('CARDIO', 'Cardiology'),
        ('ORTHO', 'Orthopedics'),
        ('PEDIA', 'Pediatrics'),
        ('GYNO', 'Gynecology'),
        ('NEURO', 'Neurology'),
    ]
    
    TOKEN_STATUS = [
        ('WAITING', 'Waiting'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
        ('NO_SHOW', 'No Show')
    ]

    MAX_TOKENS_PER_DAY = 100
    
    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    token_number = models.IntegerField()
    department = models.CharField(max_length=20, choices=DEPARTMENT_CHOICES)
    date = models.DateField(auto_now_add=True)
    status = models.CharField(max_length=20, choices=TOKEN_STATUS, default='WAITING')
    fee = models.DecimalField(max_digits=10, decimal_places=2)
    is_followup = models.BooleanField(default=False)
    priority = models.IntegerField(default=0)  # Higher number = higher priority
    created_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    
    class Meta:
        ordering = ['-priority', 'token_number']
        unique_together = ['department', 'token_number', 'date']

    def __str__(self):
        return f"{self.department} - Token {self.token_number} - {self.patient.first_name} {self.patient.last_name}"

    def clean(self):
        # Check if maximum tokens for the day is reached
        if not self.token_number:
            today_tokens = Token.objects.filter(
                department=self.department,
                date=timezone.now().date()
            ).count()
            
            if today_tokens >= self.MAX_TOKENS_PER_DAY:
                raise ValidationError(
                    f"Maximum tokens ({self.MAX_TOKENS_PER_DAY}) for {self.get_department_display()} "
                    f"department has been reached for today."
                )
    
    def save(self, *args, **kwargs):
        if not self.token_number:
            # Get the last token for this department today
            last_token = Token.objects.filter(
                department=self.department,
                date=timezone.now().date()
            ).order_by('-token_number').first()
            
            if last_token:
                if last_token.token_number >= self.MAX_TOKENS_PER_DAY:
                    raise ValidationError(
                        f"Maximum tokens ({self.MAX_TOKENS_PER_DAY}) for {self.get_department_display()} "
                        f"department has been reached for today."
                    )
                self.token_number = last_token.token_number + 1
            else:
                self.token_number = 1

        super().save(*args, **kwargs)

    @classmethod
    def get_next_token_number(cls, department):
        """Helper method to get next available token number without saving"""
        today = timezone.now().date()
        last_token = cls.objects.filter(
            department=department,
            date=today
        ).order_by('-token_number').first()

        if last_token:
            if last_token.token_number >= cls.MAX_TOKENS_PER_DAY:
                return None
            return last_token.token_number + 1
        return 1

    @classmethod
    def can_generate_token(cls, department):
        """Check if new token can be generated for the department"""
        today = timezone.now().date()
        token_count = cls.objects.filter(
            department=department,
            date=today
        ).count()
        return token_count < cls.MAX_TOKENS_PER_DAY

class Appointment(models.Model):
    STATUS_CHOICES = [
        ('SCHEDULED', 'Scheduled'),
        ('CONFIRMED', 'Confirmed'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
    ]

    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    appointment_date = models.DateField()
    appointment_time = models.TimeField()
    status = models.CharField(max_length=10, choices=STATUS_CHOICES, default='SCHEDULED')
    reason = models.TextField()
    notes = models.TextField(blank=True)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.patient} - {self.doctor} - {self.appointment_date}"
