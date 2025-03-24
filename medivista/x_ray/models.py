from django.db import models
from django.contrib.auth.models import User
from admin_dashboard.models import Department

class XRayTest(models.Model):
    TEST_STATUS = [
        ('PENDING', 'Pending'),
        ('IN_PROGRESS', 'In Progress'),
        ('COMPLETED', 'Completed'),
        ('CANCELLED', 'Cancelled')
    ]
    
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT)
    consultation = models.ForeignKey('docter.Consultation', on_delete=models.PROTECT)
    test_type = models.CharField(max_length=100)
    body_part = models.CharField(max_length=100)
    notes = models.TextField(blank=True)
    status = models.CharField(max_length=20, choices=TEST_STATUS, default='PENDING')
    ordered_by = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT, related_name='ordered_xrays')
    ordered_date = models.DateTimeField(auto_now_add=True)
    is_urgent = models.BooleanField(default=False)
    
    def __str__(self):
        return f"{self.test_type} - {self.patient}"

    def get_latest_result(self):
        return self.results.order_by('-created_at').first()

class XRayResult(models.Model):
    test = models.ForeignKey(XRayTest, on_delete=models.PROTECT, related_name='results')
    findings = models.TextField()
    impression = models.TextField()
    technician = models.ForeignKey(User, on_delete=models.PROTECT, related_name='xray_results')
    created_at = models.DateTimeField(auto_now_add=True)
    updated_at = models.DateTimeField(auto_now=True)

    def __str__(self):
        return f"Result for {self.test}"

class XRayImage(models.Model):
    result = models.ForeignKey(XRayResult, on_delete=models.CASCADE, related_name='images')
    image = models.ImageField(upload_to='xray_images/')
    description = models.TextField(blank=True)
    uploaded_at = models.DateTimeField(auto_now_add=True)

    def __str__(self):
        return f"Image for {self.result}"
