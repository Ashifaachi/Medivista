from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.core.exceptions import ValidationError
from django.db.models import Q, Count
from django.utils import timezone
from .models import Patient, Token, Appointment
from admin_dashboard.models import Doctor, Department
from op.models import OPDepartment, OPConsultation, OPAppointment
from admit.models import Admission

# Create your views here.

@login_required
def reception_dashboard(request):
    """Dashboard view for reception"""
    today = timezone.now().date()
    
    # Get today's statistics
    tokens = Token.objects.filter(date=today)
    appointments = Appointment.objects.filter(date=today)
    
    context = {
        'total_tokens': tokens.count(),
        'waiting_tokens': tokens.filter(status='WAITING').count(),
        'completed_tokens': tokens.filter(status='COMPLETED').count(),
        'total_appointments': appointments.count(),
        'recent_tokens': tokens.select_related('patient', 'doctor')[:10],
        'upcoming_appointments': appointments.filter(
            status='SCHEDULED'
        ).select_related('patient', 'doctor')[:5]
    }
    return render(request, 'reception/dashboard.html', context)

@login_required
def register_patient(request):
    """View for registering new patients"""
    if request.method == 'POST':
        try:
            patient = Patient(
                name=request.POST.get('name'),
                age=request.POST.get('age'),
                gender=request.POST.get('gender'),
                phone=request.POST.get('phone'),
                emergency_contact=request.POST.get('emergency_contact'),
                address=request.POST.get('address'),
                blood_group=request.POST.get('blood_group'),
                medical_history=request.POST.get('medical_history'),
                allergies=request.POST.get('allergies'),
                created_by=request.user
            )
            patient.save()
            messages.success(request, f'Patient registered successfully with ID: {patient.patient_id}')
            return redirect('reception:patient_detail', patient_id=patient.id)
            
        except Exception as e:
            messages.error(request, f'Error registering patient: {str(e)}')
    
    return render(request, 'reception/register_patient.html')

@login_required
def patient_list(request):
    """View for listing and searching patients"""
    query = request.GET.get('q', '')
    
    if query:
        patients = Patient.objects.filter(
            Q(name__icontains=query) |
            Q(patient_id__icontains=query) |
            Q(phone__icontains=query)
        )
    else:
        patients = Patient.objects.filter(is_active=True).order_by('-registration_date')[:50]
    
    context = {
        'patients': patients,
        'query': query
    }
    return render(request, 'reception/patient_list.html', context)

@login_required
def generate_token(request):
    """View for generating tokens"""
    if request.method == 'POST':
        try:
            department = get_object_or_404(OPDepartment, id=request.POST.get('department'))
            doctor = get_object_or_404(Doctor, id=request.POST.get('doctor'))
            
            # Check token limit for department
            today_tokens = Token.objects.filter(
                department=department,
                date=timezone.now().date()
            ).count()
            
            if today_tokens >= department.daily_token_limit:
                messages.error(request, f'Token limit reached for {department.name}')
                return redirect('reception:generate_token')
            
            # Generate token
            token = Token.objects.create(
                patient_id=request.POST.get('patient'),
                department=department,
                doctor=doctor,
                token_number=today_tokens + 1,
                priority=request.POST.get('priority', 'NORMAL'),
                is_follow_up=request.POST.get('is_follow_up') == 'on',
                created_by=request.user
            )
            
            messages.success(request, f'Token generated successfully: {token.token_number}')
            return redirect('reception:print_token', token_id=token.id)
            
        except Exception as e:
            messages.error(request, f'Error generating token: {str(e)}')
    
    context = {
        'patients': Patient.objects.filter(is_active=True),
        'departments': OPDepartment.objects.all(),
        'doctors': Doctor.objects.filter(is_available=True)
    }
    return render(request, 'reception/generate_token.html', context)

@login_required
def token_list(request):
    """View for listing today's tokens"""
    department = request.GET.get('department')
    status = request.GET.get('status', 'WAITING')
    
    tokens = Token.objects.filter(date=timezone.now().date())
    
    if department:
        tokens = tokens.filter(department=department)
    if status:
        tokens = tokens.filter(status=status)
        
    # Get token counts by department
    department_counts = tokens.values('department')\
        .annotate(count=Count('id'))\
        .order_by('department')
    
    context = {
        'tokens': tokens,
        'department_counts': department_counts,
        'departments': OPDepartment.objects.filter(is_active=True),
        'current_department': department,
        'current_status': status
    }
    return render(request, 'reception/token_list.html', context)

