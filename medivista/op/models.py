from django.db import models
from django.contrib.auth.models import User
from reception.models import Patient
from docter.models import Doctor, Consultation
from pharmacy.models import Medicine
from django.core.exceptions import ValidationError

class OPDepartment(models.Model):
    name = models.CharField(max_length=100)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)
    consultation_fee = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return self.name

class OPConsultation(models.Model):
    PRIORITY_CHOICES = [
        (1, 'Normal'),
        (2, 'Urgent'),
        (3, 'Emergency')
    ]
    
    STATUS_CHOICES = [
        ('WAITING', 'Waiting'),
        ('VITALS', 'Vitals Check'),
        ('WITH_DOCTOR', 'With Doctor'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled')
    ]
    
    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    department = models.ForeignKey(OPDepartment, on_delete=models.PROTECT)
    doctor = models.ForeignKey(Doctor, on_delete=models.PROTECT)
    token_number = models.IntegerField()
    consultation_date = models.DateTimeField(auto_now_add=True)
    priority = models.IntegerField(choices=PRIORITY_CHOICES, default=1)
    status = models.CharField(max_length=20, choices=STATUS_CHOICES, default='WAITING')
    is_followup = models.BooleanField(default=False)
    fee = models.DecimalField(max_digits=10, decimal_places=2)
    payment_status = models.CharField(max_length=20, default='PENDING')
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    class Meta:
        ordering = ['-priority', 'token_number']

    def __str__(self):
        return f"{self.token_number} - {self.patient.name}"

class VitalSigns(models.Model):
    consultation = models.OneToOneField(OPConsultation, on_delete=models.PROTECT, related_name='vitals')
    temperature = models.DecimalField(max_digits=4, decimal_places=1)  # in Celsius
    blood_pressure_systolic = models.IntegerField()
    blood_pressure_diastolic = models.IntegerField()
    pulse_rate = models.IntegerField()
    respiratory_rate = models.IntegerField(null=True, blank=True)
    oxygen_saturation = models.IntegerField(null=True, blank=True)  # SpO2 in percentage
    weight = models.DecimalField(max_digits=5, decimal_places=2)  # in kg
    height = models.DecimalField(max_digits=5, decimal_places=2, null=True, blank=True)  # in cm
    bmi = models.DecimalField(max_digits=4, decimal_places=1, null=True, blank=True)
    blood_sugar = models.IntegerField(null=True, blank=True)  # in mg/dL
    notes = models.TextField(blank=True)
    recorded_by = models.ForeignKey(User, on_delete=models.PROTECT)
    recorded_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"Vitals for {self.consultation.patient.name}"

    def save(self, *args, **kwargs):
        # Calculate BMI if height is provided
        if self.height and self.weight:
            height_in_meters = self.height / 100
            self.bmi = round(self.weight / (height_in_meters ** 2), 1)
        super().save(*args, **kwargs)

class Diagnosis(models.Model):
    consultation = models.ForeignKey(OPConsultation, on_delete=models.PROTECT, related_name='diagnoses')
    symptoms = models.TextField()
    diagnosis = models.TextField()
    notes = models.TextField(blank=True)
    created_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"Diagnosis for {self.consultation.patient.name}"

class Treatment(models.Model):
    consultation = models.ForeignKey(OPConsultation, on_delete=models.PROTECT, related_name='treatments')
    treatment_plan = models.TextField()
    instructions = models.TextField()
    follow_up_date = models.DateField(null=True, blank=True)
    created_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"Treatment for {self.consultation.patient.name}"

class Prescription(models.Model):
    FREQUENCY_CHOICES = [
        ('1-0-0', 'Morning'),
        ('0-1-0', 'Afternoon'),
        ('0-0-1', 'Night'),
        ('1-1-1', 'Three times a day'),
        ('1-0-1', 'Morning & Night'),
        ('1-1-0', 'Morning & Afternoon'),
        ('0-1-1', 'Afternoon & Night'),
        ('SOS', 'As needed')
    ]

    consultation = models.OneToOneField(OPConsultation, on_delete=models.PROTECT, related_name='prescription')
    created_at = models.DateTimeField(auto_now_add=True)
    notes = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"Prescription for {self.consultation.patient.name}"

class PrescribedMedicine(models.Model):
    prescription = models.ForeignKey(Prescription, on_delete=models.CASCADE, related_name='medicines')
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT)
    dosage = models.CharField(max_length=50)  # e.g., "1 tablet", "2 ml"
    frequency = models.CharField(max_length=10, choices=Prescription.FREQUENCY_CHOICES)
    duration = models.CharField(max_length=50)  # e.g., "5 days", "1 week"
    instructions = models.TextField(blank=True)
    
    def __str__(self):
        return f"{self.medicine.name} - {self.dosage} {self.frequency}"

class OPReferral(models.Model):
    REFERRAL_TYPES = [
        ('XRAY', 'X-Ray'),
        ('SCAN', 'Scanning'),
        ('LAB', 'Laboratory'),
        ('SPECIALIST', 'Specialist Consultation'),
        ('PHYSIO', 'Physiotherapy'),
        ('ADMIT', 'Admission'),
        ('ICU', 'ICU'),
    ]

    consultation = models.ForeignKey(OPConsultation, on_delete=models.PROTECT, related_name='referrals')
    referral_type = models.CharField(max_length=20, choices=REFERRAL_TYPES)
    referred_to = models.ForeignKey(Doctor, on_delete=models.PROTECT, null=True, blank=True)
    reason = models.TextField()
    notes = models.TextField(blank=True)
    is_emergency = models.BooleanField(default=False)
    status = models.CharField(max_length=20, default='PENDING')
    created_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"{self.get_referral_type_display()} referral for {self.consultation.patient.name}"

class OPAppointment(models.Model):
    STATUS_CHOICES = [
        ('SCHEDULED', 'Scheduled'),
        ('CONFIRMED', 'Confirmed'),
        ('CANCELLED', 'Cancelled'),
        ('COMPLETED', 'Completed'),
        ('NO_SHOW', 'No Show')
    ]
    
    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    doctor = models.ForeignKey(Doctor, on_delete=models.PROTECT)
    appointment_date = models.DateField()
    appointment_time = models.TimeField()
    reason = models.TextField()
    status = models.CharField(max_length=20, choices=STATUS_CHOICES, default='SCHEDULED')
    is_followup = models.BooleanField(default=False)
    notes = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['appointment_date', 'appointment_time']
        unique_together = ['doctor', 'appointment_date', 'appointment_time']

    def __str__(self):
        return f"{self.patient} - {self.appointment_date} {self.appointment_time}"

    def clean(self):
        # Check if the doctor is available at this time
        if self.doctor and self.appointment_date and self.appointment_time:
            existing_appointments = OPAppointment.objects.filter(
                doctor=self.doctor,
                appointment_date=self.appointment_date,
                appointment_time=self.appointment_time,
                status__in=['SCHEDULED', 'CONFIRMED']
            ).exclude(pk=self.pk)
            
            if existing_appointments.exists():
                raise ValidationError('Doctor is not available at this time slot')
