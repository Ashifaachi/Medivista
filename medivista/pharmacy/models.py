from django.contrib.auth.models import User
from django.db import models
from django.db.models import Sum
from django.utils import timezone


def next_number(model, field, prefix):
    """Sequential document numbers like SAL-000123."""
    last = model.objects.order_by('-id').first()
    return f"{prefix}-{(last.id + 1) if last else 1:06d}"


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
        ('OTHER', 'Other'),
    ]

    name = models.CharField(max_length=100)
    category = models.ForeignKey(MedicineCategory, on_delete=models.PROTECT, related_name='medicines')
    manufacturer = models.CharField(max_length=100)
    medicine_form = models.CharField(max_length=20, choices=FORM_CHOICES)
    strength = models.CharField(max_length=50)  # e.g. 500mg, 250ml
    description = models.TextField(blank=True)
    reorder_level = models.PositiveIntegerField(default=10)
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ['name']

    def __str__(self):
        return f"{self.name} {self.strength} ({self.get_medicine_form_display()})"

    def usable_batches(self):
        return self.batches.filter(is_active=True, current_stock__gt=0,
                                   expiry_date__gt=timezone.localdate()).order_by('expiry_date')

    @property
    def total_stock(self):
        return self.usable_batches().aggregate(s=Sum('current_stock'))['s'] or 0

    @property
    def is_low_stock(self):
        return self.total_stock <= self.reorder_level

    @property
    def selling_price(self):
        batch = self.usable_batches().first()
        return batch.mrp if batch else None

    def allocate(self, quantity):
        """Pick batches first-expiry-first for `quantity` units. Returns [(batch, qty)] or None if short."""
        picks, remaining = [], quantity
        for batch in self.usable_batches():
            take = min(batch.current_stock, remaining)
            picks.append((batch, take))
            remaining -= take
            if remaining == 0:
                return picks
        return None


class MedicineBatch(models.Model):
    medicine = models.ForeignKey(Medicine, on_delete=models.PROTECT, related_name='batches')
    batch_number = models.CharField(max_length=50)
    expiry_date = models.DateField()
    manufacturing_date = models.DateField(null=True, blank=True)
    initial_stock = models.PositiveIntegerField()
    current_stock = models.IntegerField()
    purchase_price = models.DecimalField(max_digits=10, decimal_places=2)
    mrp = models.DecimalField(max_digits=10, decimal_places=2, verbose_name='MRP')
    is_active = models.BooleanField(default=True)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        unique_together = ['medicine', 'batch_number']
        ordering = ['expiry_date']
        verbose_name_plural = 'Medicine batches'

    def __str__(self):
        return f"{self.medicine.name} - Batch {self.batch_number} (exp {self.expiry_date:%m/%Y})"

    @property
    def is_expired(self):
        return self.expiry_date <= timezone.localdate()


class Sale(models.Model):
    PAYMENT_CHOICES = [
        ('CASH', 'Cash'),
        ('CARD', 'Card'),
        ('UPI', 'UPI'),
        ('CREDIT', 'Credit'),
        ('INSURANCE', 'Insurance'),
    ]

    patient = models.ForeignKey('reception.Patient', on_delete=models.PROTECT, null=True, blank=True, related_name='pharmacy_sales')
    customer_name = models.CharField(max_length=100, blank=True, help_text='For walk-in customers')
    prescription = models.ForeignKey('docter.Prescription', on_delete=models.PROTECT, null=True, blank=True, related_name='sales')
    bill_number = models.CharField(max_length=50, unique=True, editable=False)
    date = models.DateTimeField(auto_now_add=True)
    payment_type = models.CharField(max_length=10, choices=PAYMENT_CHOICES, default='CASH')
    total_amount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    discount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    net_amount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    paid_amount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-date']

    def __str__(self):
        return self.bill_number

    def save(self, *args, **kwargs):
        if not self.bill_number:
            self.bill_number = next_number(Sale, 'bill_number', 'SAL')
        super().save(*args, **kwargs)

    @property
    def balance(self):
        return self.net_amount - self.paid_amount

    @property
    def buyer(self):
        return self.patient.name if self.patient_id else (self.customer_name or 'Walk-in')

    @property
    def returned_amount(self):
        return self.salereturn_set.aggregate(s=Sum('total_amount'))['s'] or 0


class SaleItem(models.Model):
    sale = models.ForeignKey(Sale, on_delete=models.CASCADE, related_name='items')
    medicine_batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT)
    quantity = models.PositiveIntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return f"{self.medicine_batch.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        if self._state.adding:  # take stock only once, when the item is first saved
            self.medicine_batch.current_stock -= self.quantity
            self.medicine_batch.save(update_fields=['current_stock'])
        super().save(*args, **kwargs)

    @property
    def returned_qty(self):
        return SaleReturnItem.objects.filter(sale_return__sale=self.sale, medicine_batch=self.medicine_batch) \
            .aggregate(s=Sum('quantity'))['s'] or 0


class SaleReturn(models.Model):
    sale = models.ForeignKey(Sale, on_delete=models.PROTECT)
    return_number = models.CharField(max_length=50, unique=True, editable=False)
    date = models.DateTimeField(auto_now_add=True)
    reason = models.TextField()
    total_amount = models.DecimalField(max_digits=10, decimal_places=2, default=0)
    created_by = models.ForeignKey(User, on_delete=models.PROTECT, editable=False)

    class Meta:
        ordering = ['-date']

    def __str__(self):
        return self.return_number

    def save(self, *args, **kwargs):
        if not self.return_number:
            self.return_number = next_number(SaleReturn, 'return_number', 'SRT')
        super().save(*args, **kwargs)


class SaleReturnItem(models.Model):
    sale_return = models.ForeignKey(SaleReturn, on_delete=models.CASCADE, related_name='items')
    medicine_batch = models.ForeignKey(MedicineBatch, on_delete=models.PROTECT)
    quantity = models.PositiveIntegerField()
    price = models.DecimalField(max_digits=10, decimal_places=2)
    total = models.DecimalField(max_digits=10, decimal_places=2)

    def __str__(self):
        return f"{self.medicine_batch.medicine.name} x {self.quantity}"

    def save(self, *args, **kwargs):
        if self._state.adding:  # put stock back once
            self.medicine_batch.current_stock += self.quantity
            self.medicine_batch.save(update_fields=['current_stock'])
        super().save(*args, **kwargs)
