from django.contrib.auth.models import User
from django.db import models
from django.utils import timezone

from admit.models import StayMixin


class ICUAdmission(StayMixin, models.Model):
    ADMISSION_STATUS = [
        ('ADMITTED', 'Admitted'),
        ('DISCHARGED', 'Discharged'),
        ('TRANSFERRED', 'Transferred to Ward'),
        ('EXPIRED', 'Expired'),
    ]
    VENTILATOR_STATUS = [
        ('NOT_REQUIRED', 'Not Required'),
        ('ON_VENTILATOR', 'On Ventilator'),
        ('WEANING', 'Weaning'),
        ('REMOVED', 'Removed'),
    ]
    SEVERITY = [
        ('CRITICAL', 'Critical'),
        ('SEVERE', 'Severe'),
        ('MODERATE', 'Moderate'),
        ('STABLE', 'Stable'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='icu_admissions')
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='icu_admissions')
    referral = models.OneToOneField('docter.ReferralOrder', on_delete=models.SET_NULL, null=True, blank=True, related_name='icu_admission')
    admission_date = models.DateTimeField(default=timezone.now)
    room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT, related_name='icu_admissions')
    reason_for_admission = models.TextField()
    diagnosis = models.TextField(blank=True)
    severity_level = models.CharField(max_length=20, choices=SEVERITY)
    ventilator_status = models.CharField(max_length=20, choices=VENTILATOR_STATUS, default='NOT_REQUIRED')
    advance_paid = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    status = models.CharField(max_length=20, choices=ADMISSION_STATUS, default='ADMITTED')
    discharge_date = models.DateTimeField(null=True, blank=True)
    discharge_summary = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['-admission_date']
        verbose_name = 'ICU admission'

    def __str__(self):
        return f"ICU-{self.pk:05d} {self.patient.name}" if self.pk else f"ICU - {self.patient}"

    @property
    def latest_vitals(self):
        return self.vital_signs.first()


class Treatment(models.Model):
    TREATMENT_TYPE = [
        ('MEDICATION', 'Medication'),
        ('PROCEDURE', 'Procedure'),
        ('VENTILATION', 'Ventilation'),
        ('MONITORING', 'Monitoring'),
        ('THERAPY', 'Therapy'),
        ('TRANSFUSION', 'Transfusion'),
        ('NURSING', 'Nursing Note'),
        ('OTHER', 'Other'),
    ]

    icu_admission = models.ForeignKey(ICUAdmission, on_delete=models.CASCADE, related_name='treatments')
    treatment_type = models.CharField(max_length=20, choices=TREATMENT_TYPE)
    description = models.TextField()
    start_date = models.DateTimeField(default=timezone.now)
    end_date = models.DateTimeField(null=True, blank=True)
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='icu_treatments')
    notes = models.TextField(blank=True)
    cost = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    is_emergency = models.BooleanField(default=False)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False, related_name='icu_treatments_created')
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['-start_date']

    def __str__(self):
        return f"{self.get_treatment_type_display()} - {self.icu_admission.patient.name}"


class VitalSign(models.Model):
    icu_admission = models.ForeignKey(ICUAdmission, on_delete=models.CASCADE, related_name='vital_signs')
    timestamp = models.DateTimeField(default=timezone.now)
    blood_pressure = models.CharField(max_length=20, help_text='e.g. 120/80')
    heart_rate = models.PositiveIntegerField(help_text='beats/min')
    respiratory_rate = models.PositiveIntegerField(help_text='breaths/min')
    temperature = models.DecimalField(max_digits=4, decimal_places=1, help_text='°F')
    oxygen_saturation = models.PositiveIntegerField(help_text='SpO₂ %')
    gcs_score = models.PositiveIntegerField(verbose_name='Glasgow Coma Scale', help_text='3–15')
    recorded_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)
    notes = models.TextField(blank=True)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ['-timestamp']

    def __str__(self):
        return f"{self.icu_admission.patient.name} - {timezone.localtime(self.timestamp):%d %b %H:%M}"
