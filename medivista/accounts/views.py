import csv
import datetime
from decimal import Decimal, InvalidOperation

from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db import IntegrityError, transaction
from django.db.models import Count, Sum
from django.http import HttpResponse
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse, reverse_lazy
from django.utils import timezone

from admin_dashboard.models import Expense
from core.reports import date_range, money
from core.revenue import income_breakdown, totals
from core.views import GenericCreate, GenericList, GenericUpdate, model_form
from pharmacy.models import Medicine, Sale

from .models import (Ledger, MedicinePurchase, MedicinePurchaseItem, MedicinePurchaseReturn,
                     MedicinePurchaseReturnItem, Transaction, Vendor)


def dec(value, default='0'):
    try:
        return Decimal(str(value).strip() or default)
    except (InvalidOperation, AttributeError):
        raise ValueError(f'"{value}" is not a valid amount.')


@login_required
def dashboard(request):
    today = timezone.localdate()
    month = totals(today.replace(day=1), today)
    vendors = [v for v in Vendor.objects.filter(is_active=True) if v.balance > 0]
    return render(request, 'accounts/dashboard.html', {
        'page_title': 'Accounts Dashboard',
        'cards': [
            ('Income this month', money(month['total_income']), 'fa-arrow-trend-up'),
            ('Expenses this month', money(month['total_expense']), 'fa-arrow-trend-down'),
            ('Net this month', money(month['net']), 'fa-scale-balanced'),
            ('Owed to vendors', money(sum((v.balance for v in vendors), Decimal('0'))), 'fa-hand-holding-dollar'),
        ],
        'income': month['income'],
        'payables': sorted(vendors, key=lambda v: -v.balance)[:8],
        'recent_purchases': MedicinePurchase.objects.select_related('vendor')[:8],
        'recent_transactions': Transaction.objects.select_related('ledger')[:8],
    })


# --------------------------------------------------------------------------- purchases

class PurchaseList(GenericList):
    model = MedicinePurchase
    page_title = 'Medicine Purchases'
    columns = [('Invoice', 'invoice_number'), ('Invoice date', 'invoice_date'), ('Vendor', 'vendor'),
               ('Items', 'items.count'), ('Total', 'total_amount'), ('Paid', 'paid_amount'), ('Payment', 'payment_status')]
    search_fields = ['invoice_number', 'vendor__name']
    header_actions = [('Purchase Entry', 'accounts:purchase_entry', 'fa-plus')]
    row_actions = [('View', 'accounts:purchase_detail', 'fa-eye', 'btn-outline-primary'),
                   ('Return', 'accounts:process_return', 'fa-rotate-left', 'btn-outline-warning')]

    def get_queryset(self):
        return super().get_queryset().select_related('vendor')


