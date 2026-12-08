import datetime
from decimal import Decimal, InvalidOperation

from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db import transaction
from django.db.models import Count, F, Q, Sum
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse, reverse_lazy
from django.utils import timezone

from core.reports import date_range, money
from core.views import GenericCreate, GenericList, GenericUpdate, model_form
from docter.models import Prescription
from reception.models import Patient

from .models import Medicine, MedicineBatch, MedicineCategory, Sale, SaleItem, SaleReturn, SaleReturnItem

EXPIRY_WARNING_DAYS = 60


def to_decimal(value, default='0'):
    try:
        return Decimal(value or default)
    except InvalidOperation:
        return Decimal(default)


def build_sale(user, rows, *, patient=None, customer_name='', prescription=None, payment_type='CASH',
               discount=Decimal('0'), paid=None):
    """Create a Sale from [(medicine, qty)], taking stock first-expiry-first.

    Raises ValueError with a readable message if any medicine is short.
    """
    merged = {}
    for medicine, qty in rows:  # the same medicine on two rows is one request
        merged[medicine.pk] = (medicine, merged.get(medicine.pk, (medicine, 0))[1] + qty)
    plan = []
    for medicine, qty in merged.values():
        picks = medicine.allocate(qty)
        if picks is None:
            raise ValueError(f'Not enough stock for {medicine}: {medicine.total_stock} available, {qty} requested.')
        plan.extend(picks)
    if not plan:
        raise ValueError('Add at least one medicine.')
    total = sum((batch.mrp * qty for batch, qty in plan), Decimal('0'))
    discount = min(max(discount, Decimal('0')), total)
    net = total - discount
    with transaction.atomic():
        sale = Sale.objects.create(
            patient=patient, customer_name=customer_name, prescription=prescription, payment_type=payment_type,
            total_amount=total, discount=discount, net_amount=net,
            paid_amount=net if paid is None else min(paid, net), created_by=user,
        )
        for batch, qty in plan:
            SaleItem.objects.create(sale=sale, medicine_batch=batch, quantity=qty, price=batch.mrp, total=batch.mrp * qty)
        if prescription is not None:
            prescription.status = 'DISPENSED'
            prescription.save(update_fields=['status'])
    return sale


def rows_from_post(post):
    rows = []
    for med_id, qty in zip(post.getlist('medicine'), post.getlist('quantity')):
        if not med_id:
            continue
        try:
            qty = int(qty)
        except (TypeError, ValueError):
            raise ValueError('Quantities must be whole numbers.')
        if qty <= 0:
            continue
        medicine = Medicine.objects.filter(pk=med_id).first()
        if medicine is None:
            raise ValueError('Unknown medicine selected.')
        rows.append((medicine, qty))
    return rows


# --------------------------------------------------------------------------- dashboard

@login_required
def dashboard(request):
    today = timezone.localdate()
    sales_today = Sale.objects.filter(date__date=today)
    medicines = list(Medicine.objects.filter(is_active=True))
    expiring = MedicineBatch.objects.filter(is_active=True, current_stock__gt=0,
                                            expiry_date__lte=today + datetime.timedelta(days=EXPIRY_WARNING_DAYS))
    return render(request, 'pharmacy/dashboard.html', {
        'page_title': 'Pharmacy Dashboard',
        'cards': [
            ("Today's sales", money(sales_today.aggregate(s=Sum('net_amount'))['s']), 'fa-indian-rupee-sign'),
            ('Bills today', sales_today.count(), 'fa-receipt'),
            ('Prescriptions waiting', Prescription.objects.filter(status='PENDING').count(), 'fa-prescription'),
            ('Low stock items', sum(1 for m in medicines if m.is_low_stock), 'fa-triangle-exclamation'),
        ],
        'pending_prescriptions': Prescription.objects.filter(status='PENDING')
        .select_related('consultation__patient', 'consultation__doctor__user')[:8],
        'recent_sales': Sale.objects.select_related('patient')[:8],
        'expiring': expiring.select_related('medicine')[:8],
    })


# --------------------------------------------------------------------------- prescriptions

