from django.contrib.auth.decorators import login_required

from core import imaging

from .models import XRayImage, XRayResult, XRayTest

CFG = imaging.ImagingConfig(
    ns='x_ray', title='X-Ray', test_model=XRayTest, result_model=XRayResult, image_model=XRayImage,
    date_field='ordered_date', result_fk='test', media_fk='result', result_user_field='technician',
    describe=lambda t: f'{t.test_type} — {t.body_part} ({t.get_view_display()})',
    list_columns=[('Ordered', 'ordered_date'), ('Patient', 'patient.name'), ('Patient ID', 'patient.patient_id'),
                  ('Test', 'test_type'), ('Body part', 'body_part'), ('Urgent', 'is_urgent'), ('Status', 'status')],
    new_fields=['test_type', 'body_part', 'view'],
)

xray_list = imaging.make_list_view(CFG)


@login_required
def dashboard(request):
    return imaging.dashboard(request, CFG)


@login_required
def new_xray(request):
    return imaging.new_test(request, CFG, 'xray_detail')


@login_required
def xray_detail(request, xray_id):
    return imaging.detail(request, CFG, xray_id)


@login_required
def update_status(request, xray_id):
    return imaging.update_status(request, CFG, xray_id)


@login_required
def add_result(request, xray_id):
    return imaging.add_result(request, CFG, xray_id)


@login_required
def upload_image(request, xray_id):
    return imaging.upload_media(request, CFG, xray_id, 'image')


@login_required
def delete_image(request, image_id):
    return imaging.delete_media(request, CFG, image_id, 'image')


@login_required
def print_report(request, xray_id):
    return imaging.print_report(request, CFG, xray_id)


@login_required
def patient_history(request, patient_id):
    return imaging.patient_history(request, CFG, patient_id)


@login_required
def daily_report(request):
    return imaging.report(request, CFG)


@login_required
def monthly_report(request):
    return imaging.report(request, CFG, monthly=True)
