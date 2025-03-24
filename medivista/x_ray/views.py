from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone
from .models import XRayTest, XRayResult, XRayImage
from reception.models import Patient
from docter.models import Doctor, ReferralOrder

@login_required
def xray_dashboard(request):
    """Dashboard view for X-ray department"""
    today = timezone.now().date()
    
    # Get today's tests
    pending_tests = XRayTest.objects.filter(
        test_date__date=today,
        status='PENDING'
    ).select_related('patient', 'doctor')
    
    in_progress = XRayTest.objects.filter(
        test_date__date=today,
        status='IN_PROGRESS'
    ).select_related('patient', 'doctor')
    
    context = {
        'pending_count': pending_tests.count(),
        'in_progress_count': in_progress.count(),
        'completed_count': XRayTest.objects.filter(
            test_date__date=today,
            status='COMPLETED'
        ).count(),
        'pending_tests': pending_tests[:10],
        'in_progress_tests': in_progress[:5]
    }
    return render(request, 'x_ray/dashboard.html', context)

@login_required
def xray_list(request):
    """View for listing X-ray tests"""
    status = request.GET.get('status', 'PENDING')
    test_type = request.GET.get('type')
    query = request.GET.get('q')
    
    xrays = XRayTest.objects.select_related('patient', 'doctor')
    
    if status:
        xrays = xrays.filter(status=status)
    if test_type:
        xrays = xrays.filter(test_type=test_type)
    if query:
        xrays = xrays.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query)
        )
    
    context = {
        'xrays': xrays,
        'test_types': dict(XRayTest.TEST_TYPES),
        'current_status': status,
        'selected_type': test_type
    }
    return render(request, 'x_ray/xray_list.html', context)

@login_required
def new_xray(request, referral_id=None):
    """View for registering new X-ray"""
    referral = None
    if referral_id:
        referral = get_object_or_404(ReferralOrder, id=referral_id)
    
    if request.method == 'POST':
        try:
            xray = XRayTest(
                patient_id=request.POST.get('patient'),
                consultation_id=referral.consultation.id if referral else None,
                doctor_id=request.POST.get('doctor'),
                test_type=request.POST.get('test_type'),
                specific_test=request.POST.get('specific_test'),
                fee=request.POST.get('fee'),
                notes=request.POST.get('notes')
            )
            xray.save()
            
            messages.success(request, 'X-ray test registered successfully')
            return redirect('x_ray:xray_detail', xray_id=xray.id)
            
        except Exception as e:
            messages.error(request, f'Error registering X-ray: {str(e)}')
    
    context = {
        'referral': referral,
        'patients': Patient.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_available=True),
        'test_types': dict(XRayTest.TEST_TYPES)
    }
    return render(request, 'x_ray/new_xray.html', context)

@login_required
def xray_detail(request, xray_id):
    """View for X-ray test details"""
    xray = get_object_or_404(
        XRayTest.objects.select_related('patient', 'doctor'),
        id=xray_id
    )
    
    context = {
        'xray': xray,
        'latest_result': xray.get_latest_result(),
        'patient_history': XRayTest.objects.filter(
            patient=xray.patient
        ).exclude(id=xray_id).order_by('-test_date')
    }
    return render(request, 'x_ray/xray_detail.html', context)

@login_required
def add_result(request, xray_id):
    """View for adding X-ray results"""
    xray = get_object_or_404(XRayTest, id=xray_id)
    
    if request.method == 'POST':
        try:
            # Create X-ray result
            result = XRayResult.objects.create(
                xray_test=xray,
                findings=request.POST.get('findings'),
                impression=request.POST.get('impression'),
                radiologist_comment=request.POST.get('radiologist_comment'),
                is_critical=request.POST.get('is_critical') == 'on',
                uploaded_by=request.user
            )
            
            # Handle image uploads
            for image in request.FILES.getlist('images'):
                XRayImage.objects.create(
                    xray_result=result,
                    image=image,
                    description=request.POST.get('image_description')
                )
            
            # Update X-ray status
            xray.status = 'COMPLETED'
            xray.save()
            
            # Update referral if exists
            if xray.consultation:
                referral = xray.consultation.referralorder_set.filter(
                    referral_type='XRAY'
                ).first()
                if referral:
                    referral.is_completed = True
                    referral.completed_date = timezone.now()
                    referral.save()
            
            messages.success(request, 'X-ray results added successfully')
            return redirect('x_ray:xray_detail', xray_id=xray.id)
            
        except Exception as e:
            messages.error(request, f'Error adding results: {str(e)}')
    
    return render(request, 'x_ray/add_result.html', {'xray': xray})

@login_required
def update_status(request, xray_id):
    """View for updating X-ray status"""
    xray = get_object_or_404(XRayTest, id=xray_id)
    
    if request.method == 'POST':
        try:
            xray.status = request.POST.get('status')
            xray.technician_notes = request.POST.get('technician_notes')
            xray.save()
            
            messages.success(request, 'Status updated successfully')
            return redirect('x_ray:xray_detail', xray_id=xray.id)
            
        except Exception as e:
            messages.error(request, f'Error updating status: {str(e)}')
    
    context = {
        'xray': xray,
        'statuses': dict(XRayTest.TEST_STATUS)
    }
    return render(request, 'x_ray/update_status.html', context)

@login_required
def print_report(request, xray_id):
    """View for printing X-ray report"""
    xray = get_object_or_404(XRayTest, id=xray_id)
    result = xray.get_latest_result()
    
    if not result:
        messages.error(request, 'No results found for this X-ray')
        return redirect('x_ray:xray_detail', xray_id=xray.id)
    
    context = {
        'xray': xray,
        'result': result,
        'images': result.images.all(),
        'hospital_name': 'Your Hospital Name',
        'hospital_address': 'Hospital Address',
        'print_date': timezone.now()
    }
    return render(request, 'x_ray/print_report.html', context)
