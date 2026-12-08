"""Doctor's workspace: queue -> consultation -> prescription / referrals -> complete."""
import datetime
from collections import Counter

from django import forms
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db import transaction
from django.db.models import Count, Q, Sum
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse, reverse_lazy
from django.utils import timezone
from django.views.decorators.http import require_POST

from admin_dashboard.models import Doctor, DoctorSchedule
from core.reports import money, selected_month
from core.views import GenericCreate, GenericDelete, GenericList, GenericUpdate, model_form, style_form
from pharmacy.models import Medicine
from reception.models import Appointment, Patient, Token
from scaning.models import ScanTest

from .models import Consultation, PrescribedMedicine, Prescription, ReferralOrder

DEFAULT_FEES = {'LAB': 300, 'XRAY': 500, 'SCAN': 1500}


def current_doctor(request):
    """The doctor whose workspace this is: the signed-in doctor, or ?doctor= for administrators."""
    doctor = getattr(request.user, 'doctor', None)
    if doctor is None and request.user.is_superuser and request.GET.get('doctor'):
        doctor = Doctor.objects.filter(pk=request.GET['doctor']).first()
    return doctor


def scoped(qs, doctor, field='doctor'):
    return qs.filter(**{field: doctor}) if doctor else qs


def doctor_context(request, doctor):
    return {
        'doctor': doctor,
        'all_doctors': Doctor.objects.filter(is_active=True).select_related('user') if request.user.is_superuser else None,
    }


# --------------------------------------------------------------------------- dashboard & queue

@login_required
def dashboard(request):
    doctor = current_doctor(request)
    today = timezone.localdate()
    tokens = scoped(Token.objects.filter(date=today).exclude(status='CANCELLED'), doctor)
    consultations = scoped(Consultation.objects.filter(consultation_date__date=today), doctor)
    ctx = {
        'page_title': f'Dr. {doctor.name}' if doctor else 'Doctor Dashboard (all doctors)',
        'cards': [
            ("Today's patients", tokens.count(), 'fa-users'),
            ('Waiting', tokens.filter(status__in=['WAITING', 'VITALS']).count(), 'fa-hourglass-half'),
            ('Consulted', consultations.filter(status__in=['COMPLETED', 'REFERRED']).count(), 'fa-check-circle'),
            ('Pending referrals', scoped(ReferralOrder.objects.filter(is_completed=False), doctor,
                                         'consultation__doctor').count(), 'fa-share-from-square'),
        ],
        'queue': tokens.filter(status__in=['WAITING', 'VITALS', 'IN_PROGRESS']).select_related('patient', 'department')[:10],
        'in_progress': scoped(Consultation.objects.filter(status='IN_PROGRESS'), doctor).select_related('patient')[:10],
        'appointments': scoped(Appointment.objects.filter(appointment_date=today, status__in=['SCHEDULED', 'CONFIRMED']),
                               doctor).select_related('patient'),
        'results_ready': scoped(ReferralOrder.objects.filter(is_completed=True, completed_date__date__gte=today - datetime.timedelta(days=2)),
                                doctor, 'consultation__doctor').select_related('consultation__patient')[:8],
    }
    ctx.update(doctor_context(request, doctor))
    return render(request, 'docter/dashboard.html', ctx)


@login_required
def patient_queue(request):
    doctor = current_doctor(request)
    tokens = scoped(Token.objects.filter(date=timezone.localdate(), status__in=['WAITING', 'VITALS', 'IN_PROGRESS']),
                    doctor).select_related('patient', 'department', 'doctor__user')
    ctx = {'page_title': 'Patient Queue', 'tokens': tokens}
    ctx.update(doctor_context(request, doctor))
    return render(request, 'docter/patient_queue.html', ctx)


@login_required
def start_consultation(request, token_id):
    token = get_object_or_404(Token.objects.select_related('patient', 'doctor'), pk=token_id)
    existing = Consultation.objects.filter(token=token).first()
    if existing:
        return redirect('docter:consultation_detail', consultation_id=existing.pk)
    if token.status in ('CANCELLED', 'COMPLETED'):
        messages.error(request, f'Token #{token.token_number} is {token.get_status_display().lower()}.')
        return redirect('docter:patient_queue')
    consultation = Consultation.objects.create(
        patient=token.patient, doctor=token.doctor, token=token, token_number=token.token_number,
        vital_signs=token.latest_vitals, fee=token.fee, status='IN_PROGRESS',
    )
    token.status = 'IN_PROGRESS'
    token.save(update_fields=['status'])
    return redirect('docter:consultation_detail', consultation_id=consultation.pk)


