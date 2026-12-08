from django import forms
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db import transaction
from django.db.models import Avg, Count, Q
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse
from django.utils import timezone

from admin_dashboard.models import Doctor, Room
from admit.models import Admission
from admit.views import TransferForm, occupy
from core.reports import date_range
from core.views import GenericList, style_form
from docter.models import ReferralOrder
from reception.models import Patient

from .models import ICUAdmission, Treatment, VitalSign


class ICUAdmissionForm(forms.ModelForm):
    class Meta:
        model = ICUAdmission
        fields = ['patient', 'doctor', 'room', 'admission_date', 'reason_for_admission', 'diagnosis', 'severity_level',
                  'ventilator_status', 'advance_paid', 'referral']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['patient'].queryset = Patient.objects.filter(is_active=True)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user')
        self.fields['room'].queryset = Room.available(icu=True)
        self.fields['room'].label_from_instance = lambda r: f'{r.room_number} — {r.room_type} ₹{r.daily_charge}/day'
        self.fields['room'].help_text = 'ICU beds are rooms whose room type code is "ICU".'
        self.fields['referral'].queryset = ReferralOrder.objects.filter(referral_type='ICU', is_completed=False)
        self.fields['referral'].required = False
        self.fields['referral'].label = 'From doctor referral'
        style_form(self)

    def clean_patient(self):
        patient = self.cleaned_data['patient']
        if ICUAdmission.objects.filter(patient=patient, status='ADMITTED').exists():
            raise forms.ValidationError(f'{patient.name} is already in the ICU.')
        return patient


@login_required
def dashboard(request):
    current = ICUAdmission.objects.filter(status='ADMITTED').select_related('patient', 'room', 'doctor__user')
    beds = Room.objects.filter(is_active=True, room_type__code__iexact='ICU')
    recent_vitals = VitalSign.objects.select_related('icu_admission__patient', 'recorded_by')[:6]
    return render(request, 'icu/dashboard.html', {
        'page_title': 'ICU Dashboard',
        'cards': [
            ('Patients in ICU', current.count(), 'fa-heart-pulse'),
            ('Critical', current.filter(severity_level='CRITICAL').count(), 'fa-triangle-exclamation'),
            ('On ventilator', current.filter(ventilator_status='ON_VENTILATOR').count(), 'fa-lungs'),
            ('Free ICU beds', f'{beds.filter(is_occupied=False).count()}/{beds.count()}', 'fa-bed'),
        ],
        'current': current,
        'referrals': ReferralOrder.objects.filter(referral_type='ICU', is_completed=False)
        .select_related('consultation__patient', 'consultation__doctor__user'),
        'recent_vitals': recent_vitals,
    })