class PrescriptionList(GenericList):
    model = Prescription
    page_title = 'Doctor Prescriptions'
    columns = [('Rx #', 'pk'), ('Date', 'date'), ('Patient', 'consultation.patient.name'),
               ('Patient ID', 'consultation.patient.patient_id'), ('Doctor', 'consultation.doctor.name'),
               ('Items', 'medicines.count'), ('Status', 'status')]
    search_fields = ['consultation__patient__first_name', 'consultation__patient__last_name',
                     'consultation__patient__patient_id']
    status_field = 'status'
    row_actions = [('Dispense', 'pharmacy:process_prescription', 'fa-hand-holding-medical', 'btn-outline-success')]

    def get_queryset(self):
        qs = super().get_queryset().select_related('consultation__patient', 'consultation__doctor__user')
        if 'status' not in self.request.GET:
            qs = qs.filter(status='PENDING')
        return qs


@login_required
def process_prescription(request, prescription_id):
    prescription = get_object_or_404(Prescription.objects.select_related('consultation__patient',
                                                                         'consultation__doctor__user'), pk=prescription_id)
    if prescription.status != 'PENDING':
        sale = prescription.sales.first()
        messages.info(request, f'This prescription is {prescription.get_status_display().lower()}.')
        return redirect('pharmacy:sale_detail', sale_id=sale.pk) if sale else redirect('pharmacy:prescription_list')

    items = list(prescription.medicines.select_related('medicine'))
    if request.method == 'POST':
        try:
            rows = rows_from_post(request.POST)
            sale = build_sale(request.user, rows, patient=prescription.patient, prescription=prescription,
                              payment_type=request.POST.get('payment_type', 'CASH'),
                              discount=to_decimal(request.POST.get('discount')),
                              paid=to_decimal(request.POST.get('paid_amount'), None) if request.POST.get('paid_amount') else None)
        except ValueError as exc:
            messages.error(request, str(exc))
        else:
            messages.success(request, f'Prescription dispensed. Bill {sale.bill_number}.')
            return redirect('pharmacy:print_bill', sale_id=sale.pk)
    return render(request, 'pharmacy/process_prescription.html', {
        'page_title': f'Dispense Rx #{prescription.pk}', 'prescription': prescription,
        'lines': [{'item': i, 'stock': i.medicine.total_stock, 'price': i.medicine.selling_price} for i in items],
        'payment_choices': Sale.PAYMENT_CHOICES,
    })


@login_required
def cancel_prescription(request, prescription_id):
    prescription = get_object_or_404(Prescription, pk=prescription_id, status='PENDING')
    if request.method == 'POST':
        prescription.status = 'CANCELLED'
        prescription.save(update_fields=['status'])
        messages.success(request, 'Prescription marked as not dispensed.')
        return redirect('pharmacy:prescription_list')
    return render(request, 'core/confirm.html', {
        'page_title': 'Cancel prescription', 'back_url': reverse('pharmacy:process_prescription', args=[prescription.pk]),
        'message': f'Mark Rx #{prescription.pk} for {prescription.patient.name} as not dispensed (patient declined / bought elsewhere)?',
        'confirm_label': 'Mark not dispensed',
    })


# --------------------------------------------------------------------------- sales

@login_required
def create_sale(request):
    if request.method == 'POST':
        patient = Patient.objects.filter(pk=request.POST.get('patient')).first() if request.POST.get('patient') else None
        try:
            rows = rows_from_post(request.POST)
            sale = build_sale(request.user, rows, patient=patient, customer_name=request.POST.get('customer_name', ''),
                              payment_type=request.POST.get('payment_type', 'CASH'),
                              discount=to_decimal(request.POST.get('discount')),
                              paid=to_decimal(request.POST.get('paid_amount'), None) if request.POST.get('paid_amount') else None)
        except ValueError as exc:
            messages.error(request, str(exc))
        else:
            messages.success(request, f'Sale saved. Bill {sale.bill_number}.')
            return redirect('pharmacy:print_bill', sale_id=sale.pk)
    medicines = [m for m in Medicine.objects.filter(is_active=True) if m.total_stock > 0]
    return render(request, 'pharmacy/create_sale.html', {
        'page_title': 'New Sale', 'patients': Patient.objects.filter(is_active=True),
        'medicine_data': [{'id': m.pk, 'label': str(m), 'price': str(m.selling_price), 'stock': m.total_stock} for m in medicines],
        'payment_choices': Sale.PAYMENT_CHOICES,
    })


