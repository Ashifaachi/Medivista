from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone
from .models import (
    VitalSigns, Consultation, Prescription, 
    PrescribedMedicine, ReferralOrder
)
from reception.models import Patient, Token
from pharmacy.models import Medicine
from x_ray.models import XRayTest
from scaning.models import ScanTest
from admin_dashboard.models import Doctor, Department, DoctorSchedule, DoctorAvailability, DoctorRating, DoctorReview, DoctorProfile, Doctor

@login_required
def doctor_dashboard(request):
    """Dashboard view for doctors"""
    doctor = get_object_or_404(Doctor, user=request.user)
    today = timezone.now().date()
    
    # Get today's consultations
    consultations = Consultation.objects.filter(
        doctor=doctor,
        consultation_date__date=today
    ).select_related('patient', 'vital_signs')
    
    # Get waiting patients
    waiting_tokens = Token.objects.filter(
        doctor=doctor,
        date=today,
        status='WAITING'
    ).select_related('patient')
    
    context = {
        'doctor': doctor,
        'consultations': consultations,
        'waiting_count': waiting_tokens.count(),
        'waiting_tokens': waiting_tokens,
        'completed_count': consultations.filter(status='COMPLETED').count()
    }
    return render(request, 'docter/dashboard.html', context)

@login_required
def patient_queue(request):
    """View for managing patient queue"""
    doctor = get_object_or_404(Doctor, user=request.user)
    status = request.GET.get('status', 'WAITING')
    
    tokens = Token.objects.filter(
        doctor=doctor,
        date=timezone.now().date()
    ).select_related('patient')
    
    if status:
        tokens = tokens.filter(status=status)
    
    context = {
        'tokens': tokens,
        'current_status': status
    }
    return render(request, 'docter/patient_queue.html', context)

@login_required
def start_consultation(request, token_id):
    """View for starting patient consultation"""
    token = get_object_or_404(Token, id=token_id)
    doctor = get_object_or_404(Doctor, user=request.user)
    
    if request.method == 'POST':
        try:
            # Create consultation
            consultation = Consultation.objects.create(
                patient=token.patient,
                doctor=doctor,
                token_number=token.token_number,
                vital_signs_id=request.POST.get('vital_signs'),
                symptoms=request.POST.get('symptoms'),
                diagnosis=request.POST.get('diagnosis'),
                notes=request.POST.get('notes'),
                fee=doctor.consultation_fee
            )
            
            # Update token status
            token.status = 'IN_PROGRESS'
            token.save()
            
            return redirect('docter:consultation_detail', consultation_id=consultation.id)
            
        except Exception as e:
            messages.error(request, f'Error starting consultation: {str(e)}')
    
    context = {
        'token': token,
        'vital_signs': VitalSigns.objects.filter(patient=token.patient).last(),
        'previous_consultations': Consultation.objects.filter(
            patient=token.patient
        ).exclude(id=token_id).order_by('-consultation_date')
    }
    return render(request, 'docter/start_consultation.html', context)

@login_required
def consultation_detail(request, consultation_id):
    """View for consultation details"""
    consultation = get_object_or_404(
        Consultation.objects.select_related(
            'patient', 'doctor', 'vital_signs'
        ),
        id=consultation_id
    )
    
    # Get test results if any
    test_results = consultation.get_all_test_results()
    
    context = {
        'consultation': consultation,
        'prescription': getattr(consultation, 'prescription', None),
        'test_results': test_results,
        'patient_history': Consultation.objects.filter(
            patient=consultation.patient
        ).exclude(id=consultation_id).order_by('-consultation_date')
    }
    return render(request, 'docter/consultation_detail.html', context)

@login_required
def add_prescription(request, consultation_id):
    """View for adding prescription"""
    consultation = get_object_or_404(Consultation, id=consultation_id)
    
    if request.method == 'POST':
        try:
            # Create prescription
            prescription = Prescription.objects.create(
                consultation=consultation,
                created_by=request.user,
                instructions=request.POST.get('instructions')
            )
            
            # Add medicines
            medicines = request.POST.getlist('medicine')
            dosages = request.POST.getlist('dosage')
            frequencies = request.POST.getlist('frequency')
            durations = request.POST.getlist('duration')
            instructions = request.POST.getlist('med_instructions')
            
            for i in range(len(medicines)):
                PrescribedMedicine.objects.create(
                    prescription=prescription,
                    medicine_id=medicines[i],
                    dosage=dosages[i],
                    frequency=frequencies[i],
                    duration=durations[i],
                    instructions=instructions[i]
                )
            
            messages.success(request, 'Prescription added successfully')
            return redirect('docter:consultation_detail', consultation_id=consultation.id)
            
        except Exception as e:
            messages.error(request, f'Error adding prescription: {str(e)}')
    
    context = {
        'consultation': consultation,
        'medicines': Medicine.objects.filter(is_active=True),
        'frequencies': PrescribedMedicine.FREQUENCY_CHOICES
    }
    return render(request, 'docter/add_prescription.html', context)

@login_required
def add_referral(request, consultation_id):
    """View for adding referral"""
    consultation = get_object_or_404(Consultation, id=consultation_id)
    
    if request.method == 'POST':
        try:
            referral = ReferralOrder.objects.create(
                consultation=consultation,
                referral_type=request.POST.get('referral_type'),
                referral_notes=request.POST.get('referral_notes')
            )
            
            messages.success(request, 'Referral added successfully')
            
            # Create test record based on referral type
            if referral.referral_type == 'XRAY':
                XRayTest.objects.create(
                    patient=consultation.patient,
                    consultation=consultation,
                    test_type=request.POST.get('specific_test'),
                    fee=request.POST.get('fee')
                )
            elif referral.referral_type == 'SCAN':
                ScanTest.objects.create(
                    patient=consultation.patient,
                    consultation=consultation,
                    scan_type=request.POST.get('specific_test'),
                    fee=request.POST.get('fee')
                )
            
            return redirect('docter:consultation_detail', consultation_id=consultation.id)
            
        except Exception as e:
            messages.error(request, f'Error adding referral: {str(e)}')
    
    context = {
        'consultation': consultation,
        'referral_types': ReferralOrder.REFERRAL_TYPES
    }
    return render(request, 'docter/add_referral.html', context)

@login_required
def complete_consultation(request, consultation_id):
    """View for completing consultation"""
    consultation = get_object_or_404(Consultation, id=consultation_id)
    
    if request.method == 'POST':
        try:
            consultation.status = 'COMPLETED'
            consultation.save()
            
            # Update token status
            Token.objects.filter(
                patient=consultation.patient,
                date=consultation.consultation_date.date()
            ).update(status='COMPLETED')
            
            messages.success(request, 'Consultation completed successfully')
            return redirect('docter:patient_queue')
            
        except Exception as e:
            messages.error(request, f'Error completing consultation: {str(e)}')
    
    return redirect('docter:consultation_detail', consultation_id=consultation.id)