class AdmissionList(GenericList):
    model = ICUAdmission
    page_title = 'ICU Admissions'
    columns = [('Admitted', 'admission_date'), ('Patient', 'patient.name'), ('Bed', 'room.room_number'),
               ('Doctor', 'doctor.name'), ('Severity', 'severity_level'), ('Ventilator', 'ventilator_status'),
               ('Days', 'days_admitted'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id']
    status_field = 'status'
    header_actions = [('New ICU Admission', 'icu:new_admission', 'fa-plus')]
    row_actions = [('Open', 'icu:admission_detail', 'fa-folder-open', 'btn-outline-primary')]

    def get_queryset(self):
        return super().get_queryset().select_related('patient', 'room', 'doctor__user')


@login_required
def new_admission(request):
    initial = {'admission_date': timezone.localtime().replace(second=0, microsecond=0), 'severity_level': 'SEVERE'}
    ref = ReferralOrder.objects.filter(pk=request.GET.get('referral'), is_completed=False).select_related('consultation').first()
    if ref:
        initial.update(referral=ref.pk, patient=ref.consultation.patient_id, doctor=ref.consultation.doctor_id,
                       reason_for_admission=ref.referral_notes, diagnosis=ref.consultation.diagnosis)
    elif request.GET.get('patient'):
        initial['patient'] = request.GET['patient']
        ward = Admission.objects.filter(patient_id=request.GET['patient'], status='ADMITTED').first()
        if ward:
            initial.update(doctor=ward.doctor_id, diagnosis=ward.diagnosis)
    form = ICUAdmissionForm(request.POST or None, initial=initial)
    if request.method == 'POST' and form.is_valid():
        with transaction.atomic():
            icu = form.save(commit=False)
            icu.created_by = request.user
            icu.save()
            occupy(icu.room)
            if icu.referral_id:
                icu.referral.mark_completed()
            # A ward patient moving to ICU: close the ward stay and free the ward bed
            for ward in Admission.objects.filter(patient=icu.patient, status='ADMITTED'):
                ward.status, ward.discharge_date = 'TRANSFERRED', icu.admission_date
                ward.discharge_summary = ward.discharge_summary or 'Transferred to ICU.'
                ward.save()
                occupy(ward.room, False)
                messages.info(request, f'Ward admission in room {ward.room.room_number} closed (transferred to ICU).')
        messages.success(request, f'{icu.patient.name} admitted to ICU bed {icu.room.room_number}.')
        return redirect('icu:admission_detail', admission_id=icu.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': 'New ICU Admission',
                                              'back_url': reverse('icu:admission_list'), 'submit_label': 'Admit to ICU'})


def get_admission(pk):
    return get_object_or_404(ICUAdmission.objects.select_related('patient', 'room__room_type', 'doctor__user'), pk=pk)


@login_required
def admission_detail(request, admission_id):
    icu = get_admission(admission_id)
    vitals = icu.vital_signs.select_related('recorded_by')
    return render(request, 'icu/admission_detail.html', {
        'page_title': str(icu), 'admission': icu, 'vitals': vitals[:12], 'latest': vitals.first(),
        'treatments': icu.treatments.select_related('doctor__user'),
        'statuses': ICUAdmission.SEVERITY, 'ventilator': ICUAdmission.VENTILATOR_STATUS,
    })


class VitalForm(forms.ModelForm):
    class Meta:
        model = VitalSign
        fields = ['timestamp', 'blood_pressure', 'heart_rate', 'respiratory_rate', 'temperature', 'oxygen_saturation',
                  'gcs_score', 'notes']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        style_form(self)

    def clean_gcs_score(self):
        value = self.cleaned_data['gcs_score']
        if not 3 <= value <= 15:
            raise forms.ValidationError('GCS is between 3 and 15.')
        return value

    def clean_oxygen_saturation(self):
        value = self.cleaned_data['oxygen_saturation']
        if value > 100:
            raise forms.ValidationError('SpO₂ cannot exceed 100%.')
        return value


@login_required
def update_vitals(request, admission_id):
    icu = get_admission(admission_id)
    form = VitalForm(request.POST or None, initial={'timestamp': timezone.localtime().replace(second=0, microsecond=0)})
    if request.method == 'POST' and form.is_valid():
        vital = form.save(commit=False)
        vital.icu_admission, vital.recorded_by = icu, request.user
        vital.save()
        if vital.oxygen_saturation < 90 or vital.gcs_score <= 8:
            messages.warning(request, 'Alert: SpO₂ below 90% or GCS ≤ 8 — inform the doctor on duty.')
        messages.success(request, 'Vitals recorded.')
        return redirect('icu:admission_detail', admission_id=icu.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Record Vitals — {icu.patient.name}',
                                              'back_url': reverse('icu:admission_detail', args=[icu.pk])})


@login_required
def vitals_history(request, admission_id):
    icu = get_admission(admission_id)
    return render(request, 'core/report.html', {
        'page_title': f'ICU vitals — {icu.patient.name}',
        'tables': [{'title': 'All readings', 'headers': ['Time', 'BP', 'HR', 'RR', 'Temp °F', 'SpO₂', 'GCS', 'By', 'Notes'],
                    'rows': [(timezone.localtime(v.timestamp).strftime('%d %b %H:%M'), v.blood_pressure, v.heart_rate,
                              v.respiratory_rate, v.temperature, v.oxygen_saturation, v.gcs_score,
                              v.recorded_by.get_full_name() or v.recorded_by.username, v.notes)
                             for v in icu.vital_signs.select_related('recorded_by')]}],
    })


