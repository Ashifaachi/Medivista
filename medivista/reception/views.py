from django import forms
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.core.exceptions import ValidationError
from django.db.models import Count, Q
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse, reverse_lazy
from django.utils import timezone
from django.views.decorators.http import require_POST

from admin_dashboard.models import Department, Doctor
from core.reports import parse_date
from core.views import GenericCreate, GenericList, GenericUpdate, model_form, style_form

from .models import Appointment, Patient, Token

PATIENT_FIELDS = ['first_name', 'last_name', 'date_of_birth', 'gender', 'blood_group', 'phone', 'email',
                  'emergency_contact', 'address', 'medical_history', 'allergies']
PatientForm = model_form(Patient, PATIENT_FIELDS)
PatientEditForm = model_form(Patient, PATIENT_FIELDS + ['is_active'])


@login_required
def reception_dashboard(request):
    today = timezone.localdate()
    tokens = Token.objects.filter(date=today).select_related('patient', 'doctor__user', 'department')
    appointments = Appointment.objects.filter(appointment_date=today).select_related('patient', 'doctor__user')
    return render(request, 'reception/dashboard.html', {
        'page_title': 'Reception Dashboard',
        'cards': [
            ("Today's tokens", tokens.count(), 'fa-ticket'),
            ('Waiting', tokens.filter(status='WAITING').count(), 'fa-hourglass-half'),
            ('Completed', tokens.filter(status='COMPLETED').count(), 'fa-check-circle'),
            ("Today's appointments", appointments.exclude(status='CANCELLED').count(), 'fa-calendar-check'),
        ],
        'recent_tokens': tokens.order_by('-created_at')[:10],
        'upcoming_appointments': appointments.filter(status__in=['SCHEDULED', 'CONFIRMED']),
        'new_patients': Patient.objects.filter(registration_date=today).count(),
        'department_counts': tokens.values('department__name').annotate(n=Count('id')).order_by('-n'),
    })


# --------------------------------------------------------------------------- patients

class PatientList(GenericList):
    model = Patient
    page_title = 'Patients'
    columns = [('Patient ID', 'patient_id'), ('Name', 'name'), ('Age', 'age'), ('Gender', 'gender'),
               ('Phone', 'phone'), ('Blood', 'blood_group'), ('Registered', 'registration_date')]
    search_fields = ['patient_id', 'first_name', 'last_name', 'phone']
    header_actions = [('Register Patient', 'reception:register_patient', 'fa-user-plus')]
    row_actions = [
        ('View', 'reception:patient_detail', 'fa-eye', 'btn-outline-primary'),
        ('Edit', 'reception:update_patient', 'fa-pen', 'btn-outline-secondary'),
    ]


class RegisterPatient(GenericCreate):
    model = Patient
    form_class = PatientForm
    page_title = 'Register Patient'
    submit_label = 'Register'
    back_url = reverse_lazy('reception:patient_list')

    def form_valid(self, form):
        form.instance.created_by = self.request.user
        response = super().form_valid(form)
        messages.info(self.request, f'Patient ID: {self.object.patient_id}')
        return response

    def get_success_url(self):
        if 'token' in self.request.POST:
            return reverse('reception:generate_token') + f'?patient={self.object.pk}'
        return reverse('reception:patient_detail', args=[self.object.pk])

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx['submit_label'] = 'Register'
        ctx['extra_submit'] = ('token', 'Register & Generate Token')
        return ctx

    template_name = 'reception/register_patient.html'


class UpdatePatient(GenericUpdate):
    model = Patient
    form_class = PatientEditForm
    page_title = 'Update Patient'
    pk_url_kwarg = 'patient_id'

    def get_success_url(self):
        return reverse('reception:patient_detail', args=[self.object.pk])


