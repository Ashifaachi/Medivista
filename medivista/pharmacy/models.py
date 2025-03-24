from django.db import models
from django.contrib.auth.models import User
from admin_dashboard.models import Department

# Create your models here.

class MedicineCategory(models.Model):
    name = models.CharField(max_length=100, unique=True)
    description = models.TextField(blank=True)
    is_active = models.BooleanField(default=True)

    class Meta:
        verbose_name_plural = "Medicine Categories"
        ordering = ['name']

    def __str__(self):
        return self.name

class Medicine(models.Model):
    FORM_CHOICES = [
        ('TABLET', 'Tablet'),
        ('CAPSULE', 'Capsule'),
        ('SYRUP', 'Syrup'),
        ('INJECTION', 'Injection'),
        ('CREAM', 'Cream'),
        ('DROPS', 'Drops'),
        ('INHALER', 'Inhaler'),
        ('OTHER', 'Other')
    ]
    
    name = models.CharField(max_length=100)
    category = models.ForeignKey(MedicineCategory, on_delete=models.PROTECT)
    manufacturer = models.CharField(max_length=100)
    medicine_form = models.CharField(max_length=20, choices=FORM_CHOICES)
    strength = models.CharField(max_length=50)  # e.g., 500mg, 250ml
    description = models.TextField(blank=True)
    reorder_level = models.IntegerField(default=10)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)
    
    def __str__(self):
        return f"{self.name} {self.strength} ({self.medicine_form})"

    @property
    def total_stock(self):
        return sum(batch.current_stock for batch in self.batches.filter(is_active=True))

class MedicineBatch(models.Model):
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT, related_name='batches')
    batch_number = models.CharField(max_length=50)
    expiry_date = models.DateField()
    manufacturing_date = models.DateField()
    initial_stock = models.IntegerField()
    current_stock = models.IntegerField()
    purchase_price = models.DecimalField(max_digits=10, decimal_places=2)
    mrp = models.DecimalField(max_digits=10, decimal_places=2)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        unique_together = ['medicine', 'batch_number']
        ordering = ['expiry_date']

    def __str__(self):
        return f"{self.medicine.name} - Batch: {self.batch_number}"

class PharmacyPrescription(models.Model):
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT)
    prescription_number = models.CharField(max_length=50, unique=True)
    doctor = models.ForeignKey('docter.Doctor', on_delete=models.PROTECT)
    date = models.DateTimeField(auto_now_add=True)
    status = models.CharField(max_length=20, default='PENDING')
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"Rx-{self.prescription_number} - {self.patient.name}"

class PrescriptionItem(models.Model):
    prescription = models.ForeignKey(PharmacyPrescription, on_delete=models.CASCADE, related_name='items')
    medicine_batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT)
    prescribed_qty = models.IntegerField()
    issued_qty = models.IntegerField(default=0)
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return f"{self.medicine_batch.medicine.name} x {self.prescribed_qty}"

class Sale(models.Model):
    PAYMENT_CHOICES = [
        ('CASH', 'Cash'),
        ('CREDIT', 'Credit'),
        ('INSURANCE', 'Insurance')
    ]
    
    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, null=True, blank=True)
    prescription = models.ForeignKey(PharmacyPrescription, on_delete=models.PROTECT, null=True, blank=True)
    bill_number = models.CharField(max_length=50, unique=True)
    date = models.DateTimeField(auto_now_add=True)
    payment_type = models.CharField(max_length=10, choices=PAYMENT_CHOICES, default='CASH')
    total_amount = models.DecimalField(max_digits=10, decimal_places=2)
    discount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    net_amount = models.DecimalField(max_digits=10, decimal_places=2)
    paid_amount = models.DecimalField(max_digits=10, decimal_places=2)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"SALE-{self.bill_number}"

    @property
    def balance(self):
        return self.net_amount - self.paid_amount

class SaleItem(models.Model):
    sale = models.ForeignKey(Sale, on_delete=models.CASCADE, related_name='items')
    medicine_batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT)
    quantity = models.IntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return f"{self.medicine_batch.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        # Update batch stock when sale item is saved
        self.medicine_batch.current_stock -= self.quantity
        self.medicine_batch.save()
        super().save(*args, **kwargs)

class SaleReturn(models.Model):
    sale = models.ForeignKey(Sale, on_delete=models.PROTECT)
    return_number = models.CharField(max_length=50, unique=True)
    date = models.DateTimeField(auto_now_add=True)
    reason = models.TextField()
    total_amount = models.DecimalField(max_digits=10, decimal_places=2)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"RET-{self.return_number}"

class SaleReturnItem(models.Model):
    sale_return = models.ForeignKey(SaleReturn, on_delete=models.CASCADE, related_name='items')
    medicine_batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT)
    quantity = models.IntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return f"{self.medicine_batch.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        # Update batch stock when return item is saved
        self.medicine_batch.current_stock += self.quantity
        self.medicine_batch.save()
        super().save(*args, **kwargs)
