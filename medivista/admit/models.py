from django.db import models
from django.contrib.auth.models import User
from admin_dashboard.models import Department

class Admission(models.Model):
    ADMISSION_STATUS = [
        ('ADMITTED', 'Admitted'),
        ('DISCHARGED', 'Discharged'),
        ('TRANSFERRED', 'Transferred'),
    ]
    
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    admission_date = models.DateTimeField()
    room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT)
    diagnosis = models.TextField()
    status = models.CharField(max_length=20, choices=ADMISSION_STATUS, default='ADMITTED')
    discharge_date = models.DateTimeField(null=True, blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.patient} - {self.admission_date}"

class Treatment(models.Model):
    TREATMENT_TYPE = [
        ('MEDICATION', 'Medication'),
        ('PROCEDURE', 'Procedure'),
        ('SURGERY', 'Surgery'),
        ('THERAPY', 'Therapy'),
        ('OTHER', 'Other')
    ]
    
    admission = models.ForeignKey(Admission, on_delete=models.PROTECT, related_name='treatments')
    treatment_type = models.CharField(max_length=20, choices=TREATMENT_TYPE)
    description = models.TextField()
    start_date = models.DateTimeField()
    end_date = models.DateTimeField(null=True, blank=True)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    notes = models.TextField(blank=True)
    cost = models.DecimalField(max_digits=10, decimal_places=2)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"{self.get_treatment_type_display()} - {self.admission.patient}"

    class Meta:
        ordering = ['-start_date']