@login_required
def patient_detail(request, patient_id):
    patient = get_object_or_404(Patient, pk=patient_id)
    return render(request, 'reception/patient_detail.html', {
        'page_title': patient.name,
        'patient': patient,
        'tokens': patient.tokens.select_related('doctor__user', 'department')[:20],
        'consultations': patient.consultations.select_related('doctor__user')[:20],
        'vitals': patient.vitals.all()[:5],
        'lab_tests': patient.lab_tests.all()[:20],
        'xray_tests': patient.xray_tests.all()[:20],
        'scan_tests': patient.scan_tests.all()[:20],
        'admissions': patient.admissions.select_related('room', 'doctor__user'),
        'icu_admissions': patient.icu_admissions.select_related('room', 'doctor__user'),
        'appointments': patient.appointments.select_related('doctor__user')[:20],
        'sales': patient.pharmacy_sales.all()[:20],
    })


# --------------------------------------------------------------------------- tokens

class TokenForm(forms.ModelForm):
    class Meta:
        model = Token
        fields = ['patient', 'department', 'doctor', 'fee', 'priority', 'is_followup', 'is_paid']
        labels = {'is_paid': 'Fee collected', 'is_followup': 'Follow-up visit'}

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['patient'].queryset = Patient.objects.filter(is_active=True)
        self.fields['department'].queryset = Department.objects.filter(is_active=True)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user', 'specialization')
        style_form(self)

    def clean(self):
        cleaned = super().clean()
        doctor, department = cleaned.get('doctor'), cleaned.get('department')
        if doctor and department and doctor.department_id != department.id:
            self.add_error('doctor', f'{doctor} is not in {department}.')
        if department and Token.get_next_token_number(department) is None:
            raise ValidationError(f'The daily token limit for {department} has been reached.')
        return cleaned


@login_required
def generate_token(request):
    initial = {}
    if request.GET.get('patient'):
        initial['patient'] = request.GET['patient']
    if request.GET.get('doctor'):
        doctor = Doctor.objects.filter(pk=request.GET['doctor']).first()
        if doctor:
            initial.update(doctor=doctor.pk, department=doctor.department_id, fee=doctor.consultation_fee)
    form = TokenForm(request.POST or None, initial=initial)
    if request.method == 'POST' and form.is_valid():
        token = form.save(commit=False)
        token.created_by = request.user
        try:
            token.save()
        except ValidationError as exc:
            messages.error(request, exc.messages[0])
        else:
            messages.success(request, f'Token #{token.token_number} issued for {token.department}.')
            return redirect('reception:print_token', token_id=token.pk)
    doctors = Doctor.objects.filter(is_active=True).select_related('user')
    return render(request, 'reception/generate_token.html', {
        'page_title': 'Generate OP Token', 'form': form,
        'doctor_data': [{'id': d.id, 'dept': d.department_id, 'fee': str(d.consultation_fee)} for d in doctors],
    })


