from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone

from medivista.pharmacy.models import Medicine
from .models import (
    OPDepartment, OPConsultation, VitalSigns, 
    Diagnosis, Treatment, Prescription, PrescribedMedicine
)
from reception.models import Patient, Token
from docter.models import Doctor

@login_required
def op_dashboard(request):
    """Dashboard view for outpatient department"""
    today = timezone.now().date()
    
    # Get today's consultations
    consultations = OPConsultation.objects.filter(
        consultation_date__date=today
    ).select_related('patient', 'doctor', 'vital_signs')
    
    context = {
        'total_patients': consultations.count(),
        'completed': consultations.filter(status='COMPLETED').count(),
        'pending': consultations.filter(status='PENDING').count(),
        'recent_consultations': consultations.order_by('-consultation_date')[:10]
    }
    return render(request, 'op/dashboard.html', context)

@login_required
def consultation_list(request):
    """View for listing consultations"""
    status = request.GET.get('status')
    doctor = request.GET.get('doctor')
    department = request.GET.get('department')
    query = request.GET.get('q')
    
    consultations = OPConsultation.objects.select_related(
        'patient', 'doctor', 'doctor__user', 'vital_signs'
    )
    
    if status:
        consultations = consultations.filter(status=status)
    if doctor:
        consultations = consultations.filter(doctor_id=doctor)
    if department:
        consultations = consultations.filter(department_id=department)
    if query:
        consultations = consultations.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query)
        )
    
    context = {
        'consultations': consultations,
        'doctors': Doctor.objects.filter(is_available=True),
        'departments': OPDepartment.objects.all(),
        'selected_status': status,
        'selected_doctor': doctor,
        'selected_department': department
    }
    return render(request, 'op/consultation_list.html', context)

@login_required
def record_vitals(request, patient_id):
    """View for recording vital signs"""
    patient = get_object_or_404(Patient, id=patient_id)
    
    if request.method == 'POST':
        try:
            vital_signs = VitalSigns.objects.create(
                patient=patient,
                blood_pressure=request.POST.get('blood_pressure'),
                pulse_rate=request.POST.get('pulse_rate'),
                temperature=request.POST.get('temperature'),
                respiratory_rate=request.POST.get('respiratory_rate'),
                height=request.POST.get('height'),
                weight=request.POST.get('weight'),
                notes=request.POST.get('notes'),
                recorded_by=request.user
            )
            
            messages.success(request, 'Vital signs recorded successfully')
            return redirect('op:vitals_history', patient_id=patient.id)
            
        except Exception as e:
            messages.error(request, f'Error recording vital signs: {str(e)}')
    
    context = {
        'patient': patient,
        'previous_vitals': VitalSigns.objects.filter(
            patient=patient
        ).order_by('-date')[:5]
    }
    return render(request, 'op/record_vitals.html', context)

@login_required
def view_consultation(request, consultation_id):
    """View for consultation details"""
    consultation = get_object_or_404(
        OPConsultation.objects.select_related(
            'patient', 'doctor', 'doctor__user', 'vital_signs'
        ),
        id=consultation_id
    )
    
    context = {
        'consultation': consultation,
        'vital_signs': consultation.vital_signs,
        'prescription': getattr(consultation, 'prescription', None),
        'patient_history': OPConsultation.objects.filter(
            patient=consultation.patient
        ).exclude(id=consultation_id).order_by('-consultation_date')
    }
    return render(request, 'op/view_consultation.html', context)

@login_required
def add_prescription(request, consultation_id):
    """View for adding prescription"""
    consultation = get_object_or_404(OPConsultation, id=consultation_id)
    
    if request.method == 'POST':
        try:
            # Create prescription
            prescription = Prescription.objects.create(
                consultation=consultation,
                instructions=request.POST.get('instructions'),
                created_by=request.user
            )
            
            # Add medicines
            medicines = request.POST.getlist('medicine')
            dosages = request.POST.getlist('dosage')
            frequencies = request.POST.getlist('frequency')
            durations = request.POST.getlist('duration')
            
            for i in range(len(medicines)):
                PrescribedMedicine.objects.create(
                    prescription=prescription,
                    medicine_id=medicines[i],
                    dosage=dosages[i],
                    frequency=frequencies[i],
                    duration=durations[i]
                )
            
            messages.success(request, 'Prescription added successfully')
            return redirect('op:view_consultation', consultation_id=consultation.id)
            
        except Exception as e:
            messages.error(request, f'Error adding prescription: {str(e)}')
    
    context = {
        'consultation': consultation,
        'medicines': Medicine.objects.filter(is_active=True),
        'frequencies': PrescribedMedicine.FREQUENCY_CHOICES
    }
    return render(request, 'op/add_prescription.html', context)

@login_required
def print_prescription(request, consultation_id):
    """View for printing prescription"""
    consultation = get_object_or_404(OPConsultation, id=consultation_id)
    
    if not hasattr(consultation, 'prescription'):
        messages.error(request, 'No prescription found for this consultation')
        return redirect('op:view_consultation', consultation_id=consultation_id)
    
    context = {
        'consultation': consultation,
        'prescription': consultation.prescription,
        'medicines': consultation.prescription.medicines.all()
    }
    return render(request, 'op/print_prescription.html', context)
