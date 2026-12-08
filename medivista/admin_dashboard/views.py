from django.contrib import messages
from django.contrib.auth import authenticate, login, logout, update_session_auth_hash
from django.contrib.auth.decorators import login_required, user_passes_test
from django.contrib.auth.forms import PasswordChangeForm
from django.db.models import Count, Q, Sum
from django.http import JsonResponse
from django.shortcuts import redirect, render
from django.urls import reverse_lazy
from django.utils import timezone

from core.reports import date_range, money
from core.revenue import totals
from core.views import (AdminRequiredMixin, GenericCreate, GenericDelete, GenericList, GenericUpdate, model_form,
                        style_form)

from .forms import DoctorForm, LoginForm, ProfileForm, StaffForm
from .models import (Department, Doctor, Expense, ExpenseCategory, Room, RoomType, Specialization, Staff,
                     StaffRole)


def is_admin(user):
    return user.is_authenticated and user.is_superuser


# --------------------------------------------------------------------------- auth

def login_view(request):
    if request.user.is_authenticated:
        return redirect('home')
    form = LoginForm(request.POST or None)
    if request.method == 'POST' and form.is_valid():
        user = authenticate(request, username=form.cleaned_data['username'], password=form.cleaned_data['password'])
        if user is not None and user.is_active:
            login(request, user)
            messages.success(request, f'Welcome, {user.get_full_name() or user.username}!')
            return redirect(request.GET.get('next') or 'home')
        messages.error(request, 'Invalid username or password.')
    return render(request, 'admin_dashboard/login.html', {'form': form})


def logout_view(request):
    logout(request)
    messages.info(request, 'You have been logged out.')
    return redirect('login')


# --------------------------------------------------------------------------- dashboard

@user_passes_test(is_admin)
def dashboard(request):
    from admit.models import Admission
    from icu.models import ICUAdmission
    from lab.models import LabTest
    from pharmacy.models import Medicine, Sale
    from reception.models import Patient, Token
    from scaning.models import ScanTest
    from x_ray.models import XRayTest

    today = timezone.localdate()
    tokens_today = Token.objects.filter(date=today)
    rooms = Room.objects.filter(is_active=True)
    occupied = rooms.filter(is_occupied=True).count()
    today_totals = totals(today, today)
    month_totals = totals(today.replace(day=1), today)

    context = {
        'page_title': 'Hospital Dashboard',
        'cards': [
            ('Patients registered', Patient.objects.count(), 'fa-users'),
            ("Today's OP tokens", tokens_today.count(), 'fa-ticket'),
            ('In-patients now', Admission.objects.filter(status='ADMITTED').count(), 'fa-bed-pulse'),
            ('ICU patients now', ICUAdmission.objects.filter(status='ADMITTED').count(), 'fa-heart-pulse'),
            ('Room occupancy', f'{occupied}/{rooms.count()}', 'fa-door-closed'),
            ('Pending diagnostics', LabTest.objects.filter(status__in=['PENDING', 'SAMPLE_COLLECTED', 'IN_PROGRESS']).count()
             + XRayTest.objects.filter(status__in=['PENDING', 'IN_PROGRESS']).count()
             + ScanTest.objects.filter(status__in=['PENDING', 'IN_PROGRESS']).count(), 'fa-microscope'),
            ("Today's income", money(today_totals['total_income']), 'fa-indian-rupee-sign'),
            ('This month net', money(month_totals['net']), 'fa-chart-line'),
        ],
        'tokens_by_department': tokens_today.values('department__name').annotate(
            total=Count('id'), waiting=Count('id', filter=Q(status='WAITING')),
            done=Count('id', filter=Q(status='COMPLETED'))).order_by('department__name'),
        'today_income': today_totals['income'],
        'recent_patients': Patient.objects.order_by('-created_at')[:6],
        'recent_sales': Sale.objects.select_related('patient').order_by('-date')[:6],
        'low_stock': [m for m in Medicine.objects.filter(is_active=True) if m.is_low_stock][:6],
        'counts': {
            'departments': Department.objects.filter(is_active=True).count(),
            'doctors': Doctor.objects.filter(is_active=True).count(),
            'staff': Staff.objects.filter(is_active=True).count(),
        },
    }
    return render(request, 'admin_dashboard/dashboard.html', context)


# --------------------------------------------------------------------------- master data (generic CRUD)

