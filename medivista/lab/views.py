import json
from decimal import Decimal, InvalidOperation

from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db.models import Count, Q, Sum
from django.shortcuts import get_object_or_404, redirect, render
from django.utils import timezone

from core.reports import money, parse_date, selected_date, selected_month
from reception.models import Patient

from .models import LabTest

ACTIVE = ['PENDING', 'SAMPLE_COLLECTED', 'IN_PROGRESS']


def outside_range(value, normal_range):
    """True when a numeric value is outside a 'min-max' normal range."""
    try:
        low, high = (Decimal(x.strip()) for x in normal_range.split('-', 1))
        return not (low <= Decimal(value) <= high)
    except (InvalidOperation, ValueError, AttributeError, TypeError):
        return False


@login_required
def dashboard(request):
    today = timezone.localdate()
    active = LabTest.objects.filter(status__in=ACTIVE).select_related('patient')
    return render(request, 'lab/dashboard.html', {
        'page_title': 'Laboratory Dashboard',
        'pending_tests': active[:12],
        'recent_completed': LabTest.objects.filter(status='COMPLETED').select_related('patient').order_by('-completed_at')[:8],
        'pending_count': active.filter(status__in=['PENDING', 'SAMPLE_COLLECTED']).count(),
        'in_progress_count': active.filter(status='IN_PROGRESS').count(),
        'completed_count': LabTest.objects.filter(status='COMPLETED', completed_at__date=today).count(),
        'urgent_count': active.filter(is_urgent=True).count(),
    })


@login_required
def test_list(request):
    tests = LabTest.objects.select_related('patient')
    day = parse_date(request.GET.get('date'))
    if day:
        tests = tests.filter(test_date__date=day)
    if request.GET.get('status'):
        tests = tests.filter(status=request.GET['status'])
    q = request.GET.get('q', '').strip()
    if q:
        tests = tests.filter(Q(test_name__icontains=q) | Q(patient__first_name__icontains=q) |
                             Q(patient__last_name__icontains=q) | Q(patient__patient_id__icontains=q))
    return render(request, 'lab/test_list.html', {
        'page_title': 'Laboratory Tests', 'tests': tests[:200], 'selected_date': day,
        'current_status': request.GET.get('status', ''),
        'pending_count': tests.filter(status__in=ACTIVE).count(),
        'completed_count': tests.filter(status='COMPLETED').count(),
        'abnormal_count': tests.filter(is_abnormal=True).count(),
    })


@login_required
def new_test(request):
    if request.method == 'POST':
        patient = Patient.objects.filter(pk=request.POST.get('patient')).first()
        name = request.POST.get('test_name', '').strip()
        if not patient or not name:
            messages.error(request, 'Choose a patient and enter the test name.')
        else:
            try:
                fee = Decimal(request.POST.get('fee') or 0)
            except InvalidOperation:
                fee = Decimal(0)
            test = LabTest.objects.create(
                patient=patient, test_name=name, normal_range=request.POST.get('normal_range', ''),
                fee=fee, notes=request.POST.get('notes', ''), is_urgent=bool(request.POST.get('is_urgent')),
                created_by=request.user,
            )
            messages.success(request, f'Lab test "{test.test_name}" booked for {patient.name}.')
            return redirect('lab:test_detail', test_id=test.pk)
    return render(request, 'lab/new_test.html', {
        'page_title': 'New Lab Test', 'patients': Patient.objects.filter(is_active=True), 'referral': None,
    })


def status_history(test):
    rows = [{'status': 'PENDING', 'date': test.test_date, 'notes': 'Test ordered'}]
    if test.sample_collected_at:
        rows.append({'status': 'SAMPLE_COLLECTED', 'date': test.sample_collected_at, 'notes': f'{test.get_sample_type_display()} sample collected'})
    if test.completed_at:
        rows.append({'status': 'COMPLETED', 'date': test.completed_at, 'notes': 'Result entered'})
    return rows


@login_required
def test_detail(request, test_id):
    test = get_object_or_404(LabTest.objects.select_related('patient', 'ordered_by__user'), pk=test_id)
    return render(request, 'lab/test_detail.html', {
        'page_title': f'Lab Test — {test.test_name}', 'test': test,
        'patient_history': LabTest.objects.filter(patient=test.patient, status='COMPLETED').exclude(pk=test.pk)[:10],
    })


@login_required
def add_result(request, test_id):
    test = get_object_or_404(LabTest.objects.select_related('patient'), pk=test_id)
    if request.method == 'POST':
        value = request.POST.get('result_value', '').strip()
        detail = request.POST.get('result', '').strip()
        if not value and not detail:
            messages.error(request, 'Enter a result value or detailed results.')
        else:
            test.result = f"{value}\n{detail}".strip() if value else detail
            test.is_abnormal = bool(request.POST.get('is_abnormal')) or (bool(value) and outside_range(value, test.normal_range))
            if request.POST.get('notes'):
                test.notes = request.POST['notes']
            test.set_status('COMPLETED')
            messages.success(request, f'Result saved for {test.test_name}.')
            return redirect('lab:test_detail', test_id=test.pk)
    return render(request, 'lab/add_result.html', {
        'page_title': f'Enter Result — {test.test_name}', 'test': test,
        'previous_tests': LabTest.objects.filter(patient=test.patient, test_name__iexact=test.test_name,
                                                 status='COMPLETED').exclude(pk=test.pk)[:5],
    })