@login_required
def purchase_entry(request):
    if request.method == 'POST':
        try:
            vendor = Vendor.objects.get(pk=request.POST.get('vendor'))
            invoice = request.POST.get('invoice_number', '').strip()
            if not invoice:
                raise ValueError('Enter the supplier invoice number.')
            rows = list(zip(request.POST.getlist('medicine'), request.POST.getlist('batch_number'),
                            request.POST.getlist('expiry_date'), request.POST.getlist('quantity'),
                            request.POST.getlist('purchase_price'), request.POST.getlist('mrp'),
                            request.POST.getlist('gst_percentage')))
            rows = [r for r in rows if r[0]]
            if not rows:
                raise ValueError('Add at least one item.')
            items, subtotal, gst_total = [], Decimal('0'), Decimal('0')
            for med, batch, expiry, qty, price, mrp, gst in rows:
                qty = int(qty)
                price, mrp, gst = dec(price), dec(mrp), dec(gst or 0)
                expiry_date = datetime.date.fromisoformat(expiry)
                if qty <= 0 or not batch.strip():
                    raise ValueError('Every item needs a batch number and a quantity above zero.')
                if expiry_date <= timezone.localdate():
                    raise ValueError(f'Batch {batch} has already expired.')
                line = price * qty
                tax = (line * gst / 100).quantize(Decimal('0.01'))
                items.append(dict(medicine=Medicine.objects.get(pk=med), batch_number=batch.strip(), expiry_date=expiry_date,
                                  quantity=qty, purchase_price=price, mrp=mrp, gst_percentage=gst, total=line + tax))
                subtotal += line
                gst_total += tax
            discount = dec(request.POST.get('discount') or 0)
            total = subtotal + gst_total - discount
            paid = dec(request.POST.get('paid_amount') or 0)
            payment_type = request.POST.get('payment_type', 'CASH')
            with transaction.atomic():
                purchase = MedicinePurchase.objects.create(
                    vendor=vendor, invoice_number=invoice,
                    invoice_date=datetime.date.fromisoformat(request.POST.get('invoice_date') or timezone.localdate().isoformat()),
                    payment_type=payment_type, total_amount=total, gst_amount=gst_total, discount=discount,
                    paid_amount=min(paid, total), description=request.POST.get('description', ''), created_by=request.user)
                for item in items:
                    MedicinePurchaseItem.objects.create(purchase=purchase, **item)
        except Vendor.DoesNotExist:
            messages.error(request, 'Choose a vendor.')
        except Medicine.DoesNotExist:
            messages.error(request, 'Unknown medicine in one of the rows.')
        except IntegrityError:
            messages.error(request, 'An invoice with this number already exists.')
        except ValueError as exc:
            messages.error(request, str(exc) if str(exc) else 'Check the dates and quantities.')
        else:
            messages.success(request, f'Purchase {purchase.invoice_number} saved; {len(items)} batch(es) added to pharmacy stock.')
            return redirect('accounts:purchase_detail', purchase_id=purchase.pk)
    return render(request, 'accounts/purchase_entry.html', {
        'page_title': 'Purchase Entry', 'vendors': Vendor.objects.filter(is_active=True),
        'medicines': Medicine.objects.filter(is_active=True), 'today': timezone.localdate(),
        'payment_choices': MedicinePurchase.PAYMENT_CHOICES,
    })


@login_required
def purchase_detail(request, purchase_id):
    purchase = get_object_or_404(MedicinePurchase.objects.select_related('vendor', 'created_by'), pk=purchase_id)
    return render(request, 'accounts/purchase_detail.html', {
        'page_title': f'Purchase {purchase.invoice_number}', 'purchase': purchase,
        'items': purchase.items.select_related('medicine', 'batch'),
        'returns': purchase.returns.prefetch_related('items__medicine'),
    })


@login_required
def record_payment(request, purchase_id):
    purchase = get_object_or_404(MedicinePurchase, pk=purchase_id)
    if request.method == 'POST':
        try:
            amount = dec(request.POST.get('amount'))
        except ValueError as exc:
            messages.error(request, str(exc))
        else:
            if amount <= 0 or amount > purchase.balance:
                messages.error(request, f'Enter an amount between 0 and {purchase.balance}.')
            else:
                purchase.paid_amount += amount
                purchase.save(update_fields=['paid_amount'])
                messages.success(request, f'Payment of {money(amount)} recorded.')
    return redirect('accounts:purchase_detail', purchase_id=purchase.pk)


