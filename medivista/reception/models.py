from django.contrib.auth.models import User
from django.core.exceptions import ValidationError
from django.db import models
from django.utils import timezone


class Patient(models.Model):
    GENDER_CHOICES = [
        ('M', 'Male'),
        ('F', 'Female'),
        ('O', 'Other'),
    ]

    BLOOD_GROUP_CHOICES = [
        ('A+', 'A+'), ('A-', 'A-'), ('B+', 'B+'), ('B-', 'B-'),
        ('O+', 'O+'), ('O-', 'O-'), ('AB+', 'AB+'), ('AB-', 'AB-'),
        ('NA', 'Unknown'),
    ]

    patient_id = models.CharField(max_length=10, unique=True, editable=False)
    first_name = models.CharField(max_length=50)
    last_name = models.CharField(max_length=50, blank=True)
    date_of_birth = models.DateField()
    gender = models.CharField(max_length=1, choices=GENDER_CHOICES)
    blood_group = models.CharField(max_length=3, choices=BLOOD_GROUP_CHOICES, default='NA')
    phone = models.CharField(max_length=15)
    email = models.EmailField(blank=True)
    address = models.TextField()
    emergency_contact = models.CharField(max_length=15, blank=True)
    medical_history = models.TextField(blank=True)
    allergies = models.TextField(blank=True)
    registration_date = models.DateField(auto_now_add=True)
    is_active = models.BooleanField(default=True)
    created_by = models.ForeignKey(User, on_delete=models.SET_NULL, null=True, blank=True, editable=False)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['-created_at']

    def __str__(self):
        return f"{self.patient_id} - {self.name}"

    @property
    def name(self):
        return f"{self.first_name} {self.last_name}".strip()

    @property
    def age(self):
        today = timezone.localdate()
        dob = self.date_of_birth
        if not dob:
            return None
        return today.year - dob.year - ((today.month, today.day) < (dob.month, dob.day))

    def save(self, *args, **kwargs):
        if not self.patient_id:
            last = Patient.objects.order_by('-id').first()
            next_no = (int(last.patient_id[3:]) + 1) if last and last.patient_id[3:].isdigit() else 1
            self.patient_id = f'PAT{next_no:06d}'
        super().save(*args, **kwargs)


class Token(models.Model):
    """OP token issued at reception. It moves through OP (vitals) and the doctor."""

    TOKEN_STATUS = [
        ('WAITING', 'Waiting'),
        ('VITALS', 'Vitals Recorded'),
        ('IN_PROGRESS', 'With Doctor'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
        ('NO_SHOW', 'No Show'),
    ]
    PRIORITY_CHOICES = [
        (0, 'Normal'),
        (1, 'Senior / Urgent'),
        (2, 'Emergency'),
    ]

    MAX_TOKENS_PER_DAY = 100

    patient = models.ForeignKey(Patient, on_delete=models.PROTECT, related_name='tokens')
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='tokens')
    department = models.ForeignKey('admin_dashboard.Department', on_delete=models.PROTECT, related_name='tokens')
    token_number = models.PositiveIntegerField(editable=False)
    date = models.DateField(default=timezone.localdate, editable=False)
    status = models.CharField(max_length=20, choices=TOKEN_STATUS, default='WAITING')
    fee = models.DecimalField(max_digits=10, decimal_places=2)
    is_paid = models.BooleanField(default=True)
    is_followup = models.BooleanField(default=False)
    priority = models.IntegerField(choices=PRIORITY_CHOICES, default=0)
    created_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-priority', 'token_number']
        unique_together = ['department', 'token_number', 'date']

    def __str__(self):
        return f"{self.department} #{self.token_number} - {self.patient.name}"

    def save(self, *args, **kwargs):
        if not self.token_number:
            number = Token.get_next_token_number(self.department)
            if number is None:
                raise ValidationError(
                    f"Maximum tokens ({self.MAX_TOKENS_PER_DAY}) for {self.department} have been issued today.")
            self.token_number = number
        super().save(*args, **kwargs)

    @classmethod
    def get_next_token_number(cls, department):
        last = cls.objects.filter(department=department, date=timezone.localdate()).order_by('-token_number').first()
        if not last:
            return 1
        if last.token_number >= cls.MAX_TOKENS_PER_DAY:
            return None
        return last.token_number + 1

    @property
    def latest_vitals(self):
        return self.vitals.order_by('-date').first()


class Appointment(models.Model):
    STATUS_CHOICES = [
        ('SCHEDULED', 'Scheduled'),
        ('CONFIRMED', 'Confirmed'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
        ('NO_SHOW', 'No Show'),
    ]
    MAX_PER_SLOT = 1

    patient = models.ForeignKey(Patient, on_delete=models.PROTECT, related_name='appointments')
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='appointments')
    appointment_date = models.DateField()
    appointment_time = models.TimeField()
    status = models.CharField(max_length=10, choices=STATUS_CHOICES, default='SCHEDULED')
    reason = models.TextField()
    notes = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.SET_NULL, null=True, blank=True, editable=False)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['appointment_date', 'appointment_time']

    def __str__(self):
        return f"{self.patient.name} with {self.doctor} on {self.appointment_date} {self.appointment_time:%I:%M %p}"

    def clean(self):
        if self.appointment_date and self.appointment_date < timezone.localdate() and not self.pk:
            raise ValidationError({'appointment_date': 'Appointment date cannot be in the past.'})
        if self.doctor_id and self.appointment_date and self.appointment_time:
            clash = Appointment.objects.filter(
                doctor_id=self.doctor_id, appointment_date=self.appointment_date,
                appointment_time=self.appointment_time, status__in=['SCHEDULED', 'CONFIRMED'],
            ).exclude(pk=self.pk)
            if clash.count() >= self.MAX_PER_SLOT:
                raise ValidationError('The doctor already has an appointment at this time. Pick another slot.')
