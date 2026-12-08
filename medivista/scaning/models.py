from django.core.validators import FileExtensionValidator
from django.db import models
from django.utils import timezone


class ScanTest(models.Model):
    SCAN_TYPES = [
        ('CT', 'CT Scan'),
        ('MRI', 'MRI Scan'),
        ('USG', 'Ultrasound'),
        ('ECHO', 'Echocardiogram'),
        ('PET', 'PET Scan'),
        ('OTHER', 'Other'),
    ]
    TEST_STATUS = [
        ('PENDING', 'Pending'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, related_name='scan_tests')
    consultation = models.ForeignKey('docter.Consultation', on_delete=models.SET_NULL, null=True, blank=True)
    referral = models.OneToOneField('docter.ReferralOrder', on_delete=models.SET_NULL, null=True, blank=True, related_name='scan_test')
    ordered_by = models.ForeignKey('admin_dashboard.Doctor', on_delete=models.SET_NULL, null=True, blank=True)
    scan_type = models.CharField(max_length=20, choices=SCAN_TYPES)
    specific_test = models.CharField(max_length=100, blank=True, help_text='e.g. MRI Brain with contrast')
    test_date = models.DateTimeField(auto_now_add=True)
    fee = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    status = models.CharField(max_length=20, choices=TEST_STATUS, default='PENDING')
    is_urgent = models.BooleanField(default=False)
    notes = models.TextField(blank=True)
    technician_notes = models.TextField(blank=True)
    completed_at = models.DateTimeField(null=True, blank=True)

    class Meta:
        ordering = ['-is_urgent', '-test_date']

    def __str__(self):
        return f"{self.patient.name} - {self.get_scan_type_display()}"

    def get_latest_result(self):
        return self.results.order_by('-uploaded_at').first()

    def set_status(self, status):
        self.status = status
        if status == 'COMPLETED':
            self.completed_at = timezone.now()
            if self.referral_id:
                self.referral.mark_completed()
        self.save()


class ScanResult(models.Model):
    scan_test = models.ForeignKey(ScanTest, on_delete=models.CASCADE, related_name='results')
    result_date = models.DateTimeField(auto_now_add=True)
    findings = models.TextField()
    impression = models.TextField()
    radiologist_comment = models.TextField(blank=True)
    is_critical = models.BooleanField(default=False)
    uploaded_at = models.DateTimeField(auto_now_add=True)
    uploaded_by = models.ForeignKey('auth.User', on_delete=models.PROTECT, editable=False)

    def __str__(self):
        return f"Result for {self.scan_test}"


class ScanImage(models.Model):
    scan_result = models.ForeignKey(ScanResult, on_delete=models.CASCADE, related_name='images')
    image = models.ImageField(
        upload_to='scan_images/%Y/%m/%d/',
        validators=[FileExtensionValidator(['jpg', 'jpeg', 'png'])],
    )
    description = models.CharField(max_length=200, blank=True)
    uploaded_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"Image for {self.scan_result.scan_test}"


class ScanVideo(models.Model):
    scan_result = models.ForeignKey(ScanResult, on_delete=models.CASCADE, related_name='videos')
    video = models.FileField(
        upload_to='scan_videos/%Y/%m/%d/',
        validators=[FileExtensionValidator(['mp4', 'webm', 'mov'])],
    )
    description = models.CharField(max_length=200, blank=True)
    uploaded_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"Video for {self.scan_result.scan_test}"