@login_required
def process_return(request, purchase_id):
    purchase = get_object_or_404(MedicinePurchase.objects.select_related('vendor'), pk=purchase_id)
    items = list(purchase.items.select_related('medicine', 'batch'))
    returned = {}
    for r in MedicinePurchaseReturnItem.objects.filter(purchase_return__purchase=purchase):
        returned[r.purchase_item_id] = returned.get(r.purchase_item_id, 0) + r.quantity
    lines = []
    for i in items:
        in_stock = i.batch.current_stock if i.batch else 0
        lines.append({'item': i, 'returnable': max(0, min(i.quantity - returned.get(i.pk, 0), in_stock))})
    if request.method == 'POST':
        chosen = []
        try:
            for line in lines:
                qty = int(request.POST.get(f'qty_{line["item"].pk}') or 0)
                if qty < 0 or qty > line['returnable']:
                    raise ValueError(f'At most {line["returnable"]} of {line["item"].medicine.name} can be returned.')
                if qty:
                    chosen.append((line['item'], qty))
        except ValueError as exc:
            messages.error(request, str(exc) if 'returned' in str(exc) else 'Quantities must be whole numbers.')
        else:
            reason = request.POST.get('reason', '').strip()
            if not chosen or not reason:
                messages.error(request, 'Enter at least one quantity and the reason.')
            else:
                with transaction.atomic():
                    ret = MedicinePurchaseReturn.objects.create(purchase=purchase, reason=reason, created_by=request.user)
                    total = Decimal('0')
                    for item, qty in chosen:
                        MedicinePurchaseReturnItem.objects.create(
                            purchase_return=ret, purchase_item=item, medicine=item.medicine, batch_number=item.batch_number,
                            quantity=qty, price=item.purchase_price, total=item.purchase_price * qty)
                        total += item.purchase_price * qty
                    ret.total_amount = total
                    ret.save(update_fields=['total_amount'])
                messages.success(request, f'Return {ret.return_number} saved ({money(total)}). Stock reduced.')
                return redirect('accounts:purchase_detail', purchase_id=purchase.pk)
    return render(request, 'accounts/process_return.html', {'page_title': f'Return to {purchase.vendor.name}',
                                                            'purchase': purchase, 'lines': lines})


class PurchaseReturnList(GenericList):
    model = MedicinePurchaseReturn
    page_title = 'Purchase Returns'
    columns = [('Return #', 'return_number'), ('Date', 'return_date'), ('Invoice', 'purchase.invoice_number'),
               ('Vendor', 'purchase.vendor'), ('Reason', 'reason'), ('Amount', 'total_amount')]
    search_fields = ['return_number', 'purchase__invoice_number', 'purchase__vendor__name']

    def get_queryset(self):
        return super().get_queryset().select_related('purchase__vendor')


# --------------------------------------------------------------------------- vendors

VendorForm = model_form(Vendor, ['name', 'contact_person', 'contact', 'email', 'gst_number', 'drug_license', 'address', 'is_active'])


class VendorList(GenericList):
    model = Vendor
    page_title = 'Vendors'
    columns = [('Name', 'name'), ('Contact person', 'contact_person'), ('Phone', 'contact'), ('GST', 'gst_number'),
               ('Drug licence', 'drug_license'), ('Balance owed', 'balance'), ('Active', 'is_active')]
    search_fields = ['name', 'contact_person', 'gst_number']
    header_actions = [('Add Vendor', 'accounts:add_vendor', 'fa-plus')]
    row_actions = [('Edit', 'accounts:edit_vendor', 'fa-pen', 'btn-outline-primary')]


class AddVendor(GenericCreate):
    model = Vendor
    form_class = VendorForm
    page_title = 'Add Vendor'
    success_url = reverse_lazy('accounts:vendor_list')
    back_url = reverse_lazy('accounts:vendor_list')


class EditVendor(GenericUpdate):
    model = Vendor
    form_class = VendorForm
    page_title = 'Edit Vendor'
    success_url = reverse_lazy('accounts:vendor_list')
    back_url = reverse_lazy('accounts:vendor_list')


# --------------------------------------------------------------------------- ledgers & transactions

LedgerForm = model_form(Ledger, ['name', 'account_type', 'opening_balance', 'is_active'])


class LedgerList(GenericList):
    model = Ledger
    page_title = 'Ledgers'
    columns = [('Ledger', 'name'), ('Type', 'account_type'), ('Opening', 'opening_balance'), ('Balance', 'balance'),
               ('Active', 'is_active')]
    search_fields = ['name']
    status_field = 'account_type'
    header_actions = [('Add Ledger', 'accounts:add_ledger', 'fa-plus')]
    row_actions = [('Statement', 'accounts:ledger_detail', 'fa-book-open', 'btn-outline-primary'),
                   ('Edit', 'accounts:edit_ledger', 'fa-pen', 'btn-outline-secondary')]


class AddLedger(GenericCreate):
    model = Ledger
    form_class = LedgerForm
    page_title = 'Add Ledger'
    success_url = reverse_lazy('accounts:ledger_list')
    back_url = reverse_lazy('accounts:ledger_list')