class TreatmentForm(forms.ModelForm):
    class Meta:
        model = Treatment
        fields = ['treatment_type', 'description', 'doctor', 'start_date', 'end_date', 'cost', 'is_emergency', 'notes']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user')
        style_form(self)


@login_required
def treatment_notes(request, admission_id):
    icu = get_admission(admission_id)
    form = TreatmentForm(request.POST or None, initial={'doctor': icu.doctor_id, 'start_date': timezone.localtime()})
    if request.method == 'POST' and form.is_valid():
        t = form.save(commit=False)
        t.icu_admission, t.created_by = icu, request.user
        t.save()
        messages.success(request, 'Treatment recorded.')
        return redirect('icu:admission_detail', admission_id=icu.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Add Treatment — {icu.patient.name}',
                                              'back_url': reverse('icu:admission_detail', args=[icu.pk])})


@login_required
def update_condition(request, admission_id):
    icu = get_admission(admission_id)
    if request.method == 'POST':
        sev, vent = request.POST.get('severity_level'), request.POST.get('ventilator_status')
        if sev in dict(ICUAdmission.SEVERITY):
            icu.severity_level = sev
        if vent in dict(ICUAdmission.VENTILATOR_STATUS):
            icu.ventilator_status = vent
        icu.save(update_fields=['severity_level', 'ventilator_status'])
        messages.success(request, 'Condition updated.')
    return redirect('icu:admission_detail', admission_id=icu.pk)


@login_required
def room_transfer(request, admission_id):
    icu = get_admission(admission_id)
    form = TransferForm(request.POST or None, icu=True)
    if request.method == 'POST' and form.is_valid():
        with transaction.atomic():
            occupy(icu.room, False)
            occupy(form.cleaned_data['new_room'])
            icu.room = form.cleaned_data['new_room']
            icu.save(update_fields=['room'])
        messages.success(request, f'Moved to ICU bed {icu.room.room_number}.')
        return redirect('icu:admission_detail', admission_id=icu.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Change ICU bed — {icu.patient.name}',
                                              'back_url': reverse('icu:admission_detail', args=[icu.pk])})


class DischargeForm(forms.ModelForm):
    final_payment = forms.DecimalField(required=False, min_value=0, decimal_places=2)
    move_to_ward = forms.ModelChoiceField(queryset=Room.objects.none(), required=False,
                                          help_text='Pick a ward room to step the patient down to the ward instead of sending home.')

    class Meta:
        model = ICUAdmission
        fields = ['status', 'discharge_date', 'diagnosis', 'discharge_summary']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['status'].choices = [c for c in ICUAdmission.ADMISSION_STATUS if c[0] != 'ADMITTED']
        self.fields['move_to_ward'].queryset = Room.available(icu=False)
        for name in ('discharge_date', 'discharge_summary'):
            self.fields[name].required = True
        style_form(self)

    def clean(self):
        cleaned = super().clean()
        if cleaned.get('move_to_ward') and cleaned.get('status') != 'TRANSFERRED':
            self.add_error('status', 'Choose "Transferred to Ward" when picking a ward room.')
        if cleaned.get('discharge_date') and cleaned['discharge_date'] < self.instance.admission_date:
            self.add_error('discharge_date', 'Discharge cannot be before admission.')
        return cleaned


@login_required
def discharge_patient(request, admission_id):
    icu = get_admission(admission_id)
    if icu.status != 'ADMITTED':
        messages.info(request, 'This ICU stay is already closed.')
        return redirect('icu:admission_detail', admission_id=icu.pk)
    form = DischargeForm(request.POST or None, instance=icu,
                         initial={'status': 'DISCHARGED', 'discharge_date': timezone.localtime().replace(second=0, microsecond=0)})
    if request.method == 'POST' and form.is_valid():
        with transaction.atomic():
            icu = form.save(commit=False)
            icu.advance_paid += form.cleaned_data.get('final_payment') or 0
            icu.save()
            occupy(icu.room, False)
            ward_room = form.cleaned_data.get('move_to_ward')
            if ward_room:
                ward = Admission.objects.create(patient=icu.patient, doctor=icu.doctor, room=ward_room,
                                                admission_date=icu.discharge_date, reason='Step-down from ICU',
                                                diagnosis=icu.diagnosis, created_by=request.user)
                occupy(ward_room)
        messages.success(request, f'ICU stay closed: {icu.get_status_display()}.')
        if form.cleaned_data.get('move_to_ward'):
            return redirect('admit:admission_detail', admission_id=ward.pk)
        return redirect('icu:print_summary', admission_id=icu.pk)
    return render(request, 'admit/discharge.html', {'form': form, 'admission': icu, 'page_title': f'Close ICU stay — {icu.patient.name}',
                                                    'back_url': reverse('icu:admission_detail', args=[icu.pk])})


