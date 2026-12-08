from django.contrib.auth.models import User
from django.db import models
from django.utils import timezone


class LabTest(models.Model):
    STATUS_CHOICES = [
        ('PENDING', 'Pending'),
        ('SAMPLE_COLLECTED', 'Sample Collected'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
    ]
    SAMPLE_TYPES = [
        ('BLOOD', 'Blood'),
        ('URINE', 'Urine'),
        ('STOOL', 'Stool'),
        ('SPUTUM', 'Sputum'),
        ('SWAB', 'Swab'),
        ('OTHER', 'Other'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='lab_tests')
    consultation = models.ForeignKey('docter.Consultation', on_delete=models.SET_NULL, null=True, blank=True)
    referral = models.OneToOneField('docter.ReferralOrder', on_delete=models.SET_NULL, null=True, blank=True, related_name='lab_test')
    ordered_by = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.SET_NULL, null=True, blank=True)
    test_name = models.CharField(max_length=100)
    sample_type = models.CharField(max_length=20, choices=SAMPLE_TYPES, default='BLOOD')
    test_date = models.DateTimeField(auto_now_add=True)
    is_urgent = models.BooleanField(default=False)
    normal_range = models.CharField(max_length=100, blank=True)
    result = models.TextField(blank=True)
    is_abnormal = models.BooleanField(default=False, help_text='Result outside the normal range')
    notes = models.TextField(blank=True)
    fee = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    status = models.CharField(max_length=20, choices=STATUS_CHOICES, default='PENDING')
    sample_collected_at = models.DateTimeField(null=True, blank=True)
    completed_at = models.DateTimeField(null=True, blank=True)
    created_by = models.ForeignKey(User, on_delete=models.SET_NULL, null=True, blank=True, editable=False)

    class Meta:
        ordering = ['-is_urgent', '-test_date']

    def __str__(self):
        return f"{self.patient.name} - {self.test_name}"

    def set_status(self, status):
        self.status = status
        if status == 'SAMPLE_COLLECTED' and not self.sample_collected_at:
            self.sample_collected_at = timezone.now()
        if status == 'COMPLETED':
            self.completed_at = timezone.now()
            if self.referral_id:
                self.referral.mark_completed()
        self.save()
