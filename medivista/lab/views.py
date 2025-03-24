from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone
from .models import LabTest
from reception.models import Patient
from docter.models import Doctor, ReferralOrder

@login_required
def lab_dashboard(request):
    """Dashboard view for laboratory"""
    today = timezone.now().date()
    
    # Get today's tests
    pending_tests = LabTest.objects.filter(
        test_date__date=today,
        status='PENDING'
    ).select_related('patient')
    
    in_progress_tests = LabTest.objects.filter(
        test_date__date=today,
        status='IN_PROGRESS'
    ).select_related('patient')
    
    completed_tests = LabTest.objects.filter(
        test_date__date=today,
        status='COMPLETED'
    ).select_related('patient')
    
    context = {
        'pending_count': pending_tests.count(),
        'in_progress_count': in_progress_tests.count(),
        'completed_count': completed_tests.count(),
        'pending_tests': pending_tests[:10],
        'recent_completed': completed_tests[:5]
    }
    return render(request, 'lab/dashboard.html', context)

@login_required
def test_list(request):
    """View for listing lab tests"""
    status = request.GET.get('status', 'PENDING')
    date = request.GET.get('date', timezone.now().date())
    query = request.GET.get('q')
    
    tests = LabTest.objects.select_related('patient')
    
    if status:
        tests = tests.filter(status=status)
    if date:
        tests = tests.filter(test_date__date=date)
    if query:
        tests = tests.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query) |
            Q(test_name__icontains=query)
        )
    
    context = {
        'tests': tests,
        'current_status': status,
        'selected_date': date
    }
    return render(request, 'lab/test_list.html', context)

@login_required
def new_test(request, referral_id=None):
    """View for registering new lab test"""
    referral = None
    if referral_id:
        referral = get_object_or_404(ReferralOrder, id=referral_id)
    
    if request.method == 'POST':
        try:
            test = LabTest(
                patient_id=request.POST.get('patient'),
                consultation_id=referral.consultation.id if referral else None,
                test_name=request.POST.get('test_name'),
                normal_range=request.POST.get('normal_range'),
                fee=request.POST.get('fee'),
                status='PENDING'
            )
            test.save()
            
            messages.success(request, 'Lab test registered successfully')
            return redirect('lab:test_detail', test_id=test.id)
            
        except Exception as e:
            messages.error(request, f'Error registering test: {str(e)}')
    
    context = {
        'referral': referral,
        'patients': Patient.objects.filter(is_active=True)
    }
    return render(request, 'lab/new_test.html', context)

@login_required
def test_detail(request, test_id):
    """View for test details and results"""
    test = get_object_or_404(LabTest, id=test_id)
    
    context = {
        'test': test,
        'patient_history': LabTest.objects.filter(
            patient=test.patient
        ).exclude(id=test_id).order_by('-test_date')
    }
    return render(request, 'lab/test_detail.html', context)

@login_required
def add_result(request, test_id):
    """View for adding test results"""
    test = get_object_or_404(LabTest, id=test_id)
    
    if request.method == 'POST':
        try:
            test.result = request.POST.get('result')
            test.status = 'COMPLETED'
            test.completed_date = timezone.now()
            
            # Check if result is outside normal range
            result_value = float(request.POST.get('result_value', 0))
            normal_min, normal_max = map(float, test.normal_range.split('-'))
            
            if result_value < normal_min or result_value > normal_max:
                test.is_abnormal = True
                messages.warning(request, 'Test result is outside normal range!')
            
            test.save()
            
            # Update referral if exists
            if test.consultation:
                referral = test.consultation.referralorder_set.filter(
                    referral_type='LAB'
                ).first()
                if referral:
                    referral.is_completed = True
                    referral.completed_date = timezone.now()
                    referral.save()
            
            messages.success(request, 'Test results added successfully')
            return redirect('lab:test_detail', test_id=test.id)
            
        except Exception as e:
            messages.error(request, f'Error adding test results: {str(e)}')
    
    return render(request, 'lab/add_result.html', {'test': test})

@login_required
def update_test_status(request, test_id):
    """View for updating test status"""
    test = get_object_or_404(LabTest, id=test_id)
    
    if request.method == 'POST':
        try:
            new_status = request.POST.get('status')
            test.status = new_status
            
            if new_status == 'IN_PROGRESS':
                messages.info(request, 'Test marked as in progress')
            elif new_status == 'COMPLETED':
                test.completed_date = timezone.now()
                messages.success(request, 'Test marked as completed')
            
            test.save()
            return redirect('lab:test_detail', test_id=test.id)
            
        except Exception as e:
            messages.error(request, f'Error updating test status: {str(e)}')
    
    return render(request, 'lab/update_status.html', {'test': test})

@login_required
def print_report(request, test_id):
    """View for printing test report"""
    test = get_object_or_404(LabTest, id=test_id)
    
    if test.status != 'COMPLETED':
        messages.error(request, 'Cannot print report for incomplete test')
        return redirect('lab:test_detail', test_id=test.id)
    
    context = {
        'test': test,
        'hospital_name': 'Your Hospital Name',
        'hospital_address': 'Hospital Address',
        'print_date': timezone.now()
    }
    return render(request, 'lab/print_report.html', context)

@login_required
def patient_history(request, patient_id):
    """View for patient's lab test history"""
    patient = get_object_or_404(Patient, id=patient_id)
    tests = LabTest.objects.filter(patient=patient).order_by('-test_date')
    
    context = {
        'patient': patient,
        'tests': tests
    }
    return render(request, 'lab/patient_history.html', context)