@login_required
def print_token(request, token_id):
    """View for printing token slip"""
    token = get_object_or_404(Token, id=token_id)
    return render(request, 'reception/print_token.html', {'token': token})

@login_required
def new_appointment(request):
    """View for scheduling new appointments"""
    if request.method == 'POST':
        try:
            date = request.POST.get('date')
            time_slot = request.POST.get('time_slot')
            doctor = get_object_or_404(Doctor, id=request.POST.get('doctor'))
            
            # Check doctor availability
            existing_appointments = Appointment.objects.filter(
                doctor=doctor,
                date=date,
                time_slot=time_slot,
                status='SCHEDULED'
            ).count()
            
            if existing_appointments >= doctor.max_appointments_per_slot:
                messages.error(request, 'Selected time slot is full')
                return redirect('reception:new_appointment')
            
            appointment = Appointment.objects.create(
                patient_id=request.POST.get('patient'),
                doctor=doctor,
                date=date,
                time_slot=time_slot,
                reason=request.POST.get('reason'),
                created_by=request.user
            )
            
            messages.success(request, 'Appointment scheduled successfully')
            return redirect('reception:appointment_detail', appointment_id=appointment.id)
            
        except Exception as e:
            messages.error(request, f'Error scheduling appointment: {str(e)}')
    
    context = {
        'patients': Patient.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_available=True),
        'time_slots': Appointment.TIME_SLOTS
    }
    return render(request, 'reception/new_appointment.html', context)

@login_required
def appointment_list(request):
    """View for listing appointments"""
    date = request.GET.get('date', timezone.now().date())
    doctor = request.GET.get('doctor')
    status = request.GET.get('status')
    
    appointments = Appointment.objects.select_related('patient', 'doctor')
    
    if date:
        appointments = appointments.filter(date=date)
    if doctor:
        appointments = appointments.filter(doctor_id=doctor)
    if status:
        appointments = appointments.filter(status=status)
    
    context = {
        'appointments': appointments,
        'doctors': Doctor.objects.filter(is_available=True),
        'selected_date': date,
        'selected_doctor': doctor,
        'selected_status': status
    }
    return render(request, 'reception/appointment_list.html', context)

@login_required
def update_patient(request, patient_id):
    """View for updating patient details"""
    patient = get_object_or_404(Patient, id=patient_id)
    
    if request.method == 'POST':
        try:
            patient.name = request.POST.get('name')
            patient.age = request.POST.get('age')
            patient.phone = request.POST.get('phone')
            patient.emergency_contact = request.POST.get('emergency_contact')
            patient.address = request.POST.get('address')
            patient.blood_group = request.POST.get('blood_group')
            patient.medical_history = request.POST.get('medical_history')
            patient.allergies = request.POST.get('allergies')
            patient.save()
            
            messages.success(request, 'Patient details updated successfully')
            return redirect('reception:patient_list')
            
        except Exception as e:
            messages.error(request, f'Error updating patient details: {str(e)}')
    
    return render(request, 'reception/update_patient.html', {'patient': patient})

@login_required
def patient_detail(request, patient_id):
    """View for displaying patient details"""
    patient = get_object_or_404(Patient, pk=patient_id)
    
    # Get patient's medical history
    consultations = OPConsultation.objects.filter(
        patient=patient
    ).select_related('doctor', 'department').order_by('-consultation_date')
    
    admissions = Admission.objects.filter(
        patient=patient
    ).select_related('doctor', 'room').order_by('-admission_date')
    
    appointments = OPAppointment.objects.filter(
        patient=patient
    ).select_related('doctor').order_by('-appointment_date')
    
    # Get latest vitals
    latest_vitals = None
    latest_consultation = consultations.first()
    if latest_consultation:
        latest_vitals = latest_consultation.vitals
    
    context = {
        'patient': patient,
        'consultations': consultations,
        'admissions': admissions,
        'appointments': appointments,
        'latest_vitals': latest_vitals,
        'total_visits': consultations.count(),
        'total_admissions': admissions.count()
    }
    return render(request, 'reception/patient_detail.html', context)
