"""Hospital-wide income and expense figures for a date range.

Used by the admin dashboard, admin reports and the accounts statements so every
page shows the same numbers.
"""
from decimal import Decimal

from django.db.models import Sum


def _sum(qs, field):
    return qs.aggregate(s=Sum(field))['s'] or Decimal('0')


def income_breakdown(start, end):
    """Return an ordered list of (source, amount) for dates start..end inclusive."""
    from admit.models import Admission
    from icu.models import ICUAdmission
    from lab.models import LabTest
    from pharmacy.models import Sale, SaleReturn
    from reception.models import Token
    from scaning.models import ScanTest
    from x_ray.models import XRayTest

    ward = sum((a.total_bill for a in Admission.objects.filter(
        status='DISCHARGED', discharge_date__date__range=(start, end)).select_related('room')), Decimal('0'))
    icu = sum((a.total_bill for a in ICUAdmission.objects.filter(
        discharge_date__date__range=(start, end)).exclude(status='ADMITTED').select_related('room')), Decimal('0'))
    pharmacy = _sum(Sale.objects.filter(date__date__range=(start, end)), 'net_amount') - \
        _sum(SaleReturn.objects.filter(date__date__range=(start, end)), 'total_amount')

    return [
        ('OP Consultation', _sum(Token.objects.filter(date__range=(start, end), is_paid=True)
                                 .exclude(status='CANCELLED'), 'fee')),
        ('Laboratory', _sum(LabTest.objects.filter(test_date__date__range=(start, end)).exclude(status='CANCELLED'), 'fee')),
        ('X-Ray', _sum(XRayTest.objects.filter(ordered_date__date__range=(start, end)).exclude(status='CANCELLED'), 'fee')),
        ('Scanning', _sum(ScanTest.objects.filter(test_date__date__range=(start, end)).exclude(status='CANCELLED'), 'fee')),
        ('Pharmacy', pharmacy),
        ('In-Patient (discharged)', ward),
        ('ICU (discharged)', icu),
    ]


def expense_breakdown(start, end):
    """Return an ordered list of (head, amount) for dates start..end inclusive."""
    from accounts.models import MedicinePurchase, MedicinePurchaseReturn
    from admin_dashboard.models import Expense

    rows = [
        (row['category__name'], row['total'])
        for row in Expense.objects.filter(date__range=(start, end))
        .values('category__name').annotate(total=Sum('amount')).order_by('category__name')
    ]
    purchases = _sum(MedicinePurchase.objects.filter(invoice_date__range=(start, end)), 'total_amount') - \
        _sum(MedicinePurchaseReturn.objects.filter(return_date__date__range=(start, end)), 'total_amount')
    rows.append(('Medicine Purchases', purchases))
    return rows


def totals(start, end):
    income = income_breakdown(start, end)
    expense = expense_breakdown(start, end)
    total_income = sum((v for _, v in income), Decimal('0'))
    total_expense = sum((v for _, v in expense), Decimal('0'))
    return {
        'income': income, 'expense': expense,
        'total_income': total_income, 'total_expense': total_expense,
        'net': total_income - total_expense,
    }
