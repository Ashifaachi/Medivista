"""Shared views for the imaging departments (X-Ray and Scanning).

Each department passes an ImagingConfig describing its models and URL names;
the pages render the shared templates core/imaging_*.html.
"""
from dataclasses import dataclass, field

from django import forms
from django.contrib import messages
from django.db.models import Count, Q, Sum
from django.shortcuts import get_object_or_404, redirect, render
from django.urls import reverse
from django.utils import timezone

from .reports import money, selected_date, selected_month
from .views import GenericList, style_form


@dataclass
class ImagingConfig:
    ns: str                       # URL namespace, e.g. 'x_ray'
    title: str                    # 'X-Ray'
    test_model: type
    result_model: type
    image_model: type
    video_model: type = None
    date_field: str = 'ordered_date'
    result_fk: str = 'test'               # FK name on the result model pointing at the test
    media_fk: str = 'result'              # FK name on image/video models pointing at the result
    result_user_field: str = 'technician'
    result_date_field: str = 'created_at'
    describe: callable = str              # test -> "Chest PA" style label
    list_columns: list = field(default_factory=list)
    new_fields: list = field(default_factory=list)

    def url(self, name, *args):
        return reverse(f'{self.ns}:{name}', args=args)


ACTIVE = ['PENDING', 'IN_PROGRESS']


def dashboard(request, cfg):
    today = timezone.localdate()
    tests = cfg.test_model.objects.select_related('patient')
    active = tests.filter(status__in=ACTIVE)
    done_today = tests.filter(status='COMPLETED', completed_at__date=today)
    return render(request, 'core/imaging_dashboard.html', {
        'cfg': cfg, 'page_title': f'{cfg.title} Dashboard',
        'cards': [
            ('Pending', active.filter(status='PENDING').count(), 'fa-hourglass-half'),
            ('In progress', active.filter(status='IN_PROGRESS').count(), 'fa-spinner'),
            ('Completed today', done_today.count(), 'fa-check-circle'),
            ('Urgent waiting', active.filter(is_urgent=True).count(), 'fa-triangle-exclamation'),
        ],
        'worklist': [(t, cfg.describe(t)) for t in active[:15]],
        'recent': [(t, cfg.describe(t)) for t in tests.filter(status='COMPLETED').order_by('-completed_at')[:8]],
    })


def make_list_view(cfg):
    class TestList(GenericList):
        model = cfg.test_model
        page_title = f'{cfg.title} Tests'
        columns = cfg.list_columns
        search_fields = ['patient__first_name', 'patient__last_name', 'patient__patient_id']
        status_field = 'status'
        header_actions = [(f'New {cfg.title}', f'{cfg.ns}:new_{"xray" if cfg.ns == "x_ray" else "scan"}', 'fa-plus')]
        row_actions = [('Open', f'{cfg.ns}:{"xray" if cfg.ns == "x_ray" else "scan"}_detail', 'fa-eye', 'btn-outline-primary'),
                       ('Print', f'{cfg.ns}:print_report', 'fa-print', 'btn-outline-secondary')]

        def get_queryset(self):
            return super().get_queryset().select_related('patient')
    return TestList.as_view()


def new_test(request, cfg, detail_name):
    from reception.models import Patient

    class NewForm(forms.ModelForm):
        class Meta:
            model = cfg.test_model
            fields = ['patient', 'ordered_by'] + cfg.new_fields + ['fee', 'is_urgent', 'notes']

        def __init__(self, *a, **kw):
            super().__init__(*a, **kw)
            self.fields['patient'].queryset = Patient.objects.filter(is_active=True)
            style_form(self)

    form = NewForm(request.POST or None, initial={'patient': request.GET.get('patient')})
    if request.method == 'POST' and form.is_valid():
        test = form.save()
        messages.success(request, f'{cfg.title} booked for {test.patient.name}.')
        return redirect(f'{cfg.ns}:{detail_name}', test.pk)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'New {cfg.title}',
                                              'back_url': cfg.url('dashboard')})


def detail(request, cfg, pk):
    test = get_object_or_404(cfg.test_model.objects.select_related('patient', 'ordered_by__user'), pk=pk)
    results = test.results.prefetch_related('images', *(['videos'] if cfg.video_model else []))
    return render(request, 'core/imaging_detail.html', {
        'cfg': cfg, 'page_title': f'{cfg.title} — {cfg.describe(test)}', 'test': test, 'label': cfg.describe(test),
        'results': results, 'statuses': cfg.test_model.TEST_STATUS,
        'history': [(t, cfg.describe(t)) for t in cfg.test_model.objects.filter(patient=test.patient).exclude(pk=test.pk)[:10]],
        'detail_url_name': f'{cfg.ns}:{"xray" if cfg.ns == "x_ray" else "scan"}_detail',
    })


def update_status(request, cfg, pk):
    test = get_object_or_404(cfg.test_model, pk=pk)
    if request.method == 'POST':
        status = request.POST.get('status')
        if status not in dict(cfg.test_model.TEST_STATUS):
            messages.error(request, 'Unknown status.')
        elif status == 'COMPLETED' and not test.results.exists():
            messages.warning(request, 'Add the report before marking this test completed.')
        else:
            test.set_status(status)
            messages.success(request, f'Status changed to {test.get_status_display()}.')
    return redirect(request.POST.get('next') or cfg.url('xray_detail' if cfg.ns == 'x_ray' else 'scan_detail', pk))