class TokenList(GenericList):
    model = Token
    page_title = "OP Tokens"
    template_name = 'reception/token_list.html'
    columns = [('Token', 'token_number'), ('Date', 'date'), ('Department', 'department'), ('Patient', 'patient.name'),
               ('Patient ID', 'patient.patient_id'), ('Doctor', 'doctor.name'), ('Priority', 'priority'),
               ('Fee', 'fee'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id']
    status_field = 'status'
    header_actions = [('Generate Token', 'reception:generate_token', 'fa-plus')]
    row_actions = [('Print', 'reception:print_token', 'fa-print', 'btn-outline-secondary'),
                   ('Cancel', 'reception:cancel_token', 'fa-ban', 'btn-outline-danger')]
    paginate_by = 50

    def get_queryset(self):
        qs = super().get_queryset().select_related('patient', 'doctor__user', 'department')
        self.selected_date = parse_date(self.request.GET.get('date'), timezone.localdate())
        qs = qs.filter(date=self.selected_date)
        if self.request.GET.get('department'):
            qs = qs.filter(department_id=self.request.GET['department'])
        return qs

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx['selected_date'] = self.selected_date
        ctx['departments'] = Department.objects.filter(is_active=True)
        ctx['current_department'] = self.request.GET.get('department', '')
        return ctx


@login_required
def print_token(request, token_id):
    token = get_object_or_404(Token.objects.select_related('patient', 'doctor__user', 'department'), pk=token_id)
    ahead = Token.objects.filter(department=token.department, date=token.date, status='WAITING',
                                 token_number__lt=token.token_number).count()
    return render(request, 'reception/print_token.html', {'token': token, 'ahead': ahead})


@login_required
def cancel_token(request, token_id):
    token = get_object_or_404(Token, pk=token_id)
    if request.method == 'POST':
        if token.status in ('COMPLETED', 'IN_PROGRESS'):
            messages.error(request, 'This token is already with the doctor and cannot be cancelled.')
        else:
            token.status = 'CANCELLED'
            token.save(update_fields=['status'])
            messages.success(request, f'Token #{token.token_number} cancelled.')
        return redirect('reception:token_list')
    return render(request, 'core/confirm.html', {
        'page_title': 'Cancel Token', 'message': f'Cancel token #{token.token_number} for {token.patient.name}?',
        'confirm_label': 'Cancel token', 'back_url': reverse('reception:token_list'),
    })


# --------------------------------------------------------------------------- appointments

class AppointmentForm(forms.ModelForm):
    class Meta:
        model = Appointment
        fields = ['patient', 'doctor', 'appointment_date', 'appointment_time', 'reason', 'notes']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.fields['patient'].queryset = Patient.objects.filter(is_active=True)
        self.fields['doctor'].queryset = Doctor.objects.filter(is_active=True).select_related('user', 'specialization')
        style_form(self)


class AppointmentList(GenericList):
    model = Appointment
    page_title = 'Appointments'
    template_name = 'reception/appointment_list.html'
    columns = [('Date', 'appointment_date'), ('Time', 'appointment_time'), ('Patient', 'patient.name'),
               ('Phone', 'patient.phone'), ('Doctor', 'doctor.name'), ('Reason', 'reason'), ('Status', 'status')]
    search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id']
    status_field = 'status'
    header_actions = [('New Appointment', 'reception:new_appointment', 'fa-plus')]
    row_actions = [('Check in (token)', 'reception:appointment_checkin', 'fa-ticket', 'btn-outline-success'),
                   ('Edit / status', 'reception:appointment_edit', 'fa-pen', 'btn-outline-secondary')]

    def get_queryset(self):
        qs = super().get_queryset().select_related('patient', 'doctor__user')
        self.selected_date = parse_date(self.request.GET.get('date'))
        if self.selected_date:
            qs = qs.filter(appointment_date=self.selected_date)
        elif not self.request.GET.get('q'):
            qs = qs.filter(appointment_date__gte=timezone.localdate())
        if self.request.GET.get('doctor'):
            qs = qs.filter(doctor_id=self.request.GET['doctor'])
        return qs

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx['selected_date'] = self.selected_date
        ctx['doctors'] = Doctor.objects.filter(is_active=True).select_related('user')
        ctx['current_doctor'] = self.request.GET.get('doctor', '')
        return ctx


class NewAppointment(GenericCreate):
    model = Appointment
    form_class = AppointmentForm
    page_title = 'New Appointment'
    success_message = 'Appointment scheduled.'
    success_url = reverse_lazy('reception:appointment_list')
    back_url = reverse_lazy('reception:appointment_list')

    def get_initial(self):
        return {'patient': self.request.GET.get('patient'), 'appointment_date': timezone.localdate()}


class EditAppointment(GenericUpdate):
    model = Appointment
    form_class = model_form(Appointment, ['patient', 'doctor', 'appointment_date', 'appointment_time', 'status',
                                          'reason', 'notes'])
    page_title = 'Edit Appointment'
    success_url = reverse_lazy('reception:appointment_list')
    back_url = reverse_lazy('reception:appointment_list')


@login_required
def appointment_checkin(request, pk):
    """Turn an appointment into an OP token for the same doctor."""
    appointment = get_object_or_404(Appointment, pk=pk)
    if appointment.status in ('CANCELLED', 'COMPLETED'):
        messages.error(request, f'This appointment is {appointment.get_status_display().lower()}.')
        return redirect('reception:appointment_list')
    appointment.status = 'CONFIRMED'
    appointment.save(update_fields=['status'])
    return redirect(reverse('reception:generate_token') + f'?patient={appointment.patient_id}&doctor={appointment.doctor_id}')
