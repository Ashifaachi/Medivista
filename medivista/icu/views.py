from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone

from medivista.docter.models import ReferralOrder
from .models import ICUBed, ICUAdmission, VitalSign, Treatment
from admin_dashboard.models import Doctor, Department
from reception.models import Patient
from admit.models import Admission
from admin_dashboard.models import Room

@login_required
def icu_dashboard(request):
    """Dashboard view for ICU"""
    # Get current ICU occupancy
    current_admissions = ICUAdmission.objects.filter(
        status='ADMITTED'
    ).select_related('patient', 'doctor', 'doctor__user')
    
    # Get available ICU rooms
    available_rooms = Room.objects.filter(
        room_type='ICU',
        is_active=True,
        is_occupied=False
    )
    
    context = {
        'current_admissions': current_admissions,
        'available_beds': available_rooms.count(),
        'total_beds': Room.objects.filter(room_type='ICU', is_active=True).count(),
        'critical_patients': current_admissions.filter(patient__vitalsigns__is_critical=True).count()
    }
    return render(request, 'icu/dashboard.html', context)

@login_required
def admission_list(request):
    """View for listing ICU admissions"""
    status = request.GET.get('status', 'ADMITTED')
    doctor = request.GET.get('doctor')
    query = request.GET.get('q')
    
    admissions = ICUAdmission.objects.select_related(
        'patient', 'doctor', 'doctor__user'
    ).prefetch_related('treatments')
    
    if status:
        admissions = admissions.filter(status=status)
    if doctor:
        admissions = admissions.filter(doctor_id=doctor)
    if query:
        admissions = admissions.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query)
        )
    
    context = {
        'admissions': admissions,
        'doctors': Doctor.objects.filter(is_available=True),
        'current_status': status,
        'selected_doctor': doctor
    }
    return render(request, 'icu/admission_list.html', context)

@login_required
def new_admission(request, referral_id=None):
    """View for new ICU admission"""
    referral = None
    if referral_id:
        referral = get_object_or_404(ReferralOrder, id=referral_id)
    
    if request.method == 'POST':
        try:
            # Check room availability
            room_number = request.POST.get('room_number')
            room = Room.objects.get(room_number=room_number, room_type='ICU')
            
            if room.is_occupied:
                messages.error(request, 'Selected ICU bed is already occupied')
                return redirect('icu:new_admission')
            
            # Create ICU admission
            admission = ICUAdmission(
                patient_id=request.POST.get('patient'),
                doctor_id=request.POST.get('doctor'),
                room_number=room_number,
                reason=request.POST.get('reason'),
                daily_charge=room.daily_charge,
                admission_date=timezone.now()
            )
            admission.save()
            
            # Update room status
            room.is_occupied = True
            room.save()
            
            messages.success(request, 'Patient admitted to ICU successfully')
            return redirect('icu:admission_detail', admission_id=admission.id)
            
        except Room.DoesNotExist:
            messages.error(request, 'Invalid room number')
        except Exception as e:
            messages.error(request, f'Error admitting patient to ICU: {str(e)}')
    
    context = {
        'referral': referral,
        'patients': Patient.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_available=True),
        'available_rooms': Room.objects.filter(
            room_type='ICU',
            is_active=True,
            is_occupied=False
        )
    }
    return render(request, 'icu/new_admission.html', context)

@login_required
def admission_detail(request, admission_id):
    """View for ICU admission details"""
    admission = get_object_or_404(
        ICUAdmission.objects.select_related(
            'patient', 'doctor', 'doctor__user'
        ),
        id=admission_id
    )
    
    # Get vital signs history
    vital_signs = admission.patient.vitalsigns_set.order_by('-date')[:10]
    
    context = {
        'admission': admission,
        'vital_signs': vital_signs,
        'is_critical': any(vs.is_critical for vs in vital_signs[:1]),
        'treatments': admission.treatments.order_by('-created_at'),
        'days_admitted': (timezone.now().date() - admission.admission_date.date()).days or 1,
        'total_charge': admission.calculate_charges()
    }
    return render(request, 'icu/admission_detail.html', context)

@login_required
def update_vitals(request, admission_id):
    """View for updating vital signs"""
    admission = get_object_or_404(ICUAdmission, id=admission_id)
    
    if request.method == 'POST':
        try:
            vital_signs = admission.patient.vitalsigns_set.create(
                blood_pressure=request.POST.get('blood_pressure'),
                pulse_rate=request.POST.get('pulse_rate'),
                temperature=request.POST.get('temperature'),
                respiratory_rate=request.POST.get('respiratory_rate'),
                oxygen_saturation=request.POST.get('oxygen_saturation'),
                notes=request.POST.get('notes'),
                recorded_by=request.user
            )
            
            # Check if vitals are critical
            if (
                float(request.POST.get('oxygen_saturation', 0)) < 90 or
                float(request.POST.get('temperature', 0)) > 39 or
                int(request.POST.get('pulse_rate', 0)) > 120
            ):
                vital_signs.is_critical = True
                vital_signs.save()
                messages.warning(request, 'Critical vital signs detected!')
            
            messages.success(request, 'Vital signs updated successfully')
            return redirect('icu:admission_detail', admission_id=admission.id)
            
        except Exception as e:
            messages.error(request, f'Error updating vital signs: {str(e)}')
    
    return render(request, 'icu/update_vitals.html', {'admission': admission})

@login_required
def treatment_notes(request, admission_id):
    """View for adding treatment notes"""
    admission = get_object_or_404(ICUAdmission, id=admission_id)
    
    if request.method == 'POST':
        try:
            admission.treatments.create(
                treatment_plan=request.POST.get('treatment_plan'),
                instructions=request.POST.get('instructions'),
                created_by=request.user
            )
            messages.success(request, 'Treatment notes added successfully')
            return redirect('icu:admission_detail', admission_id=admission.id)
            
        except Exception as e:
            messages.error(request, f'Error adding treatment notes: {str(e)}')
    
    context = {
        'admission': admission,
        'previous_treatments': admission.treatments.order_by('-created_at')
    }
    return render(request, 'icu/treatment_notes.html', context)

@login_required
def discharge_patient(request, admission_id):
    """View for discharging patient from ICU"""
    admission = get_object_or_404(ICUAdmission, id=admission_id)
    
    if request.method == 'POST':
        try:
            admission.discharge_date = timezone.now()
            admission.status = 'DISCHARGED'
            admission.save()
            
            # Free up the ICU bed
            room = Room.objects.get(room_number=admission.room_number)
            room.is_occupied = False
            room.save()
            
            messages.success(request, 'Patient discharged from ICU successfully')
            return redirect('icu:dashboard')
            
        except Exception as e:
            messages.error(request, f'Error discharging patient: {str(e)}')
    
    context = {
        'admission': admission,
        'days_admitted': (timezone.now().date() - admission.admission_date.date()).days or 1,
        'total_charge': admission.calculate_charges()
    }
    return render(request, 'icu/discharge_patient.html', context)

@login_required
def patient_history(request):
    """View for ICU patient history"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    status = request.GET.get('status')
    query = request.GET.get('q')
    
    admissions = ICUAdmission.objects.select_related('patient', 'doctor')
    
    if start_date and end_date:
        admissions = admissions.filter(admission_date__range=[start_date, end_date])
    if status:
        admissions = admissions.filter(status=status)
    if query:
        admissions = admissions.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query)
        )
    
    context = {
        'admissions': admissions,
        'start_date': start_date,
        'end_date': end_date,
        'current_status': status
    }
    return render(request, 'icu/patient_history.html', context)
