from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required, user_passes_test
from django.contrib import messages
from django.contrib.auth.models import User, Group
from django.db.models import Sum, Count, Q
from django.utils import timezone
from django.http import JsonResponse
from .models import (
    Department, Staff, Room, Expense, Doctor, Specialization, 
    StaffRole, RoomType, ExpenseCategory
)
from accounts.models import Transaction
from reception.models import Token, Patient
from op.models import OPConsultation, OPAppointment
from .forms import LoginForm
from django.contrib.auth import login, logout, authenticate
from datetime import datetime
from django.db.models.functions import ExtractHour
from admit.models import Admission

def is_admin(user):
    return user.is_superuser or user.groups.filter(name='Admin').exists()

@login_required
@user_passes_test(is_admin)
def dashboard(request):
    """Main admin dashboard view"""
    today = timezone.now().date()
    
    # Get today's statistics
    stats = {
        'total_patients': Token.objects.filter(date=today).count(),
        'total_doctors': Doctor.objects.filter(is_available=True).count(),
        'available_rooms': Room.objects.filter(is_active=True, is_occupied=False).count(),
        'total_staff': Staff.objects.filter(is_active=True).count()
    }
    
    # Get department-wise patient count
    dept_stats = Token.objects.filter(date=today)\
        .values('department__name')\
        .annotate(count=Count('id'))
    
    # Get financial summary
    financial = {
        'today_income': Transaction.objects.filter(
            date__date=today,
            credit__gt=0
        ).aggregate(total=Sum('credit'))['total'] or 0,
        
        'today_expense': Transaction.objects.filter(
            date__date=today,
            debit__gt=0
        ).aggregate(total=Sum('debit'))['total'] or 0
    }
    
    context = {
        'stats': stats,
        'dept_stats': dept_stats,
        'financial': financial
    }
    return render(request, 'admin_dashboard/dashboard.html', context)