@login_required
def update_status(request, test_id):
    test = get_object_or_404(LabTest.objects.select_related('patient'), pk=test_id)
    if request.method == 'POST':
        status = request.POST.get('status')
        if status not in dict(LabTest.STATUS_CHOICES):
            messages.error(request, 'Unknown status.')
        elif status == 'COMPLETED' and not test.result:
            messages.warning(request, 'Enter the result to complete this test.')
            return redirect('lab:add_result', test_id=test.pk)
        else:
            if request.POST.get('notes'):
                test.notes = (test.notes + '\n' + request.POST['notes']).strip()
            test.set_status(status)
            messages.success(request, f'Status changed to {test.get_status_display()}.')
            return redirect('lab:test_detail', test_id=test.pk)
    return render(request, 'lab/update_status.html', {
        'page_title': 'Update Test Status', 'test': test, 'status_history': status_history(test),
    })


@login_required
def print_report(request, test_id):
    test = get_object_or_404(LabTest.objects.select_related('patient'), pk=test_id)
    return render(request, 'lab/print_report.html', {
        'test': test, 'print_date': timezone.now(), 'hospital_address': 'Main Road, Kerala, India',
    })


@login_required
def patient_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    tests = LabTest.objects.filter(patient=patient)
    start, end = parse_date(request.GET.get('start_date')), parse_date(request.GET.get('end_date'))
    if start:
        tests = tests.filter(test_date__date__gte=start)
    if end:
        tests = tests.filter(test_date__date__lte=end)
    selected_type = request.GET.get('test_type', '')
    if selected_type:
        tests = tests.filter(test_name=selected_type)
    # Chart data: numeric first line of each completed result, for the selected test type
    dates, values = [], []
    if selected_type:
        for t in tests.filter(status='COMPLETED').order_by('test_date'):
            try:
                values.append(float(t.result.split('\n')[0]))
                dates.append(timezone.localtime(t.test_date).strftime('%d %b %Y'))
            except ValueError:
                pass
    return render(request, 'lab/patient_history.html', {
        'page_title': f'Lab History — {patient.name}', 'patient': patient, 'tests': tests,
        'test_types': LabTest.objects.filter(patient=patient).values_list('test_name', flat=True).distinct(),
        'selected_type': selected_type, 'start_date': request.GET.get('start_date', ''),
        'end_date': request.GET.get('end_date', ''), 'dates': json.dumps(dates), 'values': json.dumps(values),
    })


@login_required
def sample_list(request):
    return render(request, 'lab/sample_list.html', {
        'page_title': 'Sample Collection',
        'to_collect': LabTest.objects.filter(status='PENDING').select_related('patient'),
        'collected': LabTest.objects.filter(status__in=['SAMPLE_COLLECTED', 'IN_PROGRESS']).select_related('patient'),
    })


@login_required
def collect_sample(request, test_id):
    test = get_object_or_404(LabTest, pk=test_id)
    if request.method == 'POST':
        if request.POST.get('sample_type') in dict(LabTest.SAMPLE_TYPES):
            test.sample_type = request.POST['sample_type']
        next_status = request.POST.get('status', 'SAMPLE_COLLECTED')
        test.set_status(next_status if next_status in ('SAMPLE_COLLECTED', 'IN_PROGRESS') else 'SAMPLE_COLLECTED')
        messages.success(request, f'{test.test_name} for {test.patient.name}: {test.get_status_display()}.')
    return redirect('lab:sample_list')


def _report(request, start, end, title, filter_kind, extra):
    tests = LabTest.objects.filter(test_date__date__range=(start, end)).exclude(status='CANCELLED')
    by_test = tests.values('test_name').annotate(n=Count('id'), fees=Sum('fee'),
                                                abnormal=Count('id', filter=Q(is_abnormal=True))).order_by('-n')
    ctx = {
        'page_title': title, 'filter': filter_kind,
        'cards': [
            ('Tests', tests.count(), 'fa-vials'),
            ('Completed', tests.filter(status='COMPLETED').count(), 'fa-check-circle'),
            ('Abnormal results', tests.filter(is_abnormal=True).count(), 'fa-triangle-exclamation'),
            ('Revenue', money(tests.aggregate(s=Sum('fee'))['s']), 'fa-indian-rupee-sign'),
        ],
        'tables': [
            {'title': 'By test', 'headers': ['Test', 'Count', 'Abnormal', 'Fees'],
             'rows': [(r['test_name'], r['n'], r['abnormal'], money(r['fees'])) for r in by_test]},
        ],
    }
    ctx.update(extra)
    if filter_kind == 'date':
        ctx['tables'].append({'title': 'All tests', 'headers': ['Time', 'Patient', 'Test', 'Status', 'Result'],
                              'rows': [(timezone.localtime(t.test_date).strftime('%H:%M'), t.patient.name, t.test_name,
                                        t.get_status_display(), t.result[:40]) for t in tests.select_related('patient')]})
    return render(request, 'core/report.html', ctx)


@login_required
def daily_report(request):
    day = selected_date(request)
    return _report(request, day, day, f'Lab Daily Report — {day:%d %b %Y}', 'date', {'selected_date': day})


@login_required
def monthly_report(request):
    first, last, month = selected_month(request)
    return _report(request, first, last, f'Lab Monthly Report — {first:%B %Y}', 'month', {'selected_month': month})
