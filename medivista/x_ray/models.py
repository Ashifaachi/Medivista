from django.contrib.auth.models import User
from django.db import models
from django.utils import timezone


class XRayTest(models.Model):
    TEST_STATUS = [
        ('PENDING', 'Pending'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
    ]
    VIEW_CHOICES = [
        ('PA', 'PA'), ('AP', 'AP'), ('LATERAL', 'Lateral'), ('OBLIQUE', 'Oblique'), ('OTHER', 'Other'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='xray_tests')
    consultation = models.ForeignKey('docter.Consultation', on_delete=models.SET_NULL, null=True, blank=True)
    referral = models.OneToOneField('docter.ReferralOrder', on_delete=models.SET_NULL, null=True, blank=True, related_name='xray_test')
    test_type = models.CharField(max_length=100, help_text='e.g. Chest X-Ray')
    body_part = models.CharField(max_length=100)
    view = models.CharField(max_length=10, choices=VIEW_CHOICES, default='PA')
    notes = models.TextField(blank=True)
    fee = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    status = models.CharField(max_length=20, choices=TEST_STATUS, default='PENDING')
    ordered_by = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.SET_NULL, null=True, blank=True, related_name='ordered_xrays')
    ordered_date = models.DateTimeField(auto_now_add=True)
    completed_at = models.DateTimeField(null=True, blank=True)
    is_urgent = models.BooleanField(default=False)

    class Meta:
        ordering = ['-is_urgent', '-ordered_date']

    def __str__(self):
        return f"{self.test_type} ({self.body_part}) - {self.patient.name}"

    def get_latest_result(self):
        return self.results.order_by('-created_at').first()

    def set_status(self, status):
        self.status = status
        if status == 'COMPLETED':
            self.completed_at = timezone.now()
            if self.referral_id:
                self.referral.mark_completed()
        self.save()


class XRayResult(models.Model):
    test = models.ForeignKey(XRayTest, on_delete=models.CASCADE, related_name='results')
    findings = models.TextField()
    impression = models.TextField()
    is_critical = models.BooleanField(default=False)
    technician = models.ForeignKey(User, on_delete=models.PROTECT, related_name='xray_results', editable=False)
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"Result for {self.test}"


class XRayImage(models.Model):
    result = models.ForeignKey(XRayResult, on_delete=models.CASCADE, related_name='images')
    image = models.ImageField(upload_to='xray_images/%Y/%m/')
    description = models.CharField(max_length=200, blank=True)
    uploaded_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"Image for {self.result}"