@login_required
def walk_in_consultation(request, patient_id):
    """Start a consultation without a token (e.g. ward round or follow-up)."""
    patient = get_object_or_404(Patient, pk=patient_id)
    doctor = current_doctor(request)
    if doctor is None:
        messages.error(request, 'Only a doctor account can start a consultation without a token.')
        return redirect('reception:patient_detail', patient_id=patient.pk)
    consultation = Consultation.objects.create(patient=patient, doctor=doctor, vital_signs=patient.vitals.first(),
                                               status='IN_PROGRESS')
    return redirect('docter:consultation_detail', consultation_id=consultation.pk)


# --------------------------------------------------------------------------- consultation workspace

def get_consultation(pk):
    return get_object_or_404(Consultation.objects.select_related('patient', 'doctor__user', 'vital_signs', 'token'), pk=pk)


@login_required
def consultation_detail(request, consultation_id):
    consultation = get_consultation(consultation_id)
    return render(request, 'docter/consultation_detail.html', {
        'page_title': f'Consultation — {consultation.patient.name}',
        'consultation': consultation,
        'prescription': getattr(consultation, 'prescription', None),
        'referrals': consultation.referrals.all(),
        'tests': consultation.get_test_results(),
        'history': Consultation.objects.filter(patient=consultation.patient).exclude(pk=consultation.pk)
        .select_related('doctor__user')[:10],
        'notes_form': ConsultationNotesForm(instance=consultation),
    })


class ConsultationNotesForm(forms.ModelForm):
    class Meta:
        model = Consultation
        fields = ['symptoms', 'diagnosis', 'notes', 'follow_up_date']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        style_form(self)


@login_required
@require_POST
def save_notes(request, consultation_id):
    consultation = get_consultation(consultation_id)
    form = ConsultationNotesForm(request.POST, instance=consultation)
    if form.is_valid():
        form.save()
        messages.success(request, 'Consultation notes saved.')
    else:
        messages.error(request, 'Please check the notes form: ' + '; '.join(form.errors.get('follow_up_date', [])))
    return redirect('docter:consultation_detail', consultation_id=consultation.pk)


@login_required
@require_POST
def complete_consultation(request, consultation_id):
    consultation = get_consultation(consultation_id)
    if not consultation.diagnosis.strip():
        messages.error(request, 'Enter a diagnosis before completing the consultation.')
        return redirect('docter:consultation_detail', consultation_id=consultation.pk)
    consultation.complete()
    if consultation.referrals.filter(is_completed=False).exists():
        consultation.status = 'REFERRED'
        consultation.save(update_fields=['status'])
    messages.success(request, f'Consultation for {consultation.patient.name} completed.')
    return redirect('docter:patient_queue')


@login_required
def add_prescription(request, consultation_id):
    consultation = get_consultation(consultation_id)
    prescription = getattr(consultation, 'prescription', None)
    if prescription and prescription.status == 'DISPENSED':
        messages.error(request, 'This prescription has already been dispensed by the pharmacy and cannot be changed.')
        return redirect('docter:consultation_detail', consultation_id=consultation.pk)

    error = None
    if request.method == 'POST':
        rows = list(zip(request.POST.getlist('medicine'), request.POST.getlist('dosage'),
                        request.POST.getlist('frequency'), request.POST.getlist('duration'),
                        request.POST.getlist('quantity'), request.POST.getlist('item_instructions')))
        rows = [r for r in rows if r[0]]
        if not rows:
            error = 'Add at least one medicine.'
        else:
            try:
                with transaction.atomic():
                    if prescription is None:
                        prescription = Prescription.objects.create(consultation=consultation, created_by=request.user)
                    prescription.instructions = request.POST.get('instructions', '')
                    prescription.save()
                    prescription.medicines.all().delete()
                    for med, dosage, freq, duration, qty, instr in rows:
                        PrescribedMedicine.objects.create(
                            prescription=prescription, medicine_id=int(med), dosage=dosage or '1 tab', frequency=freq,
                            duration=duration or '—', quantity=max(1, int(qty or 1)), instructions=instr)
            except (ValueError, Medicine.DoesNotExist):
                error = 'One of the rows is invalid. Check the quantities.'
            else:
                messages.success(request, 'Prescription saved and sent to the pharmacy.')
                return redirect('docter:consultation_detail', consultation_id=consultation.pk)

    medicines = Medicine.objects.filter(is_active=True).select_related('category')
    return render(request, 'docter/add_prescription.html', {
        'page_title': f'Prescription — {consultation.patient.name}', 'consultation': consultation,
        'prescription': prescription, 'error': error,
        'items': prescription.medicines.select_related('medicine') if prescription else [],
        'medicines': medicines,
        'stock': {m.pk: m.total_stock for m in medicines},
        'frequencies': PrescribedMedicine.FREQUENCY_CHOICES,
    })


