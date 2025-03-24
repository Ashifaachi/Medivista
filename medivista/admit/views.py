from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone
from .models import Admission, Treatment
from reception.models import Patient
from docter.models import Doctor, Consultation
from admin_dashboard.models import Room

@login_required
def admission_list(request):
    """View for listing all admissions"""
    status = request.GET.get('status', 'ADMITTED')
    doctor = request.GET.get('doctor')
    query = request.GET.get('q')
    
    admissions = Admission.objects.select_related(
        'patient', 'doctor', 'doctor__user'
    ).prefetch_related('treatments')
    
    if status:
        admissions = admissions.filter(status=status)
    if doctor:
        admissions = admissions.filter(doctor_id=doctor)
    if query:
        admissions = admissions.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query) |
            Q(room_number__icontains=query)
        )
    
    context = {
        'admissions': admissions,
        'doctors': Doctor.objects.filter(is_available=True),
        'current_status': status,
        'selected_doctor': doctor
    }
    return render(request, 'admit/admission_list.html', context)

@login_required
def new_admission(request, consultation_id=None):
    """View for new patient admission"""
    consultation = None
    if consultation_id:
        consultation = get_object_or_404(Consultation, id=consultation_id)
    
    if request.method == 'POST':
        try:
            # Check if room is available
            room_number = request.POST.get('room_number')
            room = Room.objects.get(room_number=room_number)
            
            if room.is_occupied:
                messages.error(request, 'Selected room is already occupied')
                return redirect('admit:new_admission')
            
            # Create admission
            admission = Admission(
                patient_id=request.POST.get('patient'),
                doctor_id=request.POST.get('doctor'),
                room_number=room_number,
                reason=request.POST.get('reason'),
                daily_charge=room.daily_charge
            )
            admission.save()
            
            # Update room status
            room.is_occupied = True
            room.save()
            
            messages.success(request, 'Patient admitted successfully')
            return redirect('admit:admission_detail', admission_id=admission.id)
            
        except Room.DoesNotExist:
            messages.error(request, 'Invalid room number')
        except Exception as e:
            messages.error(request, f'Error admitting patient: {str(e)}')
    
    context = {
        'consultation': consultation,
        'patients': Patient.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_available=True),
        'available_rooms': Room.objects.filter(is_active=True, is_occupied=False)
    }
    return render(request, 'admit/new_admission.html', context)

@login_required
def admission_detail(request, admission_id):
    """View for admission details"""
    admission = get_object_or_404(
        Admission.objects.select_related(
            'patient', 'doctor', 'doctor__user'
        ).prefetch_related('treatments'),
        id=admission_id
    )
    
    context = {
        'admission': admission,
        'treatments': admission.treatments.order_by('-created_at'),
        'days_admitted': (timezone.now().date() - admission.admission_date.date()).days or 1,
        'total_charge': admission.calculate_charges()
    }
    return render(request, 'admit/admission_detail.html', context)

@login_required
def update_treatment(request, admission_id):
    """View for updating treatment details"""
    admission = get_object_or_404(Admission, id=admission_id)
    
    if request.method == 'POST':
        try:
            treatment = Treatment.objects.create(
                admission=admission,
                treatment_plan=request.POST.get('treatment_plan'),
                instructions=request.POST.get('instructions'),
                created_by=request.user
            )
            messages.success(request, 'Treatment updated successfully')
            return redirect('admit:admission_detail', admission_id=admission.id)
            
        except Exception as e:
            messages.error(request, f'Error updating treatment: {str(e)}')
    
    return render(request, 'admit/update_treatment.html', {'admission': admission})

@login_required
def room_transfer(request, admission_id):
    """View for transferring patient to different room"""
    admission = get_object_or_404(Admission, id=admission_id)
    
    if request.method == 'POST':
        try:
            new_room_number = request.POST.get('new_room')
            new_room = Room.objects.get(room_number=new_room_number)
            
            if new_room.is_occupied:
                messages.error(request, 'Selected room is already occupied')
                return redirect('admit:room_transfer', admission_id=admission.id)
            
            # Free up old room
            old_room = Room.objects.get(room_number=admission.room_number)
            old_room.is_occupied = False
            old_room.save()
            
            # Update admission and new room
            admission.room_number = new_room_number
            admission.daily_charge = new_room.daily_charge
            admission.save()
            
            new_room.is_occupied = True
            new_room.save()
            
            messages.success(request, 'Patient transferred successfully')
            return redirect('admit:admission_detail', admission_id=admission.id)
            
        except Room.DoesNotExist:
            messages.error(request, 'Invalid room number')
        except Exception as e:
            messages.error(request, f'Error transferring patient: {str(e)}')
    
    context = {
        'admission': admission,
        'available_rooms': Room.objects.filter(is_active=True, is_occupied=False)
    }
    return render(request, 'admit/room_transfer.html', context)

@login_required
def discharge_patient(request, admission_id):
    """View for discharging patient"""
    admission = get_object_or_404(Admission, id=admission_id)
    
    if request.method == 'POST':
        try:
            admission.discharge_date = timezone.now()
            admission.status = 'DISCHARGED'
            admission.save()
            
            # Free up the room
            room = Room.objects.get(room_number=admission.room_number)
            room.is_occupied = False
            room.save()
            
            messages.success(request, 'Patient discharged successfully')
            return redirect('admit:admission_list')
            
        except Exception as e:
            messages.error(request, f'Error discharging patient: {str(e)}')
    
    # Calculate total days and charges
    days = (timezone.now().date() - admission.admission_date.date()).days or 1
    total_charge = days * admission.daily_charge
    
    context = {
        'admission': admission,
        'days': days,
        'total_charge': total_charge
    }
    return render(request, 'admit/discharge_patient.html', context)

# Continue with more views...
