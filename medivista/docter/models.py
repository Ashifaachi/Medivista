from django.db import models
from django.contrib.auth.models import User
from admin_dashboard.models import Department, Specialization
from pharmacy.models import Medicine
from admin_dashboard.models import Doctor
from reception.models import Patient



class VitalSigns(models.Model):
    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    date = models.DateTimeField(auto_now_add=True)
    blood_pressure = models.CharField(max_length=20)
    pulse_rate = models.IntegerField()
    temperature = models.DecimalField(max_digits=4, decimal_places=1)
    weight = models.DecimalField(max_digits=5, decimal_places=2)
    height = models.DecimalField(max_digits=5, decimal_places=2, null=True, blank=True)
    notes = models.TextField(blank=True)
    recorded_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"{self.patient.name} - {self.date.date()}"

class Consultation(models.Model):
    CONSULTATION_STATUS = [
        ('WAITING', 'Waiting'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('REFERRED', 'Referred'),
        ('CANCELLED', 'Cancelled')
    ]
    
    patient = models.ForeignKey(Patient, on_delete=models.PROTECT)
    doctor = models.ForeignKey(Doctor, on_delete=models.PROTECT)
    token_number = models.IntegerField()
    consultation_date = models.DateTimeField(auto_now_add=True)
    vital_signs = models.OneToOneField(VitalSigns, on_delete=models.PROTECT)
    symptoms = models.TextField()
    diagnosis = models.TextField()
    notes = models.TextField(blank=True)
    status = models.CharField(max_length=20, choices=CONSULTATION_STATUS, default='WAITING')
    fee = models.DecimalField(max_digits=10, decimal_places=2)
    follow_up_date = models.DateField(null=True, blank=True)

    class Meta:
        ordering = ['consultation_date']

    def __str__(self):
        return f"Token {self.token_number} - {self.patient.name}"

    def get_test_results(self):
        """Get all test results for this consultation"""
        results = {
            'xray_tests': self.xraytest_set.all(),
            'scan_tests': self.scantest_set.all(),
        }
        return results

class Prescription(models.Model):
    consultation = models.OneToOneField(Consultation, on_delete=models.PROTECT)
    date = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    instructions = models.TextField(blank=True)

    def __str__(self):
        return f"Prescription - {self.consultation.patient.name}"

class PrescribedMedicine(models.Model):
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
    
    prescription = models.ForeignKey(Prescription, on_delete=models.CASCADE, related_name='medicines')
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT)
    dosage = models.CharField(max_length=20)  # e.g., 1 tab, 2 tsp
    frequency = models.CharField(max_length=10, choices=FREQUENCY_CHOICES)
    duration = models.CharField(max_length=50)  # e.g., 5 days, 1 week
    instructions = models.TextField(blank=True)

    def __str__(self):
        return f"{self.medicine.name} - {self.dosage} {self.frequency}"

class ReferralOrder(models.Model):
    REFERRAL_TYPES = [
        ('XRAY', 'X-Ray'),
        ('SCAN', 'Scanning'),
        ('LAB', 'Laboratory'),
        ('ADMIT', 'Admission'),
        ('ICU', 'ICU'),
    ]
    
    consultation = models.ForeignKey(Consultation, on_delete=models.PROTECT)
    referral_type = models.CharField(max_length=10, choices=REFERRAL_TYPES)
    referral_notes = models.TextField()
    ordered_date = models.DateTimeField(auto_now_add=True)
    is_completed = models.BooleanField(default=False)
    completed_date = models.DateTimeField(null=True, blank=True)

    def __str__(self):
        return f"{self.get_referral_type_display()} - {self.consultation.patient.name}"