class SaleList(GenericList):
    model = Sale
    page_title = 'Sales'
    columns = [('Bill', 'bill_number'), ('Date', 'date'), ('Customer', 'buyer'), ('Payment', 'payment_type'),
               ('Total', 'total_amount'), ('Discount', 'discount'), ('Net', 'net_amount'), ('Paid', 'paid_amount')]
    search_fields = ['bill_number', 'patient__first_name', 'patient__last_name', 'customer_name']
    header_actions = [('New Sale', 'pharmacy:create_sale', 'fa-plus')]
    row_actions = [('View', 'pharmacy:sale_detail', 'fa-eye', 'btn-outline-primary'),
                   ('Print', 'pharmacy:print_bill', 'fa-print', 'btn-outline-secondary'),
                   ('Return', 'pharmacy:process_return', 'fa-rotate-left', 'btn-outline-warning')]

    def get_queryset(self):
        return super().get_queryset().select_related('patient')


@login_required
def sale_detail(request, sale_id):
    sale = get_object_or_404(Sale.objects.select_related('patient', 'prescription', 'created_by'), pk=sale_id)
    return render(request, 'pharmacy/sale_detail.html', {
        'page_title': f'Bill {sale.bill_number}', 'sale': sale,
        'items': sale.items.select_related('medicine_batch__medicine'),
        'returns': sale.salereturn_set.prefetch_related('items__medicine_batch__medicine'),
    })


@login_required
def print_bill(request, sale_id):
    sale = get_object_or_404(Sale.objects.select_related('patient'), pk=sale_id)
    return render(request, 'pharmacy/print_bill.html', {
        'sale': sale, 'items': sale.items.select_related('medicine_batch__medicine'),
    })


@login_required
def process_return(request, sale_id):
    sale = get_object_or_404(Sale.objects.select_related('patient'), pk=sale_id)
    items = list(sale.items.select_related('medicine_batch__medicine'))
    lines = [{'item': i, 'returnable': i.quantity - i.returned_qty} for i in items]
    if request.method == 'POST':
        chosen = []
        try:
            for line in lines:
                qty = int(request.POST.get(f'qty_{line["item"].pk}') or 0)
                if qty < 0 or qty > line['returnable']:
                    raise ValueError(f'You can return at most {line["returnable"]} of {line["item"].medicine_batch.medicine.name}.')
                if qty:
                    chosen.append((line['item'], qty))
        except ValueError as exc:
            messages.error(request, str(exc) if 'return' in str(exc) else 'Quantities must be whole numbers.')
        else:
            reason = request.POST.get('reason', '').strip()
            if not chosen:
                messages.error(request, 'Enter a quantity to return.')
            elif not reason:
                messages.error(request, 'Enter the reason for the return.')
            else:
                with transaction.atomic():
                    ret = SaleReturn.objects.create(sale=sale, reason=reason, created_by=request.user)
                    total = Decimal('0')
                    for item, qty in chosen:
                        SaleReturnItem.objects.create(sale_return=ret, medicine_batch=item.medicine_batch, quantity=qty,
                                                      price=item.price, total=item.price * qty)
                        total += item.price * qty
                    ret.total_amount = total
                    ret.save(update_fields=['total_amount'])
                messages.success(request, f'Return {ret.return_number} saved. Refund {money(total)}; stock restored.')
                return redirect('pharmacy:sale_detail', sale_id=sale.pk)
    return render(request, 'pharmacy/process_return.html', {'page_title': f'Return — {sale.bill_number}',
                                                            'sale': sale, 'lines': lines})


class ReturnList(GenericList):
    model = SaleReturn
    page_title = 'Sales Returns'
    columns = [('Return #', 'return_number'), ('Date', 'date'), ('Bill', 'sale.bill_number'),
               ('Customer', 'sale.buyer'), ('Reason', 'reason'), ('Refund', 'total_amount')]
    search_fields = ['return_number', 'sale__bill_number']

    def get_queryset(self):
        return super().get_queryset().select_related('sale__patient')


# --------------------------------------------------------------------------- medicines & stock