@login_required
def print_prescription(request, consultation_id):
    consultation = get_consultation(consultation_id)
    prescription = getattr(consultation, 'prescription', None)
    if prescription is None:
        messages.error(request, 'No prescription for this consultation yet.')
        return redirect('docter:consultation_detail', consultation_id=consultation.pk)
    return render(request, 'docter/print_prescription.html', {
        'consultation': consultation, 'prescription': prescription,
        'medicines': prescription.medicines.select_related('medicine'),
    })


ReferralForm = model_form(ReferralOrder, ['referral_type', 'test_name', 'referral_notes', 'is_urgent'])


@login_required
def add_referral(request, consultation_id):
    consultation = get_consultation(consultation_id)
    form = ReferralForm(request.POST or None)
    if request.method == 'POST' and form.is_valid():
        referral = form.save(commit=False)
        referral.consultation = consultation
        kind = referral.referral_type
        if kind in ('LAB', 'XRAY', 'SCAN') and not referral.test_name:
            form.add_error('test_name', 'Name the test to perform.')
        else:
            with transaction.atomic():
                referral.save()
                create_diagnostic_order(referral, request.POST.get('scan_type', 'OTHER'))
            target = {'LAB': 'the laboratory', 'XRAY': 'X-ray', 'SCAN': 'scanning', 'ADMIT': 'admissions',
                      'ICU': 'the ICU'}[kind]
            messages.success(request, f'Referral sent to {target}.')
            return redirect('docter:consultation_detail', consultation_id=consultation.pk)
    return render(request, 'docter/add_referral.html', {
        'page_title': f'Refer — {consultation.patient.name}', 'form': form, 'consultation': consultation,
        'scan_types': ScanTest.SCAN_TYPES,
    })


def create_diagnostic_order(referral, scan_type='OTHER'):
    """Create the pending test in Lab / X-Ray / Scanning for a referral."""
    from lab.models import LabTest
    from x_ray.models import XRayTest

    c = referral.consultation
    common = {'patient': c.patient, 'consultation': c, 'referral': referral, 'is_urgent': referral.is_urgent,
              'notes': referral.referral_notes}
    if referral.referral_type == 'LAB':
        LabTest.objects.create(test_name=referral.test_name, ordered_by=c.doctor, fee=DEFAULT_FEES['LAB'], **common)
    elif referral.referral_type == 'XRAY':
        XRayTest.objects.create(test_type='X-Ray', body_part=referral.test_name, ordered_by=c.doctor,
                                fee=DEFAULT_FEES['XRAY'], **common)
    elif referral.referral_type == 'SCAN':
        ScanTest.objects.create(scan_type=scan_type if scan_type in dict(ScanTest.SCAN_TYPES) else 'OTHER',
                                specific_test=referral.test_name, ordered_by=c.doctor, fee=DEFAULT_FEES['SCAN'], **common)


@login_required
def check_referral_status(request, referral_id):
    referral = get_object_or_404(ReferralOrder.objects.select_related('consultation__patient'), pk=referral_id)
    return redirect('docter:consultation_detail', consultation_id=referral.consultation_id)


# --------------------------------------------------------------------------- lists

