from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q
from django.utils import timezone
from .models import ScanTest, ScanResult, ScanImage, ScanVideo
from reception.models import Patient
from docter.models import Doctor, ReferralOrder

@login_required
def scan_dashboard(request):
    """Dashboard view for scanning department"""
    today = timezone.now().date()
    
    # Get today's tests
    pending_tests = ScanTest.objects.filter(
        test_date__date=today,
        status='PENDING'
    ).select_related('patient', 'doctor')
    
    in_progress = ScanTest.objects.filter(
        test_date__date=today,
        status='IN_PROGRESS'
    ).select_related('patient', 'doctor')
    
    context = {
        'pending_count': pending_tests.count(),
        'in_progress_count': in_progress.count(),
        'completed_count': ScanTest.objects.filter(
            test_date__date=today,
            status='COMPLETED'
        ).count(),
        'pending_tests': pending_tests[:10],
        'in_progress_tests': in_progress[:5]
    }
    return render(request, 'scaning/dashboard.html', context)

@login_required
def scan_list(request):
    """View for listing scan tests"""
    status = request.GET.get('status', 'PENDING')
    scan_type = request.GET.get('type')
    query = request.GET.get('q')
    
    scans = ScanTest.objects.select_related('patient', 'doctor')
    
    if status:
        scans = scans.filter(status=status)
    if scan_type:
        scans = scans.filter(scan_type=scan_type)
    if query:
        scans = scans.filter(
            Q(patient__name__icontains=query) |
            Q(patient__patient_id__icontains=query)
        )
    
    context = {
        'scans': scans,
        'scan_types': dict(ScanTest.SCAN_TYPES),
        'current_status': status,
        'selected_type': scan_type
    }
    return render(request, 'scaning/scan_list.html', context)

@login_required
def new_scan(request, referral_id=None):
    """View for registering new scan"""
    referral = None
    if referral_id:
        referral = get_object_or_404(ReferralOrder, id=referral_id)
    
    if request.method == 'POST':
        try:
            scan = ScanTest(
                patient_id=request.POST.get('patient'),
                consultation_id=referral.consultation.id if referral else None,
                doctor_id=request.POST.get('doctor'),
                scan_type=request.POST.get('scan_type'),
                specific_test=request.POST.get('specific_test'),
                fee=request.POST.get('fee'),
                notes=request.POST.get('notes')
            )
            scan.save()
            
            messages.success(request, 'Scan test registered successfully')
            return redirect('scaning:scan_detail', scan_id=scan.id)
            
        except Exception as e:
            messages.error(request, f'Error registering scan: {str(e)}')
    
    context = {
        'referral': referral,
        'patients': Patient.objects.filter(is_active=True),
        'doctors': Doctor.objects.filter(is_available=True),
        'scan_types': ScanTest.SCAN_TYPES
    }
    return render(request, 'scaning/new_scan.html', context)

@login_required
def scan_detail(request, scan_id):
    """View for scan test details"""
    scan = get_object_or_404(
        ScanTest.objects.select_related('patient', 'doctor'),
        id=scan_id
    )
    
    context = {
        'scan': scan,
        'result': scan.scanresult_set.first(),
        'images': scan.scanimage_set.all(),
        'videos': scan.scanvideo_set.all()
    }
    return render(request, 'scaning/scan_detail.html', context)

@login_required
def upload_media(request, scan_id):
    """View for uploading scan images/videos"""
    scan = get_object_or_404(ScanTest, id=scan_id)
    
    if request.method == 'POST':
        try:
            # Handle image uploads
            for image in request.FILES.getlist('images'):
                ScanImage.objects.create(
                    scan=scan,
                    image=image,
                    description=request.POST.get('image_description')
                )
            
            # Handle video uploads
            for video in request.FILES.getlist('videos'):
                ScanVideo.objects.create(
                    scan=scan,
                    video=video,
                    description=request.POST.get('video_description')
                )
            
            messages.success(request, 'Media files uploaded successfully')
            return redirect('scaning:scan_detail', scan_id=scan.id)
            
        except Exception as e:
            messages.error(request, f'Error uploading media: {str(e)}')
    
    return render(request, 'scaning/upload_media.html', {'scan': scan})

@login_required
def manage_images(request, scan_id):
    """View for managing scan images"""
    scan = get_object_or_404(ScanTest, id=scan_id)
    
    if request.method == 'POST':
        try:
            # Delete selected images
            image_ids = request.POST.getlist('delete_images')
            ScanImage.objects.filter(id__in=image_ids).delete()
            
            messages.success(request, 'Selected images deleted successfully')
            return redirect('scaning:scan_detail', scan_id=scan.id)
            
        except Exception as e:
            messages.error(request, f'Error managing images: {str(e)}')
    
    context = {
        'scan': scan,
        'images': scan.scanimage_set.all()
    }
    return render(request, 'scaning/manage_images.html', context)

@login_required
def manage_videos(request, scan_id):
    """View for managing scan videos"""
    scan = get_object_or_404(ScanTest, id=scan_id)
    
    if request.method == 'POST':
        try:
            # Delete selected videos
            video_ids = request.POST.getlist('delete_videos')
            ScanVideo.objects.filter(id__in=video_ids).delete()
            
            messages.success(request, 'Selected videos deleted successfully')
            return redirect('scaning:scan_detail', scan_id=scan.id)
            
        except Exception as e:
            messages.error(request, f'Error managing videos: {str(e)}')
    
    context = {
        'scan': scan,
        'videos': scan.scanvideo_set.all()
    }
    return render(request, 'scaning/manage_videos.html', context)

@login_required
def update_status(request, scan_id):
    """View for updating scan status"""
    scan = get_object_or_404(ScanTest, id=scan_id)
    
    if request.method == 'POST':
        try:
            new_status = request.POST.get('status')
            scan.status = new_status
            scan.save()
            
            messages.success(request, f'Scan status updated to {new_status}')
            return redirect('scaning:scan_detail', scan_id=scan.id)
            
        except Exception as e:
            messages.error(request, f'Error updating status: {str(e)}')
    
    return render(request, 'scaning/update_status.html', {'scan': scan})

@login_required
def print_report(request, scan_id):
    """View for printing scan report"""
    scan = get_object_or_404(ScanTest, id=scan_id)
    
    if not scan.scanresult_set.exists():
        messages.error(request, 'No results found for this scan')
        return redirect('scaning:scan_detail', scan_id=scan.id)
    
    context = {
        'scan': scan,
        'result': scan.scanresult_set.first(),
        'images': scan.scanimage_set.all()[:4],  # Limit to 4 images for report
        'hospital_name': 'Your Hospital Name',
        'hospital_address': 'Hospital Address'
    }
    return render(request, 'scaning/print_report.html', context)

@login_required
def patient_history(request, patient_id):
    """View for patient's scan history"""
    patient = get_object_or_404(Patient, id=patient_id)
    scans = ScanTest.objects.filter(patient=patient).order_by('-test_date')
    
    context = {
        'patient': patient,
        'scans': scans
    }
    return render(request, 'scaning/patient_history.html', context)