MedicineForm = model_form(Medicine, ['name', 'category', 'manufacturer', 'medicine_form', 'strength', 'reorder_level',
                                     'description', 'is_active'])


class MedicineList(GenericList):
    model = Medicine
    page_title = 'Medicines'
    columns = [('Name', 'name'), ('Strength', 'strength'), ('Form', 'medicine_form'), ('Category', 'category'),
               ('Manufacturer', 'manufacturer'), ('In stock', 'total_stock'), ('MRP', 'selling_price'),
               ('Reorder at', 'reorder_level'), ('Active', 'is_active')]
    search_fields = ['name', 'manufacturer', 'category__name']
    header_actions = [('Add Medicine', 'pharmacy:add_medicine', 'fa-plus'), ('Add Stock', 'pharmacy:add_stock', 'fa-boxes-stacked')]
    row_actions = [('Edit', 'pharmacy:edit_medicine', 'fa-pen', 'btn-outline-primary')]

    def get_queryset(self):
        return super().get_queryset().select_related('category')


class AddMedicine(GenericCreate):
    model = Medicine
    form_class = MedicineForm
    page_title = 'Add Medicine'
    success_url = reverse_lazy('pharmacy:medicine_list')
    back_url = reverse_lazy('pharmacy:medicine_list')


class EditMedicine(GenericUpdate):
    model = Medicine
    form_class = MedicineForm
    page_title = 'Edit Medicine'
    pk_url_kwarg = 'medicine_id'
    success_url = reverse_lazy('pharmacy:medicine_list')
    back_url = reverse_lazy('pharmacy:medicine_list')


class CategoryList(GenericList):
    model = MedicineCategory
    page_title = 'Medicine Categories'
    columns = [('Name', 'name'), ('Description', 'description'), ('Medicines', 'medicines.count'), ('Active', 'is_active')]
    search_fields = ['name']
    header_actions = [('Add Category', 'pharmacy:add_category', 'fa-plus')]
    row_actions = [('Edit', 'pharmacy:edit_category', 'fa-pen', 'btn-outline-primary')]


CategoryForm = model_form(MedicineCategory, ['name', 'description', 'is_active'])


class AddCategory(GenericCreate):
    model = MedicineCategory
    form_class = CategoryForm
    page_title = 'Add Category'
    success_url = reverse_lazy('pharmacy:category_list')
    back_url = reverse_lazy('pharmacy:category_list')


class EditCategory(GenericUpdate):
    model = MedicineCategory
    form_class = CategoryForm
    page_title = 'Edit Category'
    success_url = reverse_lazy('pharmacy:category_list')
    back_url = reverse_lazy('pharmacy:category_list')


BATCH_COLUMNS = [('Medicine', 'medicine'), ('Batch', 'batch_number'), ('Expiry', 'expiry_date'),
                 ('Stock', 'current_stock'), ('Received', 'initial_stock'), ('Cost', 'purchase_price'), ('MRP', 'mrp'),
                 ('Active', 'is_active')]


class StockList(GenericList):
    model = MedicineBatch
    page_title = 'Stock (batches)'
    columns = BATCH_COLUMNS
    search_fields = ['medicine__name', 'batch_number']
    header_actions = [('Add Stock', 'pharmacy:add_stock', 'fa-plus')]
    row_actions = [('Edit', 'pharmacy:edit_stock', 'fa-pen', 'btn-outline-primary')]

    def get_queryset(self):
        qs = super().get_queryset().select_related('medicine')
        return qs if self.request.GET.get('q') else qs.filter(current_stock__gt=0)


class AddStock(GenericCreate):
    model = MedicineBatch
    form_class = model_form(MedicineBatch, ['medicine', 'batch_number', 'manufacturing_date', 'expiry_date',
                                            'initial_stock', 'purchase_price', 'mrp'])
    page_title = 'Add Stock (manual batch entry)'
    success_url = reverse_lazy('pharmacy:stock_list')
    back_url = reverse_lazy('pharmacy:stock_list')

    def form_valid(self, form):
        if form.cleaned_data['expiry_date'] <= timezone.localdate():
            form.add_error('expiry_date', 'This batch has already expired.')
            return self.form_invalid(form)
        form.instance.current_stock = form.cleaned_data['initial_stock']
        return super().form_valid(form)

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx['form_title'] = 'Add stock — supplier purchases are better entered in Accounts → Purchase Entry'
        return ctx