@login_required
def print_summary(request, admission_id):
    icu = get_admission(admission_id)
    return render(request, 'admit/print_summary.html', {'stay': icu, 'kind': 'ICU', 'treatments': icu.treatments.all()})


@login_required
def print_bill(request, admission_id):
    icu = get_admission(admission_id)
    return render(request, 'admit/print_bill.html', {'stay': icu, 'kind': 'ICU', 'treatments': icu.treatments.all()})


@login_required
def bed_status(request):
    rooms = Room.objects.filter(is_active=True, room_type__code__iexact='ICU').select_related('room_type')
    occupants = {a.room_id: a for a in ICUAdmission.objects.filter(status='ADMITTED').select_related('patient')}
    return render(request, 'admit/bed_status.html', {
        'page_title': 'ICU Bed Status', 'rows': [(r, occupants.get(r.pk)) for r in rooms],
        'detail_url': 'icu:admission_detail', 'new_url': 'icu:new_admission',
    })


@login_required
def patient_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'core/report.html', {
        'page_title': f'ICU history — {patient.name}',
        'tables': [{'title': 'ICU stays', 'headers': ['Admitted', 'Closed', 'Bed', 'Severity', 'Diagnosis', 'Outcome'],
                    'rows': [(a.admission_date.strftime('%d %b %Y'), a.discharge_date.strftime('%d %b %Y') if a.discharge_date else '—',
                              a.room.room_number, a.get_severity_level_display(), a.diagnosis[:50], a.get_status_display())
                             for a in patient.icu_admissions.select_related('room')]}],
    })


@login_required
def occupancy_report(request):
    start, end = date_range(request)
    stays = ICUAdmission.objects.filter(admission_date__date__lte=end).filter(
        Q(discharge_date__isnull=True) | Q(discharge_date__date__gte=start))
    admitted = ICUAdmission.objects.filter(admission_date__date__range=(start, end))
    outcomes = admitted.values('status').annotate(n=Count('id'))
    los = [a.days_admitted for a in admitted.exclude(status='ADMITTED')]
    return render(request, 'core/report.html', {
        'page_title': 'ICU Occupancy Report', 'filter': 'range', 'start': start, 'end': end,
        'cards': [
            ('Admissions in period', admitted.count(), 'fa-right-to-bracket'),
            ('Patients treated', stays.count(), 'fa-users'),
            ('Average stay (days)', round(sum(los) / len(los), 1) if los else '—', 'fa-clock'),
            ('Ventilated', admitted.exclude(ventilator_status='NOT_REQUIRED').count(), 'fa-lungs'),
        ],
        'tables': [
            {'title': 'Outcomes', 'headers': ['Outcome', 'Patients'], 'width': 'col-lg-4',
             'rows': [(dict(ICUAdmission.ADMISSION_STATUS)[r['status']], r['n']) for r in outcomes]},
            {'title': 'By severity at admission', 'headers': ['Severity', 'Patients'], 'width': 'col-lg-4',
             'rows': [(dict(ICUAdmission.SEVERITY)[r['severity_level']], r['n'])
                      for r in admitted.values('severity_level').annotate(n=Count('id'))]},
            {'title': 'Stays', 'headers': ['Patient', 'Admitted', 'Closed', 'Days', 'Outcome'], 'width': 'col-lg-4',
             'rows': [(a.patient.name, a.admission_date.strftime('%d %b'), a.discharge_date.strftime('%d %b') if a.discharge_date else '—',
                       a.days_admitted, a.get_status_display()) for a in stays.select_related('patient')]},
        ],
    })
