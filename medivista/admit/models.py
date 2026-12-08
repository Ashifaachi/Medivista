import math

from django.contrib.auth.models import User
from django.db import models
from django.db.models import Sum
from django.utils import timezone


class StayMixin:
    """Billing helpers shared by ward admissions and ICU admissions."""

    @property
    def days_admitted(self):
        end = self.discharge_date or timezone.now()
        return max(1, math.ceil((end - self.admission_date).total_seconds() / 86400))

    @property
    def room_charges(self):
        return self.room.daily_charge * self.days_admitted

    @property
    def treatment_cost(self):
        return self.treatments.aggregate(s=Sum('cost'))['s'] or 0

    @property
    def total_bill(self):
        return self.room_charges + self.treatment_cost

    @property
    def balance_due(self):
        return self.total_bill - self.advance_paid


class Admission(StayMixin, models.Model):
    ADMISSION_STATUS = [
        ('ADMITTED', 'Admitted'),
        ('DISCHARGED', 'Discharged'),
        ('TRANSFERRED', 'Transferred to ICU'),
    ]
    DIET_CHOICES = [
        ('NORMAL', 'Normal'), ('SOFT', 'Soft'), ('LIQUID', 'Liquid'), ('DIABETIC', 'Diabetic'),
        ('LOW_SALT', 'Low salt'), ('NPO', 'Nil by mouth (NPO)'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='admissions')
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='admissions')
    referral = models.OneToOneField('docter.ReferralOrder', on_delete=models.SET_NULL, null=True, blank=True, related_name='admission')
    admission_date = models.DateTimeField(default=timezone.now)
    room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT, related_name='admissions')
    reason = models.TextField(help_text='Reason for admission / complaints')
    diagnosis = models.TextField(blank=True)
    diet = models.CharField(max_length=20, choices=DIET_CHOICES, default='NORMAL')
    advance_paid = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    status = models.CharField(max_length=20, choices=ADMISSION_STATUS, default='ADMITTED')
    discharge_date = models.DateTimeField(null=True, blank=True)
    discharge_summary = models.TextField(blank=True)
    discharge_instructions = models.TextField(blank=True)
    follow_up_date = models.DateField(null=True, blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['-admission_date']

    def __str__(self):
        return f"ADM-{self.pk:05d} {self.patient.name}" if self.pk else f"Admission - {self.patient}"


class Treatment(models.Model):
    TREATMENT_TYPE = [
        ('MEDICATION', 'Medication'),
        ('PROCEDURE', 'Procedure'),
        ('SURGERY', 'Surgery'),
        ('THERAPY', 'Therapy'),
        ('NURSING', 'Nursing Note'),
        ('OTHER', 'Other'),
    ]

    admission = models.ForeignKey(Admission, on_delete=models.CASCADE, related_name='treatments')
    treatment_type = models.CharField(max_length=20, choices=TREATMENT_TYPE)
    description = models.TextField()
    start_date = models.DateTimeField(default=timezone.now)
    end_date = models.DateTimeField(null=True, blank=True)
    doctor = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.PROTECT, related_name='ward_treatments')
    notes = models.TextField(blank=True)
    cost = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False, related_name='ward_treatments_created')
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ['-start_date']

    def __str__(self):
        return f"{self.get_treatment_type_display()} - {self.admission.patient.name}"


class RoomTransfer(models.Model):
    admission = models.ForeignKey(Admission, on_delete=models.CASCADE, related_name='transfers')
    from_room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT, related_name='+')
    to_room = models.ForeignKey('admin_dashboard.Room', on_delete=models.PROTECT, related_name='+')
    reason = models.TextField(blank=True)
    transferred_at = models.DateTimeField(auto_now_add=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    class Meta:
        ordering = ['-transferred_at']

    def __str__(self):
        return f"{self.from_room} → {self.to_room}"