def crud(model, fields, columns, search, title, plural, ns_name, form_class=None, status_field=None):
    """Build list/create/update/delete views for a simple model."""
    form_class = form_class or model_form(model, fields)
    list_url = reverse_lazy(f'admin_dashboard:{ns_name}_list')

    class ListPage(AdminRequiredMixin, GenericList):
        pass
    ListPage.model = model
    ListPage.page_title = plural
    ListPage.columns = columns
    ListPage.search_fields = search
    ListPage.status_field = status_field
    ListPage.header_actions = [(f'Add {title}', f'admin_dashboard:{ns_name}_create', 'fa-plus')]
    ListPage.row_actions = [
        ('Edit', f'admin_dashboard:{ns_name}_edit', 'fa-pen', 'btn-outline-primary'),
        ('Delete', f'admin_dashboard:{ns_name}_delete', 'fa-trash', 'btn-outline-danger'),
    ]

    class CreatePage(AdminRequiredMixin, GenericCreate):
        pass
    CreatePage.model, CreatePage.form_class = model, form_class
    CreatePage.page_title, CreatePage.success_url, CreatePage.back_url = f'Add {title}', list_url, list_url

    class UpdatePage(AdminRequiredMixin, GenericUpdate):
        pass
    UpdatePage.model, UpdatePage.form_class = model, form_class
    UpdatePage.page_title, UpdatePage.success_url, UpdatePage.back_url = f'Edit {title}', list_url, list_url

    class DeletePage(AdminRequiredMixin, GenericDelete):
        pass
    DeletePage.model = model
    DeletePage.page_title, DeletePage.success_url, DeletePage.back_url = f'Delete {title}', list_url, list_url

    return ListPage.as_view(), CreatePage.as_view(), UpdatePage.as_view(), DeletePage.as_view()


NAMED = ['name', 'code', 'description', 'is_active']
NAMED_COLUMNS = [('Name', 'name'), ('Code', 'code'), ('Description', 'description'), ('Active', 'is_active')]

department_list, department_create, department_edit, department_delete = crud(
    Department, ['name', 'description', 'is_active'],
    [('Name', 'name'), ('Description', 'description'), ('Doctors', 'doctors.count'), ('Active', 'is_active')],
    ['name'], 'Department', 'Departments', 'department')

specialization_list, specialization_create, specialization_edit, specialization_delete = crud(
    Specialization, NAMED, NAMED_COLUMNS, ['name', 'code'], 'Specialization', 'Specializations', 'specialization')

staff_role_list, staff_role_create, staff_role_edit, staff_role_delete = crud(
    StaffRole, NAMED, NAMED_COLUMNS, ['name', 'code'], 'Staff Role', 'Staff Roles', 'staff_role')

room_type_list, room_type_create, room_type_edit, room_type_delete = crud(
    RoomType, NAMED, NAMED_COLUMNS, ['name', 'code'], 'Room Type', 'Room Types', 'room_type')

expense_category_list, expense_category_create, expense_category_edit, expense_category_delete = crud(
    ExpenseCategory, NAMED, NAMED_COLUMNS, ['name', 'code'], 'Expense Category', 'Expense Categories', 'expense_category')

room_list, room_create, room_edit, room_delete = crud(
    Room, ['room_number', 'department', 'room_type', 'floor', 'capacity', 'daily_charge', 'is_occupied', 'is_active'],
    [('Room', 'room_number'), ('Type', 'room_type'), ('Department', 'department'), ('Floor', 'floor'),
     ('Daily Charge', 'daily_charge'), ('Occupied', 'is_occupied'), ('Active', 'is_active')],
    ['room_number', 'floor', 'room_type__name'], 'Room', 'Rooms', 'room')

expense_list, expense_create, expense_edit, expense_delete = crud(
    Expense, ['title', 'department', 'category', 'amount', 'date', 'bill_number', 'description'],
    [('Date', 'date'), ('Title', 'title'), ('Category', 'category'), ('Department', 'department'),
     ('Bill No.', 'bill_number'), ('Amount', 'amount')],
    ['title', 'bill_number', 'category__name'], 'Expense', 'Expenses', 'expense')

doctor_list, doctor_create, doctor_edit, doctor_delete = crud(
    Doctor, None,
    [('ID', 'doctor_id'), ('Name', 'name'), ('Department', 'department'), ('Specialization', 'specialization'),
     ('Phone', 'phone'), ('Fee', 'consultation_fee'), ('Active', 'is_active')],
    ['doctor_id', 'user__first_name', 'user__last_name', 'phone'], 'Doctor', 'Doctors', 'doctor', form_class=DoctorForm)

staff_list, staff_create, staff_edit, staff_delete = crud(
    Staff, None,
    [('ID', 'staff_id'), ('Name', 'full_name'), ('Role', 'role'), ('Department', 'department'), ('Phone', 'phone'),
     ('Joined', 'joining_date'), ('Active', 'is_active')],
    ['staff_id', 'user__first_name', 'user__last_name', 'phone'], 'Staff Member', 'Staff', 'staff', form_class=StaffForm)