def add_result(request, cfg, pk):
    test = get_object_or_404(cfg.test_model.objects.select_related('patient'), pk=pk)
    result_fields = ['findings', 'impression', 'is_critical'] + (['radiologist_comment'] if cfg.ns == 'scaning' else [])

    class ResultForm(forms.ModelForm):
        image = forms.ImageField(required=False, help_text='Optional: attach an image now (more can be added later).')

        class Meta:
            model = cfg.result_model
            fields = result_fields

        def __init__(self, *a, **kw):
            super().__init__(*a, **kw)
            style_form(self)

    form = ResultForm(request.POST or None, request.FILES or None)
    if request.method == 'POST' and form.is_valid():
        result = form.save(commit=False)
        setattr(result, cfg.result_fk, test)
        setattr(result, cfg.result_user_field, request.user)
        result.save()
        if form.cleaned_data.get('image'):
            cfg.image_model.objects.create(**{cfg.media_fk: result, 'image': form.cleaned_data['image']})
        test.set_status('COMPLETED')
        messages.success(request, 'Report saved and test marked completed.')
        return redirect(cfg.url('xray_detail' if cfg.ns == 'x_ray' else 'scan_detail', pk))
    return render(request, 'core/form.html', {
        'form': form, 'page_title': f'Report — {cfg.describe(test)} ({test.patient.name})',
        'back_url': cfg.url('xray_detail' if cfg.ns == 'x_ray' else 'scan_detail', pk), 'submit_label': 'Save report',
    })


def upload_media(request, cfg, pk, kind='image'):
    test = get_object_or_404(cfg.test_model, pk=pk)
    result = test.get_latest_result()
    back = cfg.url('xray_detail' if cfg.ns == 'x_ray' else 'scan_detail', pk)
    if result is None:
        messages.warning(request, 'Write the report first; images are attached to a report.')
        return redirect(back)
    model = cfg.image_model if kind == 'image' else cfg.video_model
    file_field = 'image' if kind == 'image' else 'video'

    class UploadForm(forms.ModelForm):
        class Meta:
            fields = [file_field, 'description']
    UploadForm.Meta.model = model
    form = UploadForm(request.POST or None, request.FILES or None)
    style_form(form)
    if request.method == 'POST' and form.is_valid():
        obj = form.save(commit=False)
        setattr(obj, cfg.media_fk, result)
        obj.save()
        messages.success(request, f'{kind.title()} uploaded.')
        return redirect(back)
    return render(request, 'core/form.html', {'form': form, 'page_title': f'Upload {kind} — {cfg.describe(test)}',
                                              'back_url': back, 'submit_label': 'Upload'})


def delete_media(request, cfg, media_id, kind='image'):
    model = cfg.image_model if kind == 'image' else cfg.video_model
    obj = get_object_or_404(model, pk=media_id)
    test = getattr(getattr(obj, cfg.media_fk), cfg.result_fk)
    back = cfg.url('xray_detail' if cfg.ns == 'x_ray' else 'scan_detail', test.pk)
    if request.method == 'POST':
        getattr(obj, kind).delete(save=False)
        obj.delete()
        messages.success(request, f'{kind.title()} removed.')
        return redirect(back)
    return render(request, 'core/confirm.html', {'page_title': f'Remove {kind}', 'back_url': back,
                                                 'message': f'Remove this {kind} from the report?', 'confirm_label': 'Remove'})


def print_report(request, cfg, pk):
    test = get_object_or_404(cfg.test_model.objects.select_related('patient', 'ordered_by__user'), pk=pk)
    return render(request, 'core/imaging_report.html', {
        'cfg': cfg, 'test': test, 'label': cfg.describe(test), 'result': test.get_latest_result(),
    })


def patient_history(request, cfg, patient_id):
    from reception.models import Patient
    patient = get_object_or_404(Patient, pk=patient_id)
    tests = cfg.test_model.objects.filter(patient=patient)
    return render(request, 'core/imaging_history.html', {
        'cfg': cfg, 'page_title': f'{cfg.title} history — {patient.name}', 'patient': patient,
        'rows': [(t, cfg.describe(t), t.get_latest_result()) for t in tests],
        'detail_url_name': f'{cfg.ns}:{"xray" if cfg.ns == "x_ray" else "scan"}_detail',
    })


def report(request, cfg, monthly=False):
    if monthly:
        start, end, month = selected_month(request)
        extra = {'filter': 'month', 'selected_month': month, 'page_title': f'{cfg.title} Monthly Report — {start:%B %Y}'}
    else:
        start = end = selected_date(request)
        extra = {'filter': 'date', 'selected_date': start, 'page_title': f'{cfg.title} Daily Report — {start:%d %b %Y}'}
    tests = cfg.test_model.objects.filter(**{f'{cfg.date_field}__date__range': (start, end)}).exclude(status='CANCELLED')
    by_status = {r['status']: r['n'] for r in tests.values('status').annotate(n=Count('id'))}
    ctx = {
        'cards': [
            ('Tests', tests.count(), 'fa-list'),
            ('Completed', by_status.get('COMPLETED', 0), 'fa-check-circle'),
            ('Pending', by_status.get('PENDING', 0) + by_status.get('IN_PROGRESS', 0), 'fa-hourglass-half'),
            ('Revenue', money(tests.aggregate(s=Sum('fee'))['s']), 'fa-indian-rupee-sign'),
        ],
        'tables': [{
            'title': 'Tests', 'headers': ['Date', 'Patient', 'Test', 'Urgent', 'Status', 'Fee'],
            'rows': [(timezone.localtime(getattr(t, cfg.date_field)).strftime('%d %b %H:%M'), t.patient.name, cfg.describe(t),
                      'Yes' if t.is_urgent else '', t.get_status_display(), money(t.fee)) for t in tests.select_related('patient')],
        }],
    }
    ctx.update(extra)
    return render(request, 'core/report.html', ctx)
