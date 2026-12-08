"""OP (out-patient) nursing station: the token queue, vitals and visit records."""
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db.models import Count, Q
from django.shortcuts import get_object_or_404, redirect, render
from django.utils import timezone

from admin_dashboard.models import Department, Doctor
from core.reports import parse_date
from core.views import GenericList, model_form
from docter.models import Consultation, Prescription, VitalSigns
from reception.models import Patient, Token

VitalsForm = model_form(VitalSigns, ['blood_pressure', 'pulse_rate', 'temperature', 'respiratory_rate',
                                     'oxygen_saturation', 'weight', 'height', 'blood_sugar', 'notes'])


@login_required
def op_dashboard(request):
    today = timezone.localdate()
    tokens = Token.objects.filter(date=today).exclude(status='CANCELLED')
    return render(request, 'op/dashboard.html', {
        'page_title': 'Out-Patient Dashboard',
        'cards': [
            ("Today's OP patients", tokens.count(), 'fa-users'),
            ('Waiting for vitals', tokens.filter(status='WAITING').count(), 'fa-hourglass-half'),
            ('Ready for doctor', tokens.filter(status='VITALS').count(), 'fa-user-doctor'),
            ('Completed', tokens.filter(status='COMPLETED').count(), 'fa-check-circle'),
        ],
        'waiting': tokens.filter(status__in=['WAITING', 'VITALS']).select_related('patient', 'doctor__user', 'department')[:15],
        'by_doctor': tokens.values('doctor__user__first_name', 'doctor__user__last_name').annotate(
            total=Count('id'), done=Count('id', filter=Q(status='COMPLETED'))).order_by('-total'),
        'recent_consultations': Consultation.objects.filter(consultation_date__date=today)
        .select_related('patient', 'doctor__user')[:8],
    })


@login_required
def queue(request):
    selected = parse_date(request.GET.get('date'), timezone.localdate())
    tokens = Token.objects.filter(date=selected).select_related('patient', 'doctor__user', 'department')
    if request.GET.get('department'):
        tokens = tokens.filter(department_id=request.GET['department'])
    if request.GET.get('doctor'):
        tokens = tokens.filter(doctor_id=request.GET['doctor'])
    status = request.GET.get('status', 'active')
    if status == 'active':
        tokens = tokens.filter(status__in=['WAITING', 'VITALS', 'IN_PROGRESS'])
    elif status:
        tokens = tokens.filter(status=status)
    return render(request, 'op/queue.html', {
        'page_title': 'OP Queue', 'tokens': tokens, 'selected_date': selected,
        'departments': Department.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_active=True).select_related('user'),
        'current': {'department': request.GET.get('department', ''), 'doctor': request.GET.get('doctor', ''),
                    'status': status},
        'statuses': Token.TOKEN_STATUS,
    })


@login_required
def record_vitals(request, token_id):
    token = get_object_or_404(Token.objects.select_related('patient', 'doctor__user'), pk=token_id)
    form = VitalsForm(request.POST or None)
    if request.method == 'POST' and form.is_valid():
        vitals = form.save(commit=False)
        vitals.patient, vitals.token, vitals.recorded_by = token.patient, token, request.user
        vitals.save()
        if token.status == 'WAITING':
            token.status = 'VITALS'
            token.save(update_fields=['status'])
        messages.success(request, f'Vitals recorded for {token.patient.name}. Token #{token.token_number} is ready for the doctor.')
        return redirect('op:queue')
    return render(request, 'op/record_vitals.html', {
        'page_title': f'Record Vitals — Token #{token.token_number}', 'form': form, 'token': token,
        'previous': token.patient.vitals.all()[:5],
    })


@login_required
def vitals_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'op/vitals_history.html', {
        'page_title': f'Vitals history — {patient.name}', 'patient': patient,
        'vitals': patient.vitals.select_related('recorded_by'),
    })


class ConsultationList(GenericList):
    model = Consultation
    page_title = 'Consultations'
    columns = [('Date', 'consultation_date'), ('Patient', 'patient.name'), ('Patient ID', 'patient.patient_id'),
               ('Doctor', 'doctor.name'), ('Diagnosis', 'diagnosis'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id', 'diagnosis']
    status_field = 'status'
    row_actions = [('View', 'op:view_consultation', 'fa-eye', 'btn-outline-primary')]

    def get_queryset(self):
        return super().get_queryset().select_related('patient', 'doctor__user')


@login_required
def view_consultation(request, consultation_id):
    consultation = get_object_or_404(Consultation.objects.select_related('patient', 'doctor__user', 'vital_signs'),
                                     pk=consultation_id)
    return render(request, 'docter/consultation_detail.html', {
        'page_title': f'Consultation — {consultation.patient.name}',
        'consultation': consultation, 'read_only': True,
        'prescription': getattr(consultation, 'prescription', None),
        'referrals': consultation.referrals.all(),
        'tests': consultation.get_test_results(),
        'history': Consultation.objects.filter(patient=consultation.patient).exclude(pk=consultation.pk)[:10],
    })


@login_required
def print_prescription(request, prescription_id):
    prescription = get_object_or_404(Prescription.objects.select_related('consultation__patient',
                                                                         'consultation__doctor__user'), pk=prescription_id)
    return render(request, 'docter/print_prescription.html', {
        'prescription': prescription, 'consultation': prescription.consultation,
        'medicines': prescription.medicines.select_related('medicine'),
    })


@login_required
def department_list(request):
    today = timezone.localdate()
    departments = Department.objects.filter(is_active=True).annotate(
        doctor_count=Count('doctors', filter=Q(doctors__is_active=True), distinct=True),
        tokens_today=Count('tokens', filter=Q(tokens__date=today), distinct=True),
    )
    return render(request, 'op/department_list.html', {'page_title': 'OP Departments', 'departments': departments})


@login_required
def department_doctors(request, dept_id):
    department = get_object_or_404(Department, pk=dept_id)
    today = timezone.localdate()
    doctors = department.doctors.filter(is_active=True).select_related('user', 'specialization').annotate(
        tokens_today=Count('tokens', filter=Q(tokens__date=today)),
        waiting=Count('tokens', filter=Q(tokens__date=today, tokens__status__in=['WAITING', 'VITALS'])),
    )
    return render(request, 'op/department_doctors.html', {
        'page_title': f'{department.name} — Doctors', 'department': department, 'doctors': doctors,
    })


@login_required
def patient_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'op/patient_history.html', {
        'page_title': f'OP history — {patient.name}', 'patient': patient,
        'consultations': patient.consultations.select_related('doctor__user', 'vital_signs')
        .prefetch_related('prescription__medicines__medicine'),
    })