class EditLedger(GenericUpdate):
    model = Ledger
    form_class = LedgerForm
    page_title = 'Edit Ledger'
    success_url = reverse_lazy('accounts:ledger_list')
    back_url = reverse_lazy('accounts:ledger_list')


@login_required
def ledger_detail(request, ledger_id):
    ledger = get_object_or_404(Ledger, pk=ledger_id)
    running, rows = ledger.opening_balance, []
    sign = 1 if ledger.account_type in ('ASSET', 'EXPENSE') else -1
    for t in ledger.transactions.order_by('date', 'id'):
        running += sign * (t.debit - t.credit)
        rows.append((t.date.strftime('%d %b %Y'), t.reference_no, t.description, money(t.debit) if t.debit else '',
                     money(t.credit) if t.credit else '', money(running)))
    return render(request, 'core/report.html', {
        'page_title': f'Ledger — {ledger}',
        'cards': [('Opening balance', money(ledger.opening_balance), 'fa-flag'), ('Balance', money(ledger.balance), 'fa-scale-balanced')],
        'tables': [{'title': 'Statement', 'headers': ['Date', 'Ref', 'Description', 'Debit', 'Credit', 'Balance'], 'rows': rows}],
    })


TransactionForm = model_form(Transaction, ['ledger', 'date', 'description', 'debit', 'credit'])


class TransactionList(GenericList):
    model = Transaction
    page_title = 'Transactions'
    template_name = 'accounts/transaction_list.html'
    columns = [('Date', 'date'), ('Ref', 'reference_no'), ('Ledger', 'ledger'), ('Description', 'description'),
               ('Debit', 'debit'), ('Credit', 'credit')]
    search_fields = ['reference_no', 'description', 'ledger__name']
    header_actions = [('Add Transaction', 'accounts:add_transaction', 'fa-plus')]

    def get_queryset(self):
        return super().get_queryset().select_related('ledger')


class AddTransaction(GenericCreate):
    model = Transaction
    form_class = TransactionForm
    page_title = 'Add Transaction'
    success_url = reverse_lazy('accounts:transaction_list')
    back_url = reverse_lazy('accounts:transaction_list')

    def form_valid(self, form):
        d, c = form.cleaned_data['debit'], form.cleaned_data['credit']
        if (d > 0) == (c > 0):
            form.add_error(None, 'Enter either a debit or a credit amount (not both, not neither).')
            return self.form_invalid(form)
        return super().form_valid(form)


@login_required
def export_transactions(request):
    response = HttpResponse(content_type='text/csv')
    response['Content-Disposition'] = f'attachment; filename="transactions-{timezone.localdate()}.csv"'
    writer = csv.writer(response)
    writer.writerow(['Date', 'Reference', 'Ledger', 'Type', 'Description', 'Debit', 'Credit'])
    for t in Transaction.objects.select_related('ledger').order_by('date', 'id'):
        writer.writerow([t.date, t.reference_no, t.ledger.name, t.ledger.account_type, t.description, t.debit, t.credit])
    return response


# --------------------------------------------------------------------------- expenses (shared with admin)

ExpenseForm = model_form(Expense, ['title', 'department', 'category', 'amount', 'date', 'bill_number', 'description'])


class ExpenseList(GenericList):
    model = Expense
    page_title = 'Expenses'
    columns = [('Date', 'date'), ('Title', 'title'), ('Category', 'category'), ('Department', 'department'),
               ('Bill No.', 'bill_number'), ('Amount', 'amount')]
    search_fields = ['title', 'bill_number', 'category__name']
    header_actions = [('Add Expense', 'accounts:add_expense', 'fa-plus')]

    def get_queryset(self):
        return super().get_queryset().select_related('category', 'department')


class AddExpense(GenericCreate):
    model = Expense
    form_class = ExpenseForm
    page_title = 'Add Expense'
    success_url = reverse_lazy('accounts:expense_list')
    back_url = reverse_lazy('accounts:expense_list')

    def get_initial(self):
        return {'date': timezone.localdate()}


# --------------------------------------------------------------------------- statements & reports

