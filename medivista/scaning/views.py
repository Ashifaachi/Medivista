from django.contrib.auth.decorators import login_required

from core import imaging

from .models import ScanImage, ScanResult, ScanTest, ScanVideo

CFG = imaging.ImagingConfig(
    ns='scaning', title='Scan', test_model=ScanTest, result_model=ScanResult, image_model=ScanImage,
    video_model=ScanVideo, date_field='test_date', result_fk='scan_test', media_fk='scan_result',
    result_user_field='uploaded_by', result_date_field='uploaded_at',
    describe=lambda t: f'{t.get_scan_type_display()}' + (f' — {t.specific_test}' if t.specific_test else ''),
    list_columns=[('Date', 'test_date'), ('Patient', 'patient.name'), ('Patient ID', 'patient.patient_id'),
                  ('Scan', 'scan_type'), ('Details', 'specific_test'), ('Urgent', 'is_urgent'), ('Status', 'status')],
    new_fields=['scan_type', 'specific_test'],
)

scan_list = imaging.make_list_view(CFG)


@login_required
def dashboard(request):
    return imaging.dashboard(request, CFG)


@login_required
def new_scan(request):
    return imaging.new_test(request, CFG, 'scan_detail')


@login_required
def scan_detail(request, scan_id):
    return imaging.detail(request, CFG, scan_id)


@login_required
def update_status(request, scan_id):
    return imaging.update_status(request, CFG, scan_id)


@login_required
def add_result(request, scan_id):
    return imaging.add_result(request, CFG, scan_id)


@login_required
def upload_image(request, scan_id):
    return imaging.upload_media(request, CFG, scan_id, 'image')


@login_required
def upload_video(request, scan_id):
    return imaging.upload_media(request, CFG, scan_id, 'video')


@login_required
def delete_image(request, image_id):
    return imaging.delete_media(request, CFG, image_id, 'image')


@login_required
def delete_video(request, video_id):
    return imaging.delete_media(request, CFG, video_id, 'video')


@login_required
def print_report(request, scan_id):
    return imaging.print_report(request, CFG, scan_id)


@login_required
def patient_history(request, patient_id):
    return imaging.patient_history(request, CFG, patient_id)


@login_required
def daily_report(request):
    return imaging.report(request, CFG)


@login_required
def monthly_report(request):
    return imaging.report(request, CFG, monthly=True)
