from django.contrib.auth.models import User
from django.db import models
from django.utils import timezone

# Doctor lives in admin_dashboard; re-exported here because other apps import it from docter.models.
from admin_dashboard.models import Doctor  # noqa: F401


class VitalSigns(models.Model):
    """Vitals recorded at the OP nursing station (usually against a token)."""
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='vitals')
    token = models.ForeignKey('reception.Token', on_delete=models.SET_NULL, null=True, blank=True, related_name='vitals')
    date = models.DateTimeField(default=timezone.now)
    blood_pressure = models.CharField(max_length=20, help_text='e.g. 120/80')
    pulse_rate = models.PositiveIntegerField(help_text='beats/min')
    temperature = models.DecimalField(max_digits=4, decimal_places=1, help_text='°F')
    respiratory_rate = models.PositiveIntegerField(null=True, blank=True, help_text='breaths/min')
    oxygen_saturation = models.PositiveIntegerField(null=True, blank=True, help_text='SpO₂ %')
    weight = models.DecimalField(max_digits=5, decimal_places=2, help_text='kg')
    height = models.DecimalField(max_digits=5, decimal_places=2, null=True, blank=True, help_text='cm')
    blood_sugar = models.PositiveIntegerField(null=True, blank=True, help_text='mg/dL')
    notes = models.TextField(blank=True)
    recorded_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-date']
        verbose_name_plural = 'Vital signs'

    def __str__(self):
        return f"{self.patient.name} - {timezone.localtime(self.date):%d %b %Y %H:%M}"

    @property
    def bmi(self):
        if self.height and self.weight:
            metres = float(self.height) / 100
            return round(float(self.weight) / (metres * metres), 1)
        return None


class Consultation(models.Model):
    CONSULTATION_STATUS = [
        ('WAITING', 'Waiting'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('REFERRED', 'Referred'),
        ('CANCELLED', 'Cancelled'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='consultations')
    doctor = models.ForeignKey(Doctor, on_delete=models.PROTECT, related_name='consultations')
    token = models.OneToOneField('reception.Token', on_delete=models.SET_NULL, null=True, blank=True, related_name='consultation')
    token_number = models.PositiveIntegerField(null=True, blank=True)
    consultation_date = models.DateTimeField(auto_now_add=True)
    vital_signs = models.ForeignKey(VitalSigns, on_delete=models.SET_NULL, null=True, blank=True)
    symptoms = models.TextField(blank=True)
    diagnosis = models.TextField(blank=True)
    notes = models.TextField(blank=True)
    status = models.CharField(max_length=20, choices=CONSULTATION_STATUS, default='IN_PROGRESS')
    fee = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    follow_up_date = models.DateField(null=True, blank=True)
    completed_at = models.DateTimeField(null=True, blank=True)

    class Meta:
        ordering = ['-consultation_date']

    def __str__(self):
        return f"Consultation #{self.pk} - {self.patient.name}"

    def get_test_results(self):
        """All diagnostic tests ordered from this consultation."""
        return {
            'lab_tests': self.labtest_set.all(),
            'xray_tests': self.xraytest_set.all(),
            'scan_tests': self.scantest_set.all(),
        }

    def complete(self):
        self.status = 'COMPLETED'
        self.completed_at = timezone.now()
        self.save()
        if self.token_id:
            self.token.status = 'COMPLETED'
            self.token.save(update_fields=['status'])


class Prescription(models.Model):
    STATUS_CHOICES = [
        ('PENDING', 'Pending'),
        ('DISPENSED', 'Dispensed'),
        ('CANCELLED', 'Cancelled'),
    ]

    consultation = models.OneToOneField(Consultation, on_delete=models.PROTECT, related_name='prescription')
    date = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)
    instructions = models.TextField(blank=True)
    status = models.CharField(max_length=20, choices=STATUS_CHOICES, default='PENDING')

    class Meta:
        ordering = ['-date']

    def __str__(self):
        return f"Rx #{self.pk} - {self.consultation.patient.name}"

    @property
    def patient(self):
        return self.consultation.patient

    @property
    def doctor(self):
        return self.consultation.doctor


class PrescribedMedicine(models.Model):
    FREQUENCY_CHOICES = [
        ('1-0-0', 'Morning'),
        ('0-1-0', 'Afternoon'),
        ('0-0-1', 'Night'),
        ('1-1-1', 'Three times a day'),
        ('1-0-1', 'Morning & Night'),
        ('1-1-0', 'Morning & Afternoon'),
        ('0-1-1', 'Afternoon & Night'),
        ('SOS', 'As needed'),
    ]

    prescription = models.ForeignKey(Prescription, on_delete=models.CASCADE, related_name='medicines')
    medicine = models.ForeignKey('pharmacy.Medicine', on_delete=models.PROTECT)
    dosage = models.CharField(max_length=20)  # e.g. 1 tab, 5 ml
    frequency = models.CharField(max_length=10, choices=FREQUENCY_CHOICES)
    duration = models.CharField(max_length=50)  # e.g. 5 days
    quantity = models.PositiveIntegerField(default=1, help_text='Units to dispense')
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

    consultation = models.ForeignKey(Consultation, on_delete=models.PROTECT, related_name='referrals')
    referral_type = models.CharField(max_length=10, choices=REFERRAL_TYPES)
    test_name = models.CharField(max_length=100, blank=True,
                                 help_text='Test / body part / scan type, e.g. "CBC", "Chest PA", "MRI Brain"')
    referral_notes = models.TextField(blank=True)
    is_urgent = models.BooleanField(default=False)
    ordered_date = models.DateTimeField(auto_now_add=True)
    is_completed = models.BooleanField(default=False)
    completed_date = models.DateTimeField(null=True, blank=True)

    class Meta:
        ordering = ['-ordered_date']

    def __str__(self):
        return f"{self.get_referral_type_display()} - {self.consultation.patient.name}"

    def mark_completed(self):
        self.is_completed = True
        self.completed_date = timezone.now()
        self.save(update_fields=['is_completed', 'completed_date'])
