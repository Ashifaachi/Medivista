from django.db import models
from django.contrib.auth.models import User
from pharmacy.models import Medicine

# Create your models here.

class Ledger(models.Model):
    ACCOUNT_TYPES = [
        ('ASSET', 'Asset'),
        ('LIABILITY', 'Liability'),
        ('INCOME', 'Income'),
        ('EXPENSE', 'Expense'),
    ]
    
    name = models.CharField(max_length=100)
    account_type = models.CharField(max_length=20, choices=ACCOUNT_TYPES)
    balance = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    
    def __str__(self):
        return f"{self.name} - {self.account_type}"

class Vendor(models.Model):
    name = models.CharField(max_length=100)
    contact = models.CharField(max_length=15, blank=True)
    address = models.TextField(blank=True)
    balance = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    is_active = models.BooleanField(default=True)
    gst_number = models.CharField(max_length=20, blank=True)
    drug_license = models.CharField(max_length=50, blank=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

    @classmethod
    def get_cash_vendor(cls):
        vendor, created = cls.objects.get_or_create(
            name='Cash',
            defaults={'contact': 'N/A', 'address': 'N/A'}
        )
        return vendor

class MedicinePurchase(models.Model):
    PAYMENT_CHOICES = [
        ('CASH', 'Cash'),
        ('CREDIT', 'Credit'),
    ]
    
    vendor = models.ForeignKey(Vendor, on_delete=models.PROTECT)
    purchase_date = models.DateTimeField(auto_now_add=True)
    invoice_number = models.CharField(max_length=50, unique=True)
    payment_type = models.CharField(max_length=10, choices=PAYMENT_CHOICES, default='CASH')
    total_amount = models.DecimalField(max_digits=12, decimal_places=2)
    paid_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    gst_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    discount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    description = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"PUR-{self.invoice_number} - {self.vendor.name}"

    @property
    def balance(self):
        return self.total_amount - self.paid_amount

class MedicinePurchaseItem(models.Model):
    purchase = models.ForeignKey(MedicinePurchase, on_delete=models.CASCADE, related_name='items')
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT)
    batch_number = models.CharField(max_length=50)
    expiry_date = models.DateField()
    quantity = models.IntegerField()
    purchase_price = models.DecimalField(max_digits=10, decimal_places=2)
    mrp = models.DecimalField(max_digits=10, decimal_places=2)
    gst_percentage = models.DecimalField(max_digits=5, decimal_places=2, default=0)
    total = models.DecimalField(max_digits=12, decimal_places=2)

    def __str__(self):
        return f"{self.medicine.name} - {self.batch_number}"

    def save(self, *args, **kwargs):
        # Update medicine stock and prices when purchase item is saved
        self.medicine.stock += self.quantity
        self.medicine.purchase_price = self.purchase_price
        self.medicine.mrp = self.mrp
        self.medicine.batch_number = self.batch_number
        self.medicine.expiry_date = self.expiry_date
        self.medicine.save()
        super().save(*args, **kwargs)

class MedicinePurchaseReturn(models.Model):
    purchase = models.ForeignKey(MedicinePurchase, on_delete=models.PROTECT)
    return_date = models.DateTimeField(auto_now_add=True)
    return_number = models.CharField(max_length=50, unique=True)
    reason = models.TextField()
    total_amount = models.DecimalField(max_digits=12, decimal_places=2)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)

    def __str__(self):
        return f"RET-{self.return_number} - {self.purchase.vendor.name}"

class MedicinePurchaseReturnItem(models.Model):
    purchase_return = models.ForeignKey(MedicinePurchaseReturn, on_delete=models.CASCADE, related_name='items')
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT)
    batch_number = models.CharField(max_length=50)
    quantity = models.IntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=12, decimal_places=2)

    def __str__(self):
        return f"{self.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        # Update medicine stock when return item is saved
        self.medicine.stock -= self.quantity
        self.medicine.save()
        super().save(*args, **kwargs)

class Transaction(models.Model):
    ledger = models.ForeignKey(Ledger, on_delete=models.PROTECT)
    date = models.DateTimeField(auto_now_add=True)
    description = models.TextField()
    debit = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    credit = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    reference_no = models.CharField(max_length=50, unique=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT)
    
    def __str__(self):
        return f"{self.reference_no} - {self.description}"