class ConsultationList(GenericList):
    model = Consultation
    page_title = 'My Consultations'
    columns = [('Date', 'consultation_date'), ('Token', 'token_number'), ('Patient', 'patient.name'),
               ('Patient ID', 'patient.patient_id'), ('Diagnosis', 'diagnosis'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id', 'diagnosis']
    status_field = 'status'
    row_actions = [('Open', 'docter:consultation_detail', 'fa-folder-open', 'btn-outline-primary')]

    def get_queryset(self):
        doctor = current_doctor(self.request)
        if doctor is None:
            self.page_title = 'All Consultations'
            self.columns = self.columns[:4] + [('Doctor', 'doctor.name')] + self.columns[4:]
        return scoped(super().get_queryset(), doctor).select_related('patient', 'doctor__user')


class AppointmentList(GenericList):
    model = Appointment
    page_title = 'Appointments'
    columns = [('Date', 'appointment_date'), ('Time', 'appointment_time'), ('Patient', 'patient.name'),
               ('Phone', 'patient.phone'), ('Doctor', 'doctor.name'), ('Reason', 'reason'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id']
    status_field = 'status'

    def get_queryset(self):
        qs = scoped(super().get_queryset(), current_doctor(self.request)).select_related('patient', 'doctor__user')
        if not self.request.GET.get('q') and not self.request.GET.get('status'):
            qs = qs.filter(appointment_date__gte=timezone.localdate())
        return qs


@login_required
def patient_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'op/patient_history.html', {
        'page_title': f'History — {patient.name}', 'patient': patient,
        'consultations': patient.consultations.select_related('doctor__user', 'vital_signs')
        .prefetch_related('prescription__medicines__medicine'),
    })


# --------------------------------------------------------------------------- schedule

class ScheduleForm(forms.ModelForm):
    class Meta:
        model = DoctorSchedule
        fields = ['doctor', 'day_of_week', 'start_time', 'end_time', 'is_active']

    def __init__(self, *args, doctor=None, **kwargs):
        super().__init__(*args, **kwargs)
        if doctor is not None:
            self.fields['doctor'].queryset = Doctor.objects.filter(pk=doctor.pk)
            self.fields['doctor'].initial = doctor.pk
        style_form(self)

    def clean(self):
        cleaned = super().clean()
        if cleaned.get('start_time') and cleaned.get('end_time') and cleaned['end_time'] <= cleaned['start_time']:
            self.add_error('end_time', 'End time must be after start time.')
        return cleaned


@login_required
def doctor_schedule(request):
    doctor = current_doctor(request)
    schedules = scoped(DoctorSchedule.objects.all(), doctor).select_related('doctor__user')
    ctx = {'page_title': 'Weekly Schedule', 'schedules': schedules}
    ctx.update(doctor_context(request, doctor))
    return render(request, 'docter/doctor_schedule.html', ctx)


class ScheduleCreate(GenericCreate):
    model = DoctorSchedule
    form_class = ScheduleForm
    page_title = 'Add Schedule Slot'
    success_url = reverse_lazy('docter:doctor_schedule')
    back_url = reverse_lazy('docter:doctor_schedule')

    def get_form_kwargs(self):
        kwargs = super().get_form_kwargs()
        kwargs['doctor'] = current_doctor(self.request)
        return kwargs

    def form_valid(self, form):
        doctor, day = form.cleaned_data['doctor'], form.cleaned_data['day_of_week']
        if DoctorSchedule.objects.filter(doctor=doctor, day_of_week=day).exists():
            form.add_error('day_of_week', 'There is already a slot for this day. Edit it instead.')
            return self.form_invalid(form)
        return super().form_valid(form)


class ScheduleUpdate(GenericUpdate):
    model = DoctorSchedule
    form_class = ScheduleForm
    page_title = 'Edit Schedule Slot'
    success_url = reverse_lazy('docter:doctor_schedule')
    back_url = reverse_lazy('docter:doctor_schedule')

    def get_form_kwargs(self):
        kwargs = super().get_form_kwargs()
        kwargs['doctor'] = current_doctor(self.request)
        return kwargs


class ScheduleDelete(GenericDelete):
    model = DoctorSchedule
    page_title = 'Delete Schedule Slot'
    success_url = reverse_lazy('docter:doctor_schedule')
    back_url = reverse_lazy('docter:doctor_schedule')


# --------------------------------------------------------------------------- reports

@login_required
def report(request):
    doctor = current_doctor(request)
    first, last, month = selected_month(request)
    consultations = scoped(Consultation.objects.filter(consultation_date__date__range=(first, last)), doctor)
    tokens = scoped(Token.objects.filter(date__range=(first, last)).exclude(status='CANCELLED'), doctor)
    referrals = scoped(ReferralOrder.objects.filter(ordered_date__date__range=(first, last)), doctor, 'consultation__doctor')
    daily = consultations.values('consultation_date__date').annotate(n=Count('id')).order_by('consultation_date__date')
    diagnoses = Counter(d.strip().split('\n')[0][:60] for d in consultations.values_list('diagnosis', flat=True) if d.strip())

    ctx = {
        'page_title': ('Monthly Report — ' + (f'Dr. {doctor.name}' if doctor else 'All doctors')),
        'filter': 'month', 'selected_month': month,
        'cards': [
            ('Consultations', consultations.count(), 'fa-notes-medical'),
            ('OP tokens', tokens.count(), 'fa-ticket'),
            ('OP fees', money(tokens.aggregate(s=Sum('fee'))['s']), 'fa-indian-rupee-sign'),
            ('Referrals', referrals.count(), 'fa-share-from-square'),
        ],
        'tables': [
            {'title': 'Consultations per day', 'headers': ['Date', 'Consultations'], 'width': 'col-lg-4',
             'rows': [(r['consultation_date__date'].strftime('%d %b %Y'), r['n']) for r in daily]},
            {'title': 'Referrals by type', 'headers': ['Type', 'Ordered', 'Completed'], 'width': 'col-lg-4',
             'rows': [(dict(ReferralOrder.REFERRAL_TYPES)[r['referral_type']], r['n'], r['done'])
                      for r in referrals.values('referral_type').annotate(n=Count('id'), done=Count('id', filter=Q(is_completed=True)))]},
            {'title': 'Most common diagnoses', 'headers': ['Diagnosis', 'Patients'], 'width': 'col-lg-4',
             'rows': diagnoses.most_common(10)},
        ],
    }
    return render(request, 'core/report.html', ctx)
