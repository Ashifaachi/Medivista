from django.contrib.auth.models import User
from django.db import models
from django.db.models import Sum
from django.utils import timezone

from pharmacy.models import MedicineBatch, next_number


class Ledger(models.Model):
    ACCOUNT_TYPES = [
        ('ASSET', 'Asset'),
        ('LIABILITY', 'Liability'),
        ('INCOME', 'Income'),
        ('EXPENSE', 'Expense'),
    ]

    name = models.CharField(max_length=100, unique=True)
    account_type = models.CharField(max_length=20, choices=ACCOUNT_TYPES)
    opening_balance = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    is_active = models.BooleanField(default=True)

    class Meta:
        ordering = ['account_type', 'name']

    def __str__(self):
        return f"{self.name} ({self.get_account_type_display()})"

    @property
    def balance(self):
        totals = self.transactions.aggregate(d=Sum('debit'), c=Sum('credit'))
        debit, credit = totals['d'] or 0, totals['c'] or 0
        # Assets and expenses grow with debits; liabilities and income grow with credits.
        if self.account_type in ('ASSET', 'EXPENSE'):
            return self.opening_balance + debit - credit
        return self.opening_balance + credit - debit


class Vendor(models.Model):
    name = models.CharField(max_length=100)
    contact_person = models.CharField(max_length=100, blank=True)
    contact = models.CharField('Phone', max_length=15, blank=True)
    email = models.EmailField(blank=True)
    address = models.TextField(blank=True)
    gst_number = models.CharField('GST number', max_length=20, blank=True)
    drug_license = models.CharField(max_length=50, blank=True)
    is_active = models.BooleanField(default=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return self.name

    @property
    def balance(self):
        """Amount the hospital still owes this vendor."""
        total = MedicinePurchase.objects.filter(vendor=self).aggregate(t=Sum('total_amount'), p=Sum('paid_amount'))
        returns = MedicinePurchaseReturn.objects.filter(purchase__vendor=self).aggregate(r=Sum('total_amount'))['r'] or 0
        return (total['t'] or 0) - (total['p'] or 0) - returns


class MedicinePurchase(models.Model):
    PAYMENT_CHOICES = [
        ('CASH', 'Cash'),
        ('CREDIT', 'Credit'),
        ('BANK', 'Bank Transfer'),
    ]

    vendor = models.ForeignKey(Vendor, on_delete=models.PROTECT, related_name='purchases')
    purchase_date = models.DateTimeField(auto_now_add=True)
    invoice_number = models.CharField(max_length=50, unique=True)
    invoice_date = models.DateField(default=timezone.localdate)
    payment_type = models.CharField(max_length=10, choices=PAYMENT_CHOICES, default='CASH')
    total_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    paid_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    gst_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    discount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    description = models.TextField(blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-purchase_date']

    def __str__(self):
        return f"{self.invoice_number} - {self.vendor.name}"

    @property
    def balance(self):
        return self.total_amount - self.paid_amount

    @property
    def payment_status(self):
        if self.paid_amount >= self.total_amount:
            return 'PAID'
        return 'PENDING'


class MedicinePurchaseItem(models.Model):
    purchase = models.ForeignKey(MedicinePurchase, on_delete=models.CASCADE, related_name='items')
    medicine = models.ForeignKey('pharmacy.Medicine', on_delete=models.PROTECT)
    batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT, null=True, blank=True, editable=False)
    batch_number = models.CharField(max_length=50)
    expiry_date = models.DateField()
    quantity = models.PositiveIntegerField()
    purchase_price = models.DecimalField(max_digits=10, decimal_places=2)
    mrp = models.DecimalField(max_digits=10, decimal_places=2)
    gst_percentage = models.DecimalField(max_digits=5, decimal_places=2, default=0)
    total = models.DecimalField(max_digits=12, decimal_places=2)

    def __str__(self):
        return f"{self.medicine.name} - {self.batch_number}"

    def save(self, *args, **kwargs):
        if self._state.adding:
            # Received stock goes into a pharmacy batch (created, or topped up if the batch exists).
            batch, created = MedicineBatch.objects.get_or_create(
                medicine=self.medicine, batch_number=self.batch_number,
                defaults={'expiry_date': self.expiry_date, 'initial_stock': self.quantity, 'current_stock': self.quantity,
                          'purchase_price': self.purchase_price, 'mrp': self.mrp},
            )
            if not created:
                batch.current_stock += self.quantity
                batch.initial_stock += self.quantity
                batch.purchase_price, batch.mrp, batch.expiry_date = self.purchase_price, self.mrp, self.expiry_date
                batch.is_active = True
                batch.save()
            self.batch = batch
        super().save(*args, **kwargs)


class MedicinePurchaseReturn(models.Model):
    purchase = models.ForeignKey(MedicinePurchase, on_delete=models.PROTECT, related_name='returns')
    return_date = models.DateTimeField(auto_now_add=True)
    return_number = models.CharField(max_length=50, unique=True, editable=False)
    reason = models.TextField()
    total_amount = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-return_date']

    def __str__(self):
        return f"{self.return_number} - {self.purchase.vendor.name}"

    def save(self, *args, **kwargs):
        if not self.return_number:
            self.return_number = next_number(MedicinePurchaseReturn, 'return_number', 'PRT')
        super().save(*args, **kwargs)


class MedicinePurchaseReturnItem(models.Model):
    purchase_return = models.ForeignKey(MedicinePurchaseReturn, on_delete=models.CASCADE, related_name='items')
    purchase_item = models.ForeignKey(MedicinePurchaseItem, on_delete=models.PROTECT, null=True)
    medicine = models.ForeignKey('pharmacy.Medicine', on_delete=models.PROTECT)
    batch_number = models.CharField(max_length=50)
    quantity = models.PositiveIntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=12, decimal_places=2)

    def __str__(self):
        return f"{self.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        if self._state.adding:
            batch = MedicineBatch.objects.filter(medicine=self.medicine, batch_number=self.batch_number).first()
            if batch:
                batch.current_stock -= self.quantity
                batch.save(update_fields=['current_stock'])
        super().save(*args, **kwargs)


class Transaction(models.Model):
    ledger = models.ForeignKey(Ledger, on_delete=models.PROTECT, related_name='transactions')
    date = models.DateField(default=timezone.localdate)
    description = models.TextField()
    debit = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    credit = models.DecimalField(max_digits=12, decimal_places=2, default=0)
    reference_no = models.CharField(max_length=50, unique=True, blank=True)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ['-date', '-id']

    def __str__(self):
        return f"{self.reference_no} - {self.description[:40]}"

    def save(self, *args, **kwargs):
        if not self.reference_no:
            self.reference_no = next_number(Transaction, 'reference_no', 'TXN')
        super().save(*args, **kwargs)