class EditStock(GenericUpdate):
    model = MedicineBatch
    form_class = model_form(MedicineBatch, ['batch_number', 'expiry_date', 'current_stock', 'purchase_price', 'mrp', 'is_active'])
    page_title = 'Edit Batch'
    success_url = reverse_lazy('pharmacy:stock_list')
    back_url = reverse_lazy('pharmacy:stock_list')


@login_required
def low_stock(request):
    rows = [m for m in Medicine.objects.filter(is_active=True).select_related('category') if m.is_low_stock]
    return render(request, 'core/report.html', {
        'page_title': 'Low Stock', 'tables': [{
            'title': f'{len(rows)} medicine(s) at or below reorder level',
            'headers': ['Medicine', 'Category', 'In stock', 'Reorder level', 'Manufacturer'],
            'rows': [(str(m), m.category, m.total_stock, m.reorder_level, m.manufacturer) for m in rows],
            'empty': 'Every medicine is above its reorder level.',
        }],
    })


@login_required
def expiring_stock(request):
    today = timezone.localdate()
    days = int(request.GET.get('days') or EXPIRY_WARNING_DAYS)
    batches = MedicineBatch.objects.filter(is_active=True, current_stock__gt=0,
                                           expiry_date__lte=today + datetime.timedelta(days=days)).select_related('medicine')
    return render(request, 'core/report.html', {
        'page_title': f'Expired / expiring within {days} days',
        'tables': [{
            'title': 'Batches', 'headers': ['Medicine', 'Batch', 'Expiry', 'Days left', 'Stock', 'Stock value (cost)'],
            'rows': [(b.medicine, b.batch_number, b.expiry_date.strftime('%d %b %Y'),
                      'EXPIRED' if b.is_expired else (b.expiry_date - today).days, b.current_stock,
                      money(b.purchase_price * b.current_stock)) for b in batches],
            'empty': 'No batches expiring in this window.',
        }],
    })


@login_required
def sales_report(request):
    start, end = date_range(request)
    sales = Sale.objects.filter(date__date__range=(start, end))
    returns = SaleReturn.objects.filter(date__date__range=(start, end))
    items = SaleItem.objects.filter(sale__in=sales)
    top = items.values('medicine_batch__medicine__name').annotate(qty=Sum('quantity'), amount=Sum('total')).order_by('-amount')[:15]
    daily = sales.values('date__date').annotate(n=Count('id'), amount=Sum('net_amount')).order_by('date__date')
    cost = sum((i.medicine_batch.purchase_price * i.quantity for i in items.select_related('medicine_batch')), Decimal('0'))
    net = sales.aggregate(s=Sum('net_amount'))['s'] or Decimal('0')
    return render(request, 'core/report.html', {
        'page_title': 'Pharmacy Sales Report', 'filter': 'range', 'start': start, 'end': end,
        'cards': [
            ('Net sales', money(net), 'fa-indian-rupee-sign'),
            ('Bills', sales.count(), 'fa-receipt'),
            ('Returns', money(returns.aggregate(s=Sum('total_amount'))['s']), 'fa-rotate-left'),
            ('Gross margin', money(net - cost), 'fa-chart-line'),
        ],
        'tables': [
            {'title': 'Daily sales', 'headers': ['Date', 'Bills', 'Amount'], 'width': 'col-lg-5',
             'rows': [(r['date__date'].strftime('%d %b %Y'), r['n'], money(r['amount'])) for r in daily]},
            {'title': 'Top medicines', 'headers': ['Medicine', 'Qty', 'Amount'], 'width': 'col-lg-7',
             'rows': [(r['medicine_batch__medicine__name'], r['qty'], money(r['amount'])) for r in top]},
            {'title': 'By payment type', 'headers': ['Payment', 'Bills', 'Amount'],
             'rows': [(dict(Sale.PAYMENT_CHOICES)[r['payment_type']], r['n'], money(r['amount']))
                      for r in sales.values('payment_type').annotate(n=Count('id'), amount=Sum('net_amount'))]},
        ],
    })