@login_required
def income_statement(request):
    start, end = date_range(request)
    t = totals(start, end)
    return render(request, 'core/report.html', {
        'page_title': 'Income Statement', 'filter': 'range', 'start': start, 'end': end,
        'cards': [('Income', money(t['total_income']), 'fa-arrow-trend-up'),
                  ('Expenses', money(t['total_expense']), 'fa-arrow-trend-down'),
                  ('Net profit / loss', money(t['net']), 'fa-scale-balanced')],
        'tables': [
            {'title': 'Income', 'headers': ['Source', 'Amount'], 'width': 'col-lg-6',
             'rows': [(k, money(v)) for k, v in t['income']] + [('Total income', money(t['total_income']))]},
            {'title': 'Expenses', 'headers': ['Head', 'Amount'], 'width': 'col-lg-6',
             'rows': [(k, money(v)) for k, v in t['expense']] + [('Total expenses', money(t['total_expense']))]},
        ],
    })


@login_required
def cash_flow(request):
    start, end = date_range(request)
    rows, day = [], start
    total_in = total_out = Decimal('0')
    while day <= end:
        inflow = sum((v for _, v in income_breakdown(day, day)), Decimal('0'))
        outflow = (Expense.objects.filter(date=day).aggregate(s=Sum('amount'))['s'] or Decimal('0')) + \
            (MedicinePurchase.objects.filter(invoice_date=day).aggregate(s=Sum('paid_amount'))['s'] or Decimal('0'))
        if inflow or outflow:
            rows.append((day.strftime('%d %b %Y'), money(inflow), money(outflow), money(inflow - outflow)))
        total_in += inflow
        total_out += outflow
        day += datetime.timedelta(days=1)
    return render(request, 'core/report.html', {
        'page_title': 'Cash Flow', 'filter': 'range', 'start': start, 'end': end,
        'cards': [('Money in', money(total_in), 'fa-arrow-down'), ('Money out', money(total_out), 'fa-arrow-up'),
                  ('Net cash flow', money(total_in - total_out), 'fa-scale-balanced')],
        'tables': [{'title': 'Daily', 'headers': ['Date', 'In', 'Out', 'Net'], 'rows': rows}],
    })


@login_required
def balance_sheet(request):
    groups = {}
    for ledger in Ledger.objects.filter(is_active=True):
        groups.setdefault(ledger.get_account_type_display(), []).append((ledger.name, money(ledger.balance)))
    payables = sum((v.balance for v in Vendor.objects.all()), Decimal('0'))
    return render(request, 'core/report.html', {
        'page_title': 'Ledger Balances',
        'cards': [('Owed to vendors', money(payables), 'fa-hand-holding-dollar')],
        'tables': [{'title': title, 'headers': ['Ledger', 'Balance'], 'width': 'col-lg-6', 'rows': rows}
                   for title, rows in groups.items()] or [{'title': 'Ledgers', 'headers': ['Ledger', 'Balance'], 'rows': []}],
    })


@login_required
def purchase_report(request):
    start, end = date_range(request)
    purchases = MedicinePurchase.objects.filter(invoice_date__range=(start, end))
    by_vendor = purchases.values('vendor__name').annotate(n=Count('id'), total=Sum('total_amount'), paid=Sum('paid_amount')).order_by('-total')
    return render(request, 'core/report.html', {
        'page_title': 'Purchase Report', 'filter': 'range', 'start': start, 'end': end,
        'cards': [('Purchases', purchases.count(), 'fa-truck'),
                  ('Total', money(purchases.aggregate(s=Sum('total_amount'))['s']), 'fa-indian-rupee-sign'),
                  ('GST', money(purchases.aggregate(s=Sum('gst_amount'))['s']), 'fa-percent')],
        'tables': [{'title': 'By vendor', 'headers': ['Vendor', 'Invoices', 'Total', 'Paid', 'Balance'],
                    'rows': [(r['vendor__name'], r['n'], money(r['total']), money(r['paid']), money(r['total'] - r['paid'])) for r in by_vendor]}],
    })


@login_required
def sales_report(request):
    return redirect(reverse('pharmacy:sales_report') + ('?' + request.GET.urlencode() if request.GET else ''))
