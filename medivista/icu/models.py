from django.db import models
from django.contrib.auth.models import User
from admin_dashboard.models import Department

class ICUAdmission(models.Model):
    ADMISSION_STATUS = [
        ('ADMITTED', 'Admitted'),
        ('DISCHARGED', 'Discharged'),
        ('TRANSFERRED', 'Transferred'),
        ('EXPIRED', 'Expired'),
    ]
    
    VENTILATOR_STATUS = [
        ('NOT_REQUIRED', 'Not Required'),
        ('ON_VENTILATOR', 'On Ventilator'),
        ('WEANING', 'Weaning'),
        ('REMOVED', 'Removed'),
    ]
    
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    admission_date = models.DateTimeField()
    room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT)
    diagnosis = models.TextField()
    ventilator_status = models.CharField(max_length=20, choices=VENTILATOR_STATUS, default='NOT_REQUIRED')
    status = models.CharField(max_length=20, choices=ADMISSION_STATUS, default='ADMITTED')
    discharge_date = models.DateTimeField(null=True, blank=True)
    reason_for_admission = models.TextField()
    severity_level = models.CharField(max_length=20, choices=[
        ('CRITICAL', 'Critical'),
        ('SEVERE', 'Severe'),
        ('MODERATE', 'Moderate'),
        ('STABLE', 'Stable')
    ])
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.patient} - ICU {self.room}"

    class Meta:
        ordering = ['-admission_date']

class Treatment(models.Model):
    TREATMENT_TYPE = [
        ('MEDICATION', 'Medication'),
        ('PROCEDURE', 'Procedure'),
        ('VENTILATION', 'Ventilation'),
        ('MONITORING', 'Monitoring'),
        ('THERAPY', 'Therapy'),
        ('TRANSFUSION', 'Transfusion'),
        ('OTHER', 'Other')
    ]
    
    icu_admission = models.ForeignKey(ICUAdmission, on_delete=models.PROTECT, related_name='treatments')
    treatment_type = models.CharField(max_length=20, choices=TREATMENT_TYPE)
    description = models.TextField()
    start_date = models.DateTimeField()
    end_date = models.DateTimeField(null=True, blank=True)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    notes = models.TextField(blank=True)
    cost = models.DecimalField(max_digits=10, decimal_places=2)
    is_emergency = models.BooleanField(default=False)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.get_treatment_type_display()} - {self.icu_admission.patient}"

    class Meta:
        ordering = ['-start_date']

class VitalSign(models.Model):
    icu_admission = models.ForeignKey(ICUAdmission, on_delete=models.PROTECT, related_name='vital_signs')
    timestamp = models.DateTimeField()
    blood_pressure = models.CharField(max_length=20)  # e.g., "120/80"
    heart_rate = models.IntegerField()
    respiratory_rate = models.IntegerField()
    temperature = models.DecimalField(max_digits=4, decimal_places=1)
    oxygen_saturation = models.IntegerField()
    gcs_score = models.IntegerField(verbose_name="Glasgow Coma Scale")  # 3-15
    recorded_by = models.ForeignKey(User, on_delete=models.PROTECT)
    notes = models.TextField(blank=True)
    created_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"{self.icu_admission.patient} - {self.timestamp}"

    class Meta:
        ordering = ['-timestamp']
