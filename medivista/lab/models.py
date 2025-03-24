from django.db import models
from reception.models import Patient

class LabTest(models.Model):
    patient = models.ForeignKey(Patient, on_delete=models.CASCADE)
    test_name = models.CharField(max_length=100)
    test_date = models.DateTimeField(auto_now_add=True)
    result = models.TextField(blank=True)
    normal_range = models.CharField(max_length=50)
    fee = models.DecimalField(max_digits=10, decimal_places=2)
    status = models.CharField(max_length=20, default='PENDING')
    
    def __str__(self):
        return f"{self.patient.name} - {self.test_name}"
