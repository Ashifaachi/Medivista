from django import forms
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.db import transaction
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse
from django.utils import timezone

from admin_dashboard.models import Doctor, Room
from core.views import GenericList, style_form
from docter.models import ReferralOrder
from reception.models import Patient

from .models import Admission, RoomTransfer, Treatment


class AdmissionForm(forms.ModelForm):
    class Meta:
        model = Admission
        fields = ['patient', 'doctor', 'room', 'admission_date', 'reason', 'diagnosis', 'diet', 'advance_paid', 'referral']

    def __init__(self, *args, icu=False, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['patient'].queryset = Patient.objects.filter(is_active=True)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user')
        self.fields['room'].queryset = Room.available(icu=icu)
        self.fields['room'].label_from_instance = lambda r: f'{r.room_number} — {r.room_type} ({r.department}) ₹{r.daily_charge}/day'
        self.fields['referral'].queryset = ReferralOrder.objects.filter(
            referral_type='ICU' if icu else 'ADMIT', is_completed=False).select_related('consultation__patient')
        self.fields['referral'].required = False
        self.fields['referral'].label = 'From doctor referral'
        style_form(self)

    def clean(self):
        cleaned = super().clean()
        patient = cleaned.get('patient')
        if patient and Admission.objects.filter(patient=patient, status='ADMITTED').exclude(pk=self.instance.pk).exists():
            raise forms.ValidationError(f'{patient.name} is already admitted.')
        ref = cleaned.get('referral')
        if ref and patient and ref.consultation.patient_id != patient.pk:
            self.add_error('referral', 'This referral is for a different patient.')
        return cleaned


def occupy(room, occupied=True):
    room.is_occupied = occupied
    room.save(update_fields=['is_occupied'])


@login_required
def dashboard(request):
    today = timezone.localdate()
    current = Admission.objects.filter(status='ADMITTED').select_related('patient', 'room', 'doctor__user')
    rooms = Room.objects.filter(is_active=True).exclude(room_type__code__iexact='ICU')
    return render(request, 'admit/dashboard.html', {
        'page_title': 'In-Patient Dashboard',
        'cards': [
            ('In-patients now', current.count(), 'fa-bed-pulse'),
            ('Admitted today', Admission.objects.filter(admission_date__date=today).count(), 'fa-right-to-bracket'),
            ('Discharged today', Admission.objects.filter(discharge_date__date=today).count(), 'fa-right-from-bracket'),
            ('Free beds', rooms.filter(is_occupied=False).count(), 'fa-bed'),
        ],
        'current': current,
        'referrals': ReferralOrder.objects.filter(referral_type='ADMIT', is_completed=False)
        .select_related('consultation__patient', 'consultation__doctor__user'),
    })


class AdmissionList(GenericList):
    model = Admission
    page_title = 'Admissions'
    columns = [('Admitted', 'admission_date'), ('Patient', 'patient.name'), ('Patient ID', 'patient.patient_id'),
               ('Room', 'room.room_number'), ('Doctor', 'doctor.name'), ('Days', 'days_admitted'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id', 'room__room_number']
    status_field = 'status'
    header_actions = [('New Admission', 'admit:new_admission', 'fa-plus')]
    row_actions = [('Open', 'admit:admission_detail', 'fa-folder-open', 'btn-outline-primary')]

    def get_queryset(self):
        return super().get_queryset().select_related('patient', 'room', 'doctor__user')


@login_required
def new_admission(request):
    initial = {'admission_date': timezone.localtime().replace(second=0, microsecond=0)}
    ref = ReferralOrder.objects.filter(pk=request.GET.get('referral'), is_completed=False).select_related('consultation').first()
    if ref:
        initial.update(referral=ref.pk, patient=ref.consultation.patient_id, doctor=ref.consultation.doctor_id,
                       reason=ref.referral_notes, diagnosis=ref.consultation.diagnosis)
    elif request.GET.get('patient'):
        initial['patient'] = request.GET['patient']
    form = AdmissionForm(request.POST or None, initial=initial)
    if request.method == 'POST' and form.is_valid():
        with transaction.atomic():
            admission = form.save(commit=False)
            admission.created_by = request.user
            admission.save()
            occupy(admission.room)
            if admission.referral_id:
                admission.referral.mark_completed()
        messages.success(request, f'{admission.patient.name} admitted to room {admission.room.room_number}.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': 'New Admission',
                                              'back_url': reverse('admit:admission_list'), 'submit_label': 'Admit'})


def get_admission(pk):
    return get_object_or_404(Admission.objects.select_related('patient', 'room__room_type', 'doctor__user'), pk=pk)


@login_required
def admission_detail(request, admission_id):
    admission = get_admission(admission_id)
    return render(request, 'admit/admission_detail.html', {
        'page_title': str(admission), 'admission': admission,
        'treatments': admission.treatments.select_related('doctor__user', 'created_by'),
        'transfers': admission.transfers.select_related('from_room', 'to_room'),
    })


class TreatmentForm(forms.ModelForm):
    class Meta:
        model = Treatment
        fields = ['treatment_type', 'description', 'doctor', 'start_date', 'end_date', 'cost', 'notes']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user')
        style_form(self)


@login_required
def add_treatment(request, admission_id):
    admission = get_admission(admission_id)
    if admission.status != 'ADMITTED':
        messages.error(request, 'This patient has been discharged.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    form = TreatmentForm(request.POST or None, initial={'doctor': admission.doctor_id, 'start_date': timezone.localtime()})
    if request.method == 'POST' and form.is_valid():
        treatment = form.save(commit=False)
        treatment.admission, treatment.created_by = admission, request.user
        treatment.save()
        messages.success(request, 'Treatment recorded.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Add Treatment — {admission.patient.name}',
                                              'back_url': reverse('admit:admission_detail', args=[admission.pk])})


class TransferForm(forms.Form):
    new_room = forms.ModelChoiceField(queryset=Room.objects.none())
    reason = forms.CharField(widget=forms.Textarea, required=False)

    def __init__(self, *args, icu=False, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['new_room'].queryset = Room.available(icu=icu)
        self.fields['new_room'].label_from_instance = lambda r: f'{r.room_number} — {r.room_type} ₹{r.daily_charge}/day'
        style_form(self)


@login_required
def room_transfer(request, admission_id):
    admission = get_admission(admission_id)
    form = TransferForm(request.POST or None)
    if request.method == 'POST' and form.is_valid():
        new_room = form.cleaned_data['new_room']
        with transaction.atomic():
            RoomTransfer.objects.create(admission=admission, from_room=admission.room, to_room=new_room,
                                        reason=form.cleaned_data['reason'], created_by=request.user)
            occupy(admission.room, False)
            occupy(new_room)
            admission.room = new_room
            admission.save(update_fields=['room'])
        messages.success(request, f'Moved to room {new_room.room_number}. Charges now follow the new room rate.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Room Transfer — {admission.patient.name} (now {admission.room.room_number})',
                                              'back_url': reverse('admit:admission_detail', args=[admission.pk]), 'submit_label': 'Transfer'})


@login_required
def update_diet(request, admission_id):
    admission = get_admission(admission_id)
    form = forms.modelform_factory(Admission, fields=['diet', 'diagnosis'])(request.POST or None, instance=admission)
    style_form(form)
    if request.method == 'POST' and form.is_valid():
        form.save()
        messages.success(request, 'Diet / diagnosis updated.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Diet & Diagnosis — {admission.patient.name}',
                                              'back_url': reverse('admit:admission_detail', args=[admission.pk])})


class DischargeForm(forms.ModelForm):
    final_payment = forms.DecimalField(required=False, min_value=0, decimal_places=2,
                                       help_text='Amount collected now (added to the advance).')

    class Meta:
        model = Admission
        fields = ['discharge_date', 'diagnosis', 'discharge_summary', 'discharge_instructions', 'follow_up_date']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        for name in ('discharge_date', 'discharge_summary'):
            self.fields[name].required = True
        style_form(self)

    def clean_discharge_date(self):
        value = self.cleaned_data['discharge_date']
        if value and value < self.instance.admission_date:
            raise forms.ValidationError('Discharge cannot be before admission.')
        return value


@login_required
def discharge_patient(request, admission_id):
    admission = get_admission(admission_id)
    if admission.status != 'ADMITTED':
        messages.info(request, 'Already discharged.')
        return redirect('admit:admission_detail', admission_id=admission.pk)
    form = DischargeForm(request.POST or None, instance=admission,
                         initial={'discharge_date': timezone.localtime().replace(second=0, microsecond=0)})
    if request.method == 'POST' and form.is_valid():
        with transaction.atomic():
            admission = form.save(commit=False)
            admission.status = 'DISCHARGED'
            admission.advance_paid += form.cleaned_data.get('final_payment') or 0
            admission.save()
            occupy(admission.room, False)
        messages.success(request, f'{admission.patient.name} discharged. Total bill {admission.total_bill:.2f}.')
        return redirect('admit:print_bill', admission_id=admission.pk)
    return render(request, 'admit/discharge.html', {'form': form, 'admission': admission,
                                                    'page_title': f'Discharge — {admission.patient.name}',
                                                    'back_url': reverse('admit:admission_detail', args=[admission.pk])})


@login_required
def print_bill(request, admission_id):
    admission = get_admission(admission_id)
    return render(request, 'admit/print_bill.html', {'stay': admission, 'kind': 'In-Patient',
                                                     'treatments': admission.treatments.all()})


@login_required
def print_summary(request, admission_id):
    admission = get_admission(admission_id)
    return render(request, 'admit/print_summary.html', {'stay': admission, 'kind': 'In-Patient',
                                                        'treatments': admission.treatments.all()})


@login_required
def bed_status(request):
    rooms = Room.objects.filter(is_active=True).exclude(room_type__code__iexact='ICU').select_related('room_type', 'department')
    occupants = {a.room_id: a for a in Admission.objects.filter(status='ADMITTED').select_related('patient')}
    return render(request, 'admit/bed_status.html', {
        'page_title': 'Ward Bed Status', 'rows': [(r, occupants.get(r.pk)) for r in rooms],
        'detail_url': 'admit:admission_detail', 'new_url': 'admit:new_admission',
    })


@login_required
def patient_history(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'core/report.html', {
        'page_title': f'Admission history — {patient.name}',
        'tables': [{'title': 'Admissions', 'headers': ['Admitted', 'Discharged', 'Room', 'Doctor', 'Diagnosis', 'Bill', 'Status'],
                    'rows': [(a.admission_date.strftime('%d %b %Y'), a.discharge_date.strftime('%d %b %Y') if a.discharge_date else '—',
                              a.room.room_number, a.doctor.name, a.diagnosis[:50], f'₹{a.total_bill:,.2f}', a.get_status_display())
                             for a in patient.admissions.select_related('room', 'doctor__user')]}],
    })