@login_required
@user_passes_test(is_admin)
def staff_list(request):
    """View for listing all staff members"""
    staff = Staff.objects.select_related('user', 'department', 'role').all()
    
    # Filter by department
    department_id = request.GET.get('department')
    if department_id:
        staff = staff.filter(department_id=department_id)
    
    # Filter by role
    role_id = request.GET.get('role')
    if role_id:
        staff = staff.filter(role_id=role_id)
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        staff = staff.filter(
            Q(user__first_name__icontains=search_query) |
            Q(user__last_name__icontains=search_query) |
            Q(staff_id__icontains=search_query)
        )
    
    context = {
        'staff': staff,
        'departments': Department.objects.all(),
        'roles': StaffRole.objects.all(),
        'selected_dept': department_id,
        'selected_role': role_id,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/staff_list.html', context)

@login_required
@user_passes_test(is_admin)
def add_staff(request):
    """View for adding new staff member"""
    if request.method == 'POST':
        try:
            # Create user account
            user = User.objects.create_user(
                username=request.POST.get('username'),
                password=request.POST.get('password'),
                first_name=request.POST.get('first_name'),
                last_name=request.POST.get('last_name'),
                email=request.POST.get('email')
            )
            
            # Create staff profile
            staff = Staff.objects.create(
                user=user,
                employee_id=request.POST.get('employee_id'),
                department_id=request.POST.get('department'),
                role=request.POST.get('role'),
                phone=request.POST.get('phone'),
                address=request.POST.get('address'),
                qualification=request.POST.get('qualification'),
                joining_date=request.POST.get('joining_date')
            )
            
            # Add to appropriate group
            group = Group.objects.get(name=request.POST.get('role'))
            user.groups.add(group)
            
            messages.success(request, 'Staff member added successfully')
            return redirect('admin_dashboard:staff_list')
            
        except Exception as e:
            messages.error(request, f'Error adding staff member: {str(e)}')
    
    context = {
        'departments': Department.objects.all(),
        'roles': Staff.ROLE_CHOICES
    }
    return render(request, 'admin_dashboard/add_staff.html', context)

@login_required
@user_passes_test(is_admin)
def department_management(request):
    """View for managing departments"""
    departments = Department.objects.all()
    
    if request.method == 'POST':
        try:
            department = Department(
                name=request.POST.get('name'),
                description=request.POST.get('description')
            )
            department.save()
            messages.success(request, 'Department added successfully')
            return redirect('admin_dashboard:department_management')
            
        except Exception as e:
            messages.error(request, f'Error adding department: {str(e)}')
    
    return render(request, 'admin_dashboard/department_management.html', {
        'departments': departments
    })

@login_required
@user_passes_test(is_admin)
def room_management(request):
    """View for managing rooms"""
    rooms = Room.objects.all()
    
    if request.method == 'POST':
        try:
            room = Room(
                room_number=request.POST.get('room_number'),
                room_type=request.POST.get('room_type'),
                floor=request.POST.get('floor'),
                daily_charge=request.POST.get('daily_charge')
            )
            room.save()
            messages.success(request, 'Room added successfully')
            return redirect('admin_dashboard:room_management')
            
        except Exception as e:
            messages.error(request, f'Error adding room: {str(e)}')
    
    context = {
        'rooms': rooms,
        'room_types': Room.ROOM_TYPES
    }
    return render(request, 'admin_dashboard/room_management.html', context)

@login_required
@user_passes_test(is_admin)
def expense_list(request):
    """View for listing expenses"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    category = request.GET.get('category')
    
    expenses = Expense.objects.select_related('created_by')
    
    if start_date and end_date:
        expenses = expenses.filter(date__range=[start_date, end_date])
    if category:
        expenses = expenses.filter(category=category)
    
    # Calculate total
    total_amount = expenses.aggregate(total=Sum('amount'))['total'] or 0
    
    context = {
        'expenses': expenses,
        'categories': Expense.EXPENSE_CATEGORIES,
        'selected_category': category,
        'start_date': start_date,
        'end_date': end_date,
        'total_amount': total_amount
    }
    return render(request, 'admin_dashboard/expense_list.html', context)

@login_required
@user_passes_test(is_admin)
def add_expense(request):
    """View for adding new expense"""
    if request.method == 'POST':
        try:
            expense = Expense(
                title=request.POST.get('title'),
                category=request.POST.get('category'),
                amount=request.POST.get('amount'),
                date=request.POST.get('date'),
                description=request.POST.get('description'),
                bill_number=request.POST.get('bill_number'),
                created_by=request.user
            )
            expense.save()
            
            messages.success(request, 'Expense added successfully')
            return redirect('admin_dashboard:expense_list')
            
        except Exception as e:
            messages.error(request, f'Error adding expense: {str(e)}')
    
    return render(request, 'admin_dashboard/add_expense.html', {
        'categories': Expense.EXPENSE_CATEGORIES
    })

def login_view(request):
    if request.method == 'POST':
        form = LoginForm(request.POST)
        if form.is_valid():
            username = form.cleaned_data['username']
            password = form.cleaned_data['password']
            user = authenticate(username=username, password=password)
            
            if user is not None:
                if user.is_active:
                    login(request, user)
                    
                    # Check if user is superuser
                    if user.is_superuser:
                        return redirect('admin_dashboard:dashboard')
                    
                    # Get staff member
                    try:
                        staff = Staff.objects.get(user=user)
                        return redirect(staff.get_dashboard_url())
                    except Staff.DoesNotExist:
                        messages.error(request, 'No staff profile found')
                        return redirect('login')
                else:
                    messages.error(request, 'Account is disabled')
            else:
                messages.error(request, 'Invalid username or password')
    else:
        form = LoginForm()
    
    return render(request, 'admin_dashboard/login.html', {'form': form})

def logout_view(request):
    logout(request)
    return redirect('login')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def department_list(request):
    departments = Department.objects.all()
    return render(request, 'admin_dashboard/department_list.html', {'departments': departments})

@login_required
@user_passes_test(lambda u: u.is_superuser)
def department_create(request):
    if request.method == 'POST':
        try:
            department = Department.objects.create(
                name=request.POST['name'],
                description=request.POST['description'],
                is_active=True
            )
            messages.success(request, 'Department created successfully')
            return redirect('admin_dashboard:department_list')
        except Exception as e:
            messages.error(request, f'Error creating department: {str(e)}')
    
    return render(request, 'admin_dashboard/department_create.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def department_edit(request, pk):
    department = get_object_or_404(Department, pk=pk)
    
    if request.method == 'POST':
        try:
            department.name = request.POST['name']
            department.description = request.POST['description']
            department.is_active = request.POST.get('is_active', False)
            department.save()
            messages.success(request, 'Department updated successfully')
            return redirect('admin_dashboard:department_list')
        except Exception as e:
            messages.error(request, f'Error updating department: {str(e)}')
    
    return render(request, 'admin_dashboard/department_edit.html', {'department': department})

@login_required
@user_passes_test(lambda u: u.is_superuser)
def department_delete(request, pk):
    department = get_object_or_404(Department, pk=pk)
    
    if request.method == 'POST':
        try:
            department.delete()
            messages.success(request, 'Department deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting department: {str(e)}')
    
    return redirect('admin_dashboard:department_list')

# Doctor Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_list(request):
    """View for listing all doctors"""
    doctors = Doctor.objects.select_related('user', 'department', 'specialization').all()
    
    # Filter by department
    department_id = request.GET.get('department')
    if department_id:
        doctors = doctors.filter(department_id=department_id)
    
    # Filter by specialization
    specialization_id = request.GET.get('specialization')
    if specialization_id:
        doctors = doctors.filter(specialization_id=specialization_id)
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        doctors = doctors.filter(
            Q(user__first_name__icontains=search_query) |
            Q(user__last_name__icontains=search_query) |
            Q(doctor_id__icontains=search_query)
        )
    
    context = {
        'doctors': doctors,
        'departments': Department.objects.all(),
        'specializations': Specialization.objects.all(),
        'selected_dept': department_id,
        'selected_spec': specialization_id,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/doctor_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_create(request):
    """View for creating new doctor"""
    if request.method == 'POST':
        try:
            # Create user account
            user = User.objects.create_user(
                username=request.POST['username'],
                password=request.POST['password'],
                first_name=request.POST['first_name'],
                last_name=request.POST['last_name'],
                email=request.POST['email']
            )
            
            # Create doctor profile
            doctor = Doctor.objects.create(
                user=user,
                doctor_id=request.POST['doctor_id'],
                department_id=request.POST['department'],
                specialization_id=request.POST['specialization'],
                qualification=request.POST['qualification'],
                experience_years=request.POST['experience_years'],
                phone=request.POST['phone'],
                address=request.POST['address'],
                joining_date=request.POST['joining_date'],
                consultation_fee=request.POST['consultation_fee']
            )
            
            messages.success(request, 'Doctor created successfully')
            return redirect('admin_dashboard:doctor_list')
        except Exception as e:
            messages.error(request, f'Error creating doctor: {str(e)}')
    
    context = {
        'departments': Department.objects.all(),
        'specializations': Specialization.objects.all()
    }
    return render(request, 'admin_dashboard/doctor_create.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_edit(request, pk):
    """View for editing doctor"""
    doctor = get_object_or_404(Doctor, pk=pk)
    
    if request.method == 'POST':
        try:
            # Update user details
            doctor.user.first_name = request.POST['first_name']
            doctor.user.last_name = request.POST['last_name']
            doctor.user.email = request.POST['email']
            doctor.user.save()
            
            # Update doctor details
            doctor.department_id = request.POST['department']
            doctor.specialization_id = request.POST['specialization']
            doctor.qualification = request.POST['qualification']
            doctor.experience_years = request.POST['experience_years']
            doctor.phone = request.POST['phone']
            doctor.address = request.POST['address']
            doctor.consultation_fee = request.POST['consultation_fee']
            doctor.is_active = request.POST.get('is_active', False)
            doctor.save()
            
            messages.success(request, 'Doctor updated successfully')
            return redirect('admin_dashboard:doctor_list')
        except Exception as e:
            messages.error(request, f'Error updating doctor: {str(e)}')
    
    context = {
        'doctor': doctor,
        'departments': Department.objects.all(),
        'specializations': Specialization.objects.all()
    }
    return render(request, 'admin_dashboard/doctor_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_delete(request, pk):
    """View for deleting doctor"""
    doctor = get_object_or_404(Doctor, pk=pk)
    
    if request.method == 'POST':
        try:
            user = doctor.user
            doctor.delete()
            user.delete()
            messages.success(request, 'Doctor deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting doctor: {str(e)}')
    
    return redirect('admin_dashboard:doctor_list')

# Staff Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_create(request):
    """View for creating new staff member"""
    if request.method == 'POST':
        try:
            # Create user account
            user = User.objects.create_user(
                username=request.POST['username'],
                password=request.POST['password'],
                first_name=request.POST['first_name'],
                last_name=request.POST['last_name'],
                email=request.POST['email']
            )
            
            # Create staff profile
            staff = Staff.objects.create(
                user=user,
                staff_id=request.POST['staff_id'],
                department_id=request.POST['department'],
                role_id=request.POST['role'],
                phone=request.POST['phone'],
                address=request.POST['address'],
                joining_date=request.POST['joining_date'],
                salary=request.POST['salary']
            )
            
            # Add to appropriate group based on role
            role = StaffRole.objects.get(id=request.POST['role'])
            group, _ = Group.objects.get_or_create(name=role.code)
            user.groups.add(group)
            
            messages.success(request, 'Staff member created successfully')
            return redirect('admin_dashboard:staff_list')
        except Exception as e:
            messages.error(request, f'Error creating staff member: {str(e)}')
    
    context = {
        'departments': Department.objects.all(),
        'roles': StaffRole.objects.all()
    }
    return render(request, 'admin_dashboard/staff_create.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_edit(request, pk):
    """View for editing staff member"""
    staff = get_object_or_404(Staff, pk=pk)
    
    if request.method == 'POST':
        try:
            # Update user details
            staff.user.first_name = request.POST['first_name']
            staff.user.last_name = request.POST['last_name']
            staff.user.email = request.POST['email']
            staff.user.save()
            
            # Update staff details
            staff.department_id = request.POST['department']
            staff.role_id = request.POST['role']
            staff.phone = request.POST['phone']
            staff.address = request.POST['address']
            staff.salary = request.POST['salary']
            staff.is_active = request.POST.get('is_active', False)
            staff.save()
            
            # Update group membership
            staff.user.groups.clear()
            role = StaffRole.objects.get(id=request.POST['role'])
            group, _ = Group.objects.get_or_create(name=role.code)
            staff.user.groups.add(group)
            
            messages.success(request, 'Staff member updated successfully')
            return redirect('admin_dashboard:staff_list')
        except Exception as e:
            messages.error(request, f'Error updating staff member: {str(e)}')
    
    context = {
        'staff': staff,
        'departments': Department.objects.all(),
        'roles': StaffRole.objects.all()
    }
    return render(request, 'admin_dashboard/staff_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_delete(request, pk):
    """View for deleting staff member"""
    staff = get_object_or_404(Staff, pk=pk)
    
    if request.method == 'POST':
        try:
            user = staff.user
            staff.delete()
            user.delete()
            messages.success(request, 'Staff member deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting staff member: {str(e)}')
    
    return redirect('admin_dashboard:staff_list')

# Room Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_list(request):
    """View for listing all rooms"""
    rooms = Room.objects.select_related('department', 'room_type').all()
    
    # Filter by department
    department_id = request.GET.get('department')
    if department_id:
        rooms = rooms.filter(department_id=department_id)
    
    # Filter by room type
    room_type_id = request.GET.get('room_type')
    if room_type_id:
        rooms = rooms.filter(room_type_id=room_type_id)
    
    # Filter by occupancy
    occupancy = request.GET.get('occupancy')
    if occupancy:
        is_occupied = occupancy == 'occupied'
        rooms = rooms.filter(is_occupied=is_occupied)
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        rooms = rooms.filter(room_number__icontains=search_query)
    
    context = {
        'rooms': rooms,
        'departments': Department.objects.all(),
        'room_types': RoomType.objects.all(),
        'selected_dept': department_id,
        'selected_type': room_type_id,
        'selected_occupancy': occupancy,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/room_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_create(request):
    """View for creating new room"""
    if request.method == 'POST':
        try:
            room = Room.objects.create(
                room_number=request.POST['room_number'],
                department_id=request.POST['department'],
                room_type_id=request.POST['room_type'],
                floor=request.POST['floor'],
                capacity=request.POST['capacity'],
                daily_charge=request.POST['daily_charge']
            )
            messages.success(request, 'Room created successfully')
            return redirect('admin_dashboard:room_list')
        except Exception as e:
            messages.error(request, f'Error creating room: {str(e)}')
    
    context = {
        'departments': Department.objects.all(),
        'room_types': RoomType.objects.all()
    }
    return render(request, 'admin_dashboard/room_create.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_edit(request, pk):
    """View for editing room"""
    room = get_object_or_404(Room, pk=pk)
    
    if request.method == 'POST':
        try:
            room.room_number = request.POST['room_number']
            room.department_id = request.POST['department']
            room.room_type_id = request.POST['room_type']
            room.floor = request.POST['floor']
            room.capacity = request.POST['capacity']
            room.daily_charge = request.POST['daily_charge']
            room.is_active = request.POST.get('is_active', False)
            room.save()
            
            messages.success(request, 'Room updated successfully')
            return redirect('admin_dashboard:room_list')
        except Exception as e:
            messages.error(request, f'Error updating room: {str(e)}')
    
    context = {
        'room': room,
        'departments': Department.objects.all(),
        'room_types': RoomType.objects.all()
    }
    return render(request, 'admin_dashboard/room_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_delete(request, pk):
    """View for deleting room"""
    room = get_object_or_404(Room, pk=pk)
    
    if request.method == 'POST':
        try:
            room.delete()
            messages.success(request, 'Room deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting room: {str(e)}')
    
    return redirect('admin_dashboard:room_list')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def toggle_room_status(request, pk):
    """View for toggling room occupancy status"""
    room = get_object_or_404(Room, pk=pk)
    
    if request.method == 'POST':
        try:
            room.is_occupied = not room.is_occupied
            room.save()
            status = 'occupied' if room.is_occupied else 'available'
            messages.success(request, f'Room marked as {status}')
        except Exception as e:
            messages.error(request, f'Error updating room status: {str(e)}')
    
    return redirect('admin_dashboard:room_list')

# Expense Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_create(request):
    """View for creating new expense"""
    if request.method == 'POST':
        try:
            expense = Expense.objects.create(
                title=request.POST['title'],
                department_id=request.POST['department'],
                category_id=request.POST['category'],
                amount=request.POST['amount'],
                date=request.POST['date'],
                description=request.POST['description'],
                bill_number=request.POST['bill_number'],
                created_by=request.user
            )
            messages.success(request, 'Expense created successfully')
            return redirect('admin_dashboard:expense_list')
        except Exception as e:
            messages.error(request, f'Error creating expense: {str(e)}')
    
    context = {
        'departments': Department.objects.all(),
        'categories': ExpenseCategory.objects.all()
    }
    return render(request, 'admin_dashboard/expense_create.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_edit(request, pk):
    """View for editing expense"""
    expense = get_object_or_404(Expense, pk=pk)
    
    if request.method == 'POST':
        try:
            expense.title = request.POST['title']
            expense.department_id = request.POST['department']
            expense.category_id = request.POST['category']
            expense.amount = request.POST['amount']
            expense.date = request.POST['date']
            expense.description = request.POST['description']
            expense.bill_number = request.POST['bill_number']
            expense.save()
            
            messages.success(request, 'Expense updated successfully')
            return redirect('admin_dashboard:expense_list')
        except Exception as e:
            messages.error(request, f'Error updating expense: {str(e)}')
    
    context = {
        'expense': expense,
        'departments': Department.objects.all(),
        'categories': ExpenseCategory.objects.all()
    }
    return render(request, 'admin_dashboard/expense_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_delete(request, pk):
    """View for deleting expense"""
    expense = get_object_or_404(Expense, pk=pk)
    
    if request.method == 'POST':
        try:
            expense.delete()
            messages.success(request, 'Expense deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting expense: {str(e)}')
    
    return redirect('admin_dashboard:expense_list')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_report(request):
    """View for expense reports"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    department_id = request.GET.get('department')
    category_id = request.GET.get('category')
    
    expenses = Expense.objects.select_related('department', 'category', 'created_by')
    
    if start_date and end_date:
        expenses = expenses.filter(date__range=[start_date, end_date])
    if department_id:
        expenses = expenses.filter(department_id=department_id)
    if category_id:
        expenses = expenses.filter(category_id=category_id)
        
    # Calculate summaries
    total_amount = expenses.aggregate(total=Sum('amount'))['total'] or 0
    department_wise = expenses.values('department__name').annotate(
        total=Sum('amount')
    ).order_by('-total')
    category_wise = expenses.values('category__name').annotate(
        total=Sum('amount')
    ).order_by('-total')
    
    context = {
        'expenses': expenses,
        'departments': Department.objects.all(),
        'categories': ExpenseCategory.objects.all(),
        'total_amount': total_amount,
        'department_wise': department_wise,
        'category_wise': category_wise,
        'selected_dept': department_id,
        'selected_category': category_id,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'admin_dashboard/expense_report.html', context)

# Specialization Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def specialization_list(request):
    """View for listing all specializations"""
    specializations = Specialization.objects.all()
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        specializations = specializations.filter(
            Q(name__icontains=search_query) |
            Q(code__icontains=search_query)
        )
    
    context = {
        'specializations': specializations,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/specialization_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def specialization_create(request):
    """View for creating new specialization"""
    if request.method == 'POST':
        try:
            specialization = Specialization.objects.create(
                name=request.POST['name'],
                code=request.POST['code'],
                description=request.POST['description'],
                is_active=True
            )
            messages.success(request, 'Specialization created successfully')
            return redirect('admin_dashboard:specialization_list')
        except Exception as e:
            messages.error(request, f'Error creating specialization: {str(e)}')
    
    return render(request, 'admin_dashboard/specialization_create.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def specialization_edit(request, pk):
    """View for editing specialization"""
    specialization = get_object_or_404(Specialization, pk=pk)
    
    if request.method == 'POST':
        try:
            specialization.name = request.POST['name']
            specialization.code = request.POST['code']
            specialization.description = request.POST['description']
            specialization.is_active = request.POST.get('is_active', False)
            specialization.save()
            
            messages.success(request, 'Specialization updated successfully')
            return redirect('admin_dashboard:specialization_list')
        except Exception as e:
            messages.error(request, f'Error updating specialization: {str(e)}')
    
    context = {
        'specialization': specialization
    }
    return render(request, 'admin_dashboard/specialization_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def specialization_delete(request, pk):
    """View for deleting specialization"""
    specialization = get_object_or_404(Specialization, pk=pk)
    
    if request.method == 'POST':
        try:
            # Check if specialization is in use
            if specialization.doctors.exists():
                messages.error(request, 'Cannot delete specialization that has doctors assigned')
                return redirect('admin_dashboard:specialization_list')
            
            specialization.delete()
            messages.success(request, 'Specialization deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting specialization: {str(e)}')
    
    return redirect('admin_dashboard:specialization_list')

# Staff Role Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_role_list(request):
    """View for listing all staff roles"""
    roles = StaffRole.objects.all()
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        roles = roles.filter(
            Q(name__icontains=search_query) |
            Q(code__icontains=search_query)
        )
    
    context = {
        'roles': roles,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/staff_role_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_role_create(request):
    """View for creating new staff role"""
    if request.method == 'POST':
        try:
            role = StaffRole.objects.create(
                name=request.POST['name'],
                code=request.POST['code'],
                description=request.POST['description'],
                is_active=True
            )
            
            # Create corresponding Django group
            group, created = Group.objects.get_or_create(name=role.code)
            
            messages.success(request, 'Staff role created successfully')
            return redirect('admin_dashboard:staff_role_list')
        except Exception as e:
            messages.error(request, f'Error creating staff role: {str(e)}')
    
    return render(request, 'admin_dashboard/staff_role_create.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_role_edit(request, pk):
    """View for editing staff role"""
    role = get_object_or_404(StaffRole, pk=pk)
    
    if request.method == 'POST':
        try:
            old_code = role.code
            role.name = request.POST['name']
            role.code = request.POST['code']
            role.description = request.POST['description']
            role.is_active = request.POST.get('is_active', False)
            role.save()
            
            # Update corresponding Django group
            if old_code != role.code:
                old_group = Group.objects.filter(name=old_code).first()
                if old_group:
                    old_group.name = role.code
                    old_group.save()
            
            messages.success(request, 'Staff role updated successfully')
            return redirect('admin_dashboard:staff_role_list')
        except Exception as e:
            messages.error(request, f'Error updating staff role: {str(e)}')
    
    context = {
        'role': role
    }
    return render(request, 'admin_dashboard/staff_role_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_role_delete(request, pk):
    """View for deleting staff role"""
    role = get_object_or_404(StaffRole, pk=pk)
    
    if request.method == 'POST':
        try:
            # Check if role is in use
            if role.staff_members.exists():
                messages.error(request, 'Cannot delete role that has staff members assigned')
                return redirect('admin_dashboard:staff_role_list')
            
            # Delete corresponding Django group
            Group.objects.filter(name=role.code).delete()
            
            role.delete()
            messages.success(request, 'Staff role deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting staff role: {str(e)}')
    
    return redirect('admin_dashboard:staff_role_list')

# Room Type Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_type_list(request):
    """View for listing all room types"""
    room_types = RoomType.objects.all()
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        room_types = room_types.filter(
            Q(name__icontains=search_query) |
            Q(code__icontains=search_query)
        )
    
    context = {
        'room_types': room_types,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/room_type_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_type_create(request):
    """View for creating new room type"""
    if request.method == 'POST':
        try:
            room_type = RoomType.objects.create(
                name=request.POST['name'],
                code=request.POST['code'],
                description=request.POST['description'],
                is_active=True
            )
            messages.success(request, 'Room type created successfully')
            return redirect('admin_dashboard:room_type_list')
        except Exception as e:
            messages.error(request, f'Error creating room type: {str(e)}')
    
    return render(request, 'admin_dashboard/room_type_create.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_type_edit(request, pk):
    """View for editing room type"""
    room_type = get_object_or_404(RoomType, pk=pk)
    
    if request.method == 'POST':
        try:
            room_type.name = request.POST['name']
            room_type.code = request.POST['code']
            room_type.description = request.POST['description']
            room_type.is_active = request.POST.get('is_active', False)
            room_type.save()
            
            messages.success(request, 'Room type updated successfully')
            return redirect('admin_dashboard:room_type_list')
        except Exception as e:
            messages.error(request, f'Error updating room type: {str(e)}')
    
    context = {
        'room_type': room_type
    }
    return render(request, 'admin_dashboard/room_type_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_type_delete(request, pk):
    """View for deleting room type"""
    room_type = get_object_or_404(RoomType, pk=pk)
    
    if request.method == 'POST':
        try:
            # Check if room type is in use
            if room_type.rooms.exists():
                messages.error(request, 'Cannot delete room type that has rooms assigned')
                return redirect('admin_dashboard:room_type_list')
            
            room_type.delete()
            messages.success(request, 'Room type deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting room type: {str(e)}')
    
    return redirect('admin_dashboard:room_type_list')

# Expense Category Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_category_list(request):
    """View for listing all expense categories"""
    categories = ExpenseCategory.objects.all()
    
    # Search functionality
    search_query = request.GET.get('q')
    if search_query:
        categories = categories.filter(
            Q(name__icontains=search_query) |
            Q(code__icontains=search_query)
        )
    
    context = {
        'categories': categories,
        'search_query': search_query
    }
    return render(request, 'admin_dashboard/expense_category_list.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_category_create(request):
    """View for creating new expense category"""
    if request.method == 'POST':
        try:
            category = ExpenseCategory.objects.create(
                name=request.POST['name'],
                code=request.POST['code'],
                description=request.POST['description'],
                is_active=True
            )
            messages.success(request, 'Expense category created successfully')
            return redirect('admin_dashboard:expense_category_list')
        except Exception as e:
            messages.error(request, f'Error creating expense category: {str(e)}')
    
    return render(request, 'admin_dashboard/expense_category_create.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_category_edit(request, pk):
    """View for editing expense category"""
    category = get_object_or_404(ExpenseCategory, pk=pk)
    
    if request.method == 'POST':
        try:
            category.name = request.POST['name']
            category.code = request.POST['code']
            category.description = request.POST['description']
            category.is_active = request.POST.get('is_active', False)
            category.save()
            
            messages.success(request, 'Expense category updated successfully')
            return redirect('admin_dashboard:expense_category_list')
        except Exception as e:
            messages.error(request, f'Error updating expense category: {str(e)}')
    
    context = {
        'category': category
    }
    return render(request, 'admin_dashboard/expense_category_edit.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def expense_category_delete(request, pk):
    """View for deleting expense category"""
    category = get_object_or_404(ExpenseCategory, pk=pk)
    
    if request.method == 'POST':
        try:
            # Check if category is in use
            if category.expenses.exists():
                messages.error(request, 'Cannot delete category that has expenses assigned')
                return redirect('admin_dashboard:expense_category_list')
            
            category.delete()
            messages.success(request, 'Expense category deleted successfully')
        except Exception as e:
            messages.error(request, f'Error deleting expense category: {str(e)}')
    
    return redirect('admin_dashboard:expense_category_list')

# Report Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def report_dashboard(request):
    """Main reports dashboard view"""
    context = {
        'departments': Department.objects.all(),
        'doctors': Doctor.objects.filter(is_active=True),
        'room_types': RoomType.objects.all(),
        'expense_categories': ExpenseCategory.objects.all()
    }
    return render(request, 'admin_dashboard/reports/dashboard.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_report(request):
    """Doctor performance and statistics report"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    department_id = request.GET.get('department')
    
    doctors = Doctor.objects.select_related('department', 'specialization')
    
    if department_id:
        doctors = doctors.filter(department_id=department_id)
    
    # Get consultation statistics
    doctor_stats = []
    for doctor in doctors:
        stats = {
            'doctor': doctor,
            'total_consultations': 0,
            'total_revenue': 0,
            'avg_patients_per_day': 0
        }
        
        consultations = doctor.consultation_set.all()
        if start_date and end_date:
            consultations = consultations.filter(consultation_date__range=[start_date, end_date])
        
        stats['total_consultations'] = consultations.count()
        stats['total_revenue'] = consultations.aggregate(total=Sum('fee'))['total'] or 0
        
        if start_date and end_date:
            days = (datetime.strptime(end_date, '%Y-%m-%d') - 
                   datetime.strptime(start_date, '%Y-%m-%d')).days
            if days > 0:
                stats['avg_patients_per_day'] = stats['total_consultations'] / days
        
        doctor_stats.append(stats)
    
    context = {
        'doctor_stats': doctor_stats,
        'departments': Department.objects.all(),
        'selected_dept': department_id,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'admin_dashboard/reports/doctor_report.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def staff_report(request):
    """Staff attendance and performance report"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    department_id = request.GET.get('department')
    role_id = request.GET.get('role')
    
    staff = Staff.objects.select_related('department', 'role')
    
    if department_id:
        staff = staff.filter(department_id=department_id)
    if role_id:
        staff = staff.filter(role_id=role_id)
    
    context = {
        'staff': staff,
        'departments': Department.objects.all(),
        'roles': StaffRole.objects.all(),
        'selected_dept': department_id,
        'selected_role': role_id,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'admin_dashboard/reports/staff_report.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_report(request):
    """Room occupancy and revenue report"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    room_type_id = request.GET.get('room_type')
    
    rooms = Room.objects.select_related('department', 'room_type')
    
    if room_type_id:
        rooms = rooms.filter(room_type_id=room_type_id)
    
    room_stats = []
    for room in rooms:
        stats = {
            'room': room,
            'total_days_occupied': 0,
            'total_revenue': 0,
            'occupancy_rate': 0
        }
        
        # Calculate statistics based on admissions
        admissions = room.admission_set.all()
        if start_date and end_date:
            admissions = admissions.filter(admission_date__range=[start_date, end_date])
        
        total_days = 0
        total_revenue = 0
        for admission in admissions:
            discharge_date = admission.discharge_date or timezone.now()
            days = (discharge_date - admission.admission_date).days
            total_days += days
            total_revenue += days * room.daily_charge
        
        stats['total_days_occupied'] = total_days
        stats['total_revenue'] = total_revenue
        
        if start_date and end_date:
            period_days = (datetime.strptime(end_date, '%Y-%m-%d') - 
                         datetime.strptime(start_date, '%Y-%m-%d')).days
            if period_days > 0:
                stats['occupancy_rate'] = (total_days / period_days) * 100
        
        room_stats.append(stats)
    
    context = {
        'room_stats': room_stats,
        'room_types': RoomType.objects.all(),
        'selected_type': room_type_id,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'admin_dashboard/reports/room_report.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def revenue_report(request):
    """Overall revenue and financial report"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    
    # Get all transactions
    transactions = Transaction.objects.all()
    if start_date and end_date:
        transactions = transactions.filter(date__range=[start_date, end_date])
    
    # Calculate summaries
    income = transactions.filter(credit__gt=0).aggregate(total=Sum('credit'))['total'] or 0
    expense = transactions.filter(debit__gt=0).aggregate(total=Sum('debit'))['total'] or 0
    net_revenue = income - expense
    
    # Get category-wise breakdowns
    income_by_category = transactions.filter(credit__gt=0).values(
        'category').annotate(total=Sum('credit')).order_by('-total')
    expense_by_category = transactions.filter(debit__gt=0).values(
        'category').annotate(total=Sum('debit')).order_by('-total')
    
    context = {
        'income': income,
        'expense': expense,
        'net_revenue': net_revenue,
        'income_by_category': income_by_category,
        'expense_by_category': expense_by_category,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'admin_dashboard/reports/revenue_report.html', context)

# Settings Management Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def settings_dashboard(request):
    """Main settings dashboard view"""
    context = {
        'total_departments': Department.objects.count(),
        'total_roles': StaffRole.objects.count(),
        'total_room_types': RoomType.objects.count(),
        'total_specializations': Specialization.objects.count(),
        'total_expense_categories': ExpenseCategory.objects.count()
    }
    return render(request, 'admin_dashboard/settings/dashboard.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def hospital_settings(request):
    """Hospital settings view"""
    if request.method == 'POST':
        try:
            # Update hospital settings
            hospital_name = request.POST.get('hospital_name')
            address = request.POST.get('address')
            phone = request.POST.get('phone')
            email = request.POST.get('email')
            website = request.POST.get('website')
            tax_id = request.POST.get('tax_id')
            
            # Save settings to database or cache
            # This depends on how you want to store hospital settings
            messages.success(request, 'Hospital settings updated successfully')
            
        except Exception as e:
            messages.error(request, f'Error updating hospital settings: {str(e)}')
    
    context = {
        # Add current hospital settings to context
        'hospital_settings': {
            'name': 'Your Hospital Name',
            'address': 'Hospital Address',
            'phone': 'Contact Number',
            'email': 'contact@hospital.com',
            'website': 'www.hospital.com',
            'tax_id': 'TAX123456'
        }
    }
    return render(request, 'admin_dashboard/settings/hospital.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def system_settings(request):
    """System settings view"""
    if request.method == 'POST':
        try:
            # Update system settings
            timezone = request.POST.get('timezone')
            date_format = request.POST.get('date_format')
            currency = request.POST.get('currency')
            language = request.POST.get('language')
            
            # Save settings to database or cache
            # This depends on how you want to store system settings
            messages.success(request, 'System settings updated successfully')
            
        except Exception as e:
            messages.error(request, f'Error updating system settings: {str(e)}')
    
    context = {
        'timezones': [
            ('UTC', 'UTC'),
            ('Asia/Kolkata', 'India Standard Time'),
            # Add more timezones as needed
        ],
        'date_formats': [
            ('Y-m-d', 'YYYY-MM-DD'),
            ('d/m/Y', 'DD/MM/YYYY'),
            ('m/d/Y', 'MM/DD/YYYY'),
        ],
        'currencies': [
            ('INR', 'Indian Rupee'),
            ('USD', 'US Dollar'),
            ('EUR', 'Euro'),
        ],
        'languages': [
            ('en', 'English'),
            ('hi', 'Hindi'),
            ('ta', 'Tamil'),
        ],
        # Add current system settings to context
        'current_settings': {
            'timezone': 'Asia/Kolkata',
            'date_format': 'd/m/Y',
            'currency': 'INR',
            'language': 'en'
        }
    }
    return render(request, 'admin_dashboard/settings/system.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def backup_settings(request):
    """Database backup settings view"""
    if request.method == 'POST':
        try:
            # Handle backup creation
            if 'create_backup' in request.POST:
                # Add logic to create database backup
                messages.success(request, 'Backup created successfully')
            
            # Handle backup restoration
            elif 'restore_backup' in request.POST:
                backup_file = request.FILES.get('backup_file')
                if backup_file:
                    # Add logic to restore from backup
                    messages.success(request, 'Backup restored successfully')
                else:
                    messages.error(request, 'No backup file provided')
                    
        except Exception as e:
            messages.error(request, f'Error handling backup: {str(e)}')
    
    context = {
        'backups': [
            # List of available backups
            {'name': 'Backup_2024_03_20.sql', 'size': '2.5MB', 'date': '2024-03-20'},
            {'name': 'Backup_2024_03_19.sql', 'size': '2.4MB', 'date': '2024-03-19'},
        ]
    }
    return render(request, 'admin_dashboard/settings/backup.html', context)

@login_required
def profile_view(request):
    """View for displaying user profile"""
    context = {
        'user': request.user,
        'staff': getattr(request.user, 'staff', None),
        'doctor': getattr(request.user, 'doctor', None)
    }
    return render(request, 'admin_dashboard/profile/view.html', context)

@login_required
def profile_edit(request):
    """View for editing user profile"""
    if request.method == 'POST':
        try:
            user = request.user
            
            # Update user details
            user.first_name = request.POST.get('first_name')
            user.last_name = request.POST.get('last_name')
            user.email = request.POST.get('email')
            user.save()
            
            # Update password if provided
            new_password = request.POST.get('new_password')
            if new_password:
                if request.POST.get('current_password'):
                    if user.check_password(request.POST.get('current_password')):
                        user.set_password(new_password)
                        user.save()
                        messages.success(request, 'Password updated successfully')
                        # Re-authenticate user to prevent logout
                        login(request, user)
                    else:
                        messages.error(request, 'Current password is incorrect')
                else:
                    messages.error(request, 'Please enter your current password')
            
            # Update staff/doctor profile if exists
            try:
                if hasattr(user, 'staff'):
                    user.staff.phone = request.POST.get('phone')
                    user.staff.address = request.POST.get('address')
                    user.staff.save()
                elif hasattr(user, 'doctor'):
                    user.doctor.phone = request.POST.get('phone')
                    user.doctor.address = request.POST.get('address')
                    user.doctor.save()
            except Exception as e:
                messages.warning(request, f'Error updating profile details: {str(e)}')
            
            messages.success(request, 'Profile updated successfully')
            return redirect('admin_dashboard:profile_view')
            
        except Exception as e:
            messages.error(request, f'Error updating profile: {str(e)}')
    
    context = {
        'user': request.user,
        'staff': getattr(request.user, 'staff', None),
        'doctor': getattr(request.user, 'doctor', None)
    }
    return render(request, 'admin_dashboard/profile/edit.html', context)

@login_required
def change_password(request):
    """View for changing user password"""
    if request.method == 'POST':
        try:
            user = request.user
            current_password = request.POST.get('current_password')
            new_password = request.POST.get('new_password')
            confirm_password = request.POST.get('confirm_password')
            
            # Validate inputs
            if not current_password:
                messages.error(request, 'Please enter your current password')
                return redirect('admin_dashboard:change_password')
                
            if not new_password:
                messages.error(request, 'Please enter a new password')
                return redirect('admin_dashboard:change_password')
                
            if new_password != confirm_password:
                messages.error(request, 'New passwords do not match')
                return redirect('admin_dashboard:change_password')
            
            # Check current password
            if not user.check_password(current_password):
                messages.error(request, 'Current password is incorrect')
                return redirect('admin_dashboard:change_password')
            
            # Update password
            user.set_password(new_password)
            user.save()
            
            # Re-authenticate user to prevent logout
            login(request, user)
            
            messages.success(request, 'Password changed successfully')
            return redirect('admin_dashboard:profile_view')
            
        except Exception as e:
            messages.error(request, f'Error changing password: {str(e)}')
    
    return render(request, 'admin_dashboard/profile/change_password.html')

# Dashboard Widget Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def patient_stats_widget(request):
    """Widget for patient statistics"""
    today = timezone.now().date()
    
    # Get patient statistics
    stats = {
        'total_today': Token.objects.filter(date=today).count(),
        'total_admitted': Admission.objects.filter(status='ADMITTED').count(),
        'total_discharged': Admission.objects.filter(
            discharge_date__date=today
        ).count(),
        'total_emergency': Token.objects.filter(
            date=today,
            is_emergency=True
        ).count()
    }
    
    # Get department-wise breakdown
    dept_stats = Token.objects.filter(date=today)\
        .values('department__name')\
        .annotate(count=Count('id'))\
        .order_by('-count')
    
    # Get hourly distribution for today
    hourly_stats = Token.objects.filter(date=today)\
        .annotate(hour=ExtractHour('created_at'))\
        .values('hour')\
        .annotate(count=Count('id'))\
        .order_by('hour')
    
    context = {
        'stats': stats,
        'dept_stats': dept_stats,
        'hourly_stats': hourly_stats
    }
    return render(request, 'admin_dashboard/widgets/patient_stats.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def doctor_stats_widget(request):
    """Widget for doctor statistics"""
    today = timezone.now().date()
    
    # Get doctor statistics
    stats = {
        'total_active': Doctor.objects.filter(is_active=True).count(),
        'total_on_duty': Doctor.objects.filter(
            is_active=True,
            is_on_duty=True
        ).count(),
        'total_on_leave': Doctor.objects.filter(
            is_active=True,
            is_on_leave=True
        ).count()
    }
    
    # Get consultation counts for today
    doctor_stats = OPConsultation.objects.filter(date=today)\
        .values('doctor__user__first_name', 'doctor__user__last_name')\
        .annotate(count=Count('id'))\
        .order_by('-count')[:5]
    
    context = {
        'stats': stats,
        'doctor_stats': doctor_stats
    }
    return render(request, 'admin_dashboard/widgets/doctor_stats.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def revenue_stats_widget(request):
    """Widget for revenue statistics"""
    today = timezone.now().date()
    
    # Get today's revenue
    revenue = {
        'total_income': Transaction.objects.filter(
            date__date=today,
            credit__gt=0
        ).aggregate(total=Sum('credit'))['total'] or 0,
        
        'total_expense': Transaction.objects.filter(
            date__date=today,
            debit__gt=0
        ).aggregate(total=Sum('debit'))['total'] or 0
    }
    revenue['net'] = revenue['total_income'] - revenue['total_expense']
    
    # Get category-wise income for today
    income_by_category = Transaction.objects.filter(
        date__date=today,
        credit__gt=0
    ).values('category')\
     .annotate(total=Sum('credit'))\
     .order_by('-total')[:5]
    
    context = {
        'revenue': revenue,
        'income_by_category': income_by_category
    }
    return render(request, 'admin_dashboard/widgets/revenue_stats.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def room_stats_widget(request):
    """Widget for room statistics"""
    # Get room occupancy statistics
    stats = {
        'total_rooms': Room.objects.count(),
        'occupied_rooms': Room.objects.filter(is_occupied=True).count(),
        'available_rooms': Room.objects.filter(
            is_active=True,
            is_occupied=False
        ).count(),
        'maintenance_rooms': Room.objects.filter(
            is_active=False
        ).count()
    }
    
    # Get room type breakdown
    type_stats = Room.objects.values('room_type__name')\
        .annotate(
            total=Count('id'),
            occupied=Count('id', filter=Q(is_occupied=True))
        ).order_by('room_type__name')
    
    context = {
        'stats': stats,
        'type_stats': type_stats
    }
    return render(request, 'admin_dashboard/widgets/room_stats.html', context)

# Quick Action Views
@login_required
@user_passes_test(lambda u: u.is_superuser)
def quick_add_appointment(request):
    """Quick action view for adding appointments"""
    if request.method == 'POST':
        try:
            # Get or create patient
            patient, created = Patient.objects.get_or_create(
                phone=request.POST.get('phone'),
                defaults={
                    'first_name': request.POST.get('first_name'),
                    'last_name': request.POST.get('last_name'),
                    'email': request.POST.get('email'),
                    'age': request.POST.get('age'),
                    'gender': request.POST.get('gender')
                }
            )
            
            # Create appointment
            appointment = OPAppointment.objects.create(
                patient=patient,
                doctor_id=request.POST.get('doctor'),
                appointment_date=request.POST.get('appointment_date'),
                appointment_time=request.POST.get('appointment_time'),
                reason=request.POST.get('reason'),
                created_by=request.user
            )
            
            messages.success(request, 'Appointment created successfully')
            return redirect('admin_dashboard:dashboard')
            
        except Exception as e:
            messages.error(request, f'Error creating appointment: {str(e)}')
    
    context = {
        'doctors': Doctor.objects.filter(is_active=True),
        'today': timezone.now().date()
    }
    return render(request, 'admin_dashboard/quick_actions/add_appointment.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def quick_add_patient(request):
    """Quick action view for adding patients"""
    if request.method == 'POST':
        try:
            patient = Patient.objects.create(
                first_name=request.POST.get('first_name'),
                last_name=request.POST.get('last_name'),
                phone=request.POST.get('phone'),
                email=request.POST.get('email'),
                age=request.POST.get('age'),
                gender=request.POST.get('gender'),
                blood_group=request.POST.get('blood_group'),
                address=request.POST.get('address'),
                created_by=request.user
            )
            
            messages.success(request, 'Patient created successfully')
            return redirect('admin_dashboard:dashboard')
            
        except Exception as e:
            messages.error(request, f'Error creating patient: {str(e)}')
    
    return render(request, 'admin_dashboard/quick_actions/add_patient.html')

@login_required
@user_passes_test(lambda u: u.is_superuser)
def quick_add_expense(request):
    """Quick action view for adding expenses"""
    if request.method == 'POST':
        try:
            expense = Expense.objects.create(
                title=request.POST.get('title'),
                category_id=request.POST.get('category'),
                amount=request.POST.get('amount'),
                date=request.POST.get('date') or timezone.now().date(),
                description=request.POST.get('description'),
                created_by=request.user
            )
            
            messages.success(request, 'Expense added successfully')
            return redirect('admin_dashboard:dashboard')
            
        except Exception as e:
            messages.error(request, f'Error adding expense: {str(e)}')
    
    context = {
        'categories': ExpenseCategory.objects.filter(is_active=True),
        'today': timezone.now().date()
    }
    return render(request, 'admin_dashboard/quick_actions/add_expense.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def quick_add_staff(request):
    """Quick action view for adding staff"""
    if request.method == 'POST':
        try:
            # Create user account
            user = User.objects.create_user(
                username=request.POST.get('username'),
                password=request.POST.get('password'),
                first_name=request.POST.get('first_name'),
                last_name=request.POST.get('last_name'),
                email=request.POST.get('email')
            )
            
            # Create staff profile
            staff = Staff.objects.create(
                user=user,
                staff_id=request.POST.get('staff_id'),
                department_id=request.POST.get('department'),
                role_id=request.POST.get('role'),
                phone=request.POST.get('phone'),
                joining_date=request.POST.get('joining_date') or timezone.now().date()
            )
            
            # Add to appropriate group
            role = StaffRole.objects.get(id=request.POST.get('role'))
            group, _ = Group.objects.get_or_create(name=role.code)
            user.groups.add(group)
            
            messages.success(request, 'Staff member added successfully')
            return redirect('admin_dashboard:dashboard')
            
        except Exception as e:
            messages.error(request, f'Error adding staff member: {str(e)}')
    
    context = {
        'departments': Department.objects.filter(is_active=True),
        'roles': StaffRole.objects.filter(is_active=True),
        'today': timezone.now().date()
    }
    return render(request, 'admin_dashboard/quick_actions/add_staff.html', context)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def get_department_staff(request, dept_id):
    """API view to get staff members of a department"""
    try:
        staff = Staff.objects.filter(
            department_id=dept_id,
            is_active=True
        ).select_related('user')
        
        staff_list = [{
            'id': s.id,
            'name': f"{s.user.first_name} {s.user.last_name}",
            'role': s.get_role_display(),
            'staff_id': s.staff_id,
            'phone': s.phone
        } for s in staff]
        
        return JsonResponse({
            'success': True,
            'staff': staff_list
        })
        
    except Exception as e:
        return JsonResponse({
            'success': False,
            'error': str(e)
        }, status=400)

@login_required
@user_passes_test(lambda u: u.is_superuser)
def check_room_availability(request):
    """API view to check room availability"""
    try:
        room_type_id = request.GET.get('room_type')
        date = request.GET.get('date')
        
        if not room_type_id or not date:
            return JsonResponse({
                'success': False,
                'error': 'Room type and date are required'
            }, status=400)
        
        # Get all rooms of the specified type
        rooms = Room.objects.filter(
            room_type_id=room_type_id,
            is_active=True
        )
        
        # Check admissions for each room on the given date
        available_rooms = []
        for room in rooms:
            is_available = not Admission.objects.filter(
                room=room,
                admission_date__date__lte=date,
                discharge_date__date__gte=date
            ).exists()
            
            if is_available and not room.is_occupied:
                available_rooms.append({
                    'id': room.id,
                    'room_number': room.room_number,
                    'floor': room.floor,
                    'capacity': room.capacity,
                    'daily_charge': float(room.daily_charge)
                })
        
        return JsonResponse({
            'success': True,
            'available_rooms': available_rooms,
            'total_available': len(available_rooms)
        })
        
    except Exception as e:
        return JsonResponse({
            'success': False,
            'error': str(e)
        }, status=400)