# --------------------------------------------------------------------------- reports

@user_passes_test(is_admin)
def report_dashboard(request):
    from docter.models import Consultation
    from reception.models import Token

    start, end = date_range(request)
    t = totals(start, end)
    doctors = Doctor.objects.select_related('user', 'department').annotate(
        token_count=Count('tokens', filter=Q(tokens__date__range=(start, end))),
        consult_count=Count('consultations', filter=Q(consultations__consultation_date__date__range=(start, end))),
        fee_total=Sum('tokens__fee', filter=Q(tokens__date__range=(start, end))),
    ).order_by('-token_count')
    rooms = Room.objects.filter(is_active=True).values('room_type__name').annotate(
        total=Count('id'), occupied=Count('id', filter=Q(is_occupied=True))).order_by('room_type__name')
    dept_tokens = Token.objects.filter(date__range=(start, end)).values('department__name').annotate(
        n=Count('id'), fees=Sum('fee')).order_by('-n')

    context = {
        'page_title': 'Hospital Reports', 'filter': 'range', 'start': start, 'end': end,
        'cards': [
            ('Total income', money(t['total_income']), 'fa-arrow-trend-up'),
            ('Total expenses', money(t['total_expense']), 'fa-arrow-trend-down'),
            ('Net', money(t['net']), 'fa-scale-balanced'),
            ('Consultations', Consultation.objects.filter(consultation_date__date__range=(start, end)).count(), 'fa-notes-medical'),
        ],
        'tables': [
            {'title': 'Income by source', 'headers': ['Source', 'Amount'], 'width': 'col-lg-6',
             'rows': [(k, money(v)) for k, v in t['income']] + [('Total', money(t['total_income']))]},
            {'title': 'Expenses by head', 'headers': ['Head', 'Amount'], 'width': 'col-lg-6',
             'rows': [(k, money(v)) for k, v in t['expense']] + [('Total', money(t['total_expense']))]},
            {'title': 'Doctor performance', 'headers': ['Doctor', 'Department', 'OP Tokens', 'Consultations', 'OP Fees'],
             'rows': [(d.name, d.department, d.token_count, d.consult_count, money(d.fee_total)) for d in doctors]},
            {'title': 'OP tokens by department', 'headers': ['Department', 'Tokens', 'Fees'], 'width': 'col-lg-6',
             'rows': [(r['department__name'], r['n'], money(r['fees'])) for r in dept_tokens]},
            {'title': 'Room occupancy (now)', 'headers': ['Room type', 'Rooms', 'Occupied', 'Free'], 'width': 'col-lg-6',
             'rows': [(r['room_type__name'], r['total'], r['occupied'], r['total'] - r['occupied']) for r in rooms]},
        ],
    }
    return render(request, 'core/report.html', context)


# --------------------------------------------------------------------------- profile

@login_required
def profile_view(request):
    user = request.user
    return render(request, 'admin_dashboard/profile.html', {
        'page_title': 'My Profile',
        'doctor': getattr(user, 'doctor', None),
        'staff': getattr(user, 'staff', None),
    })


@login_required
def profile_edit(request):
    form = ProfileForm(request.POST or None, instance=request.user)
    if request.method == 'POST' and form.is_valid():
        form.save()
        messages.success(request, 'Profile updated.')
        return redirect('admin_dashboard:profile')
    return render(request, 'core/form.html', {'form': form, 'page_title': 'Edit Profile',
                                              'back_url': reverse_lazy('admin_dashboard:profile')})


@login_required
def change_password(request):
    form = PasswordChangeForm(request.user, request.POST or None)
    style_form(form)
    if request.method == 'POST' and form.is_valid():
        user = form.save()
        update_session_auth_hash(request, user)
        messages.success(request, 'Password changed.')
        return redirect('admin_dashboard:profile')
    return render(request, 'core/form.html', {'form': form, 'page_title': 'Change Password',
                                              'submit_label': 'Change password',
                                              'back_url': reverse_lazy('admin_dashboard:profile')})


# --------------------------------------------------------------------------- JSON helpers used by forms

@login_required
def get_department_staff(request, dept_id):
    doctors = Doctor.objects.filter(department_id=dept_id, is_active=True).select_related('user')
    return JsonResponse({'doctors': [
        {'id': d.id, 'name': d.name, 'fee': str(d.consultation_fee)} for d in doctors
    ]})


@login_required
def check_room_availability(request):
    icu = request.GET.get('icu') == '1'
    return JsonResponse({'rooms': [
        {'id': r.id, 'number': r.room_number, 'type': str(r.room_type), 'charge': str(r.daily_charge)}
        for r in Room.available(icu=icu)
    ]})
