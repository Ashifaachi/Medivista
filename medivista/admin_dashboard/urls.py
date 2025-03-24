from django.urls import path
from . import views

app_name = 'admin_dashboard'

urlpatterns = [
    # Authentication
    path('', views.login_view, name='login'),
    path('logout/', views.logout_view, name='logout'),
    
    # Dashboard
    path('dashboard/', views.dashboard, name='dashboard'),
    
    # Department Management
    path('departments/', views.department_list, name='department_list'),
    path('departments/create/', views.department_create, name='department_create'),
    path('departments/<int:pk>/edit/', views.department_edit, name='department_edit'),
    path('departments/<int:pk>/delete/', views.department_delete, name='department_delete'),
    
    # Doctor Management
    path('doctors/', views.doctor_list, name='doctor_list'),
    path('doctors/create/', views.doctor_create, name='doctor_create'),
    path('doctors/<int:pk>/edit/', views.doctor_edit, name='doctor_edit'),
    path('doctors/<int:pk>/delete/', views.doctor_delete, name='doctor_delete'),
    
    # Staff Management
    path('staff/', views.staff_list, name='staff_list'),
    path('staff/create/', views.staff_create, name='staff_create'),
    path('staff/<int:pk>/edit/', views.staff_edit, name='staff_edit'),
    path('staff/<int:pk>/delete/', views.staff_delete, name='staff_delete'),
    
    # Room Management
    path('rooms/', views.room_list, name='room_list'),
    path('rooms/create/', views.room_create, name='room_create'),
    path('rooms/<int:pk>/edit/', views.room_edit, name='room_edit'),
    path('rooms/<int:pk>/delete/', views.room_delete, name='room_delete'),
    
    # Expense Management
    path('expenses/', views.expense_list, name='expense_list'),
    path('expenses/create/', views.expense_create, name='expense_create'),
    path('expenses/<int:pk>/edit/', views.expense_edit, name='expense_edit'),
    path('expenses/<int:pk>/delete/', views.expense_delete, name='expense_delete'),
    
    # Specialization Management
    path('specializations/', views.specialization_list, name='specialization_list'),
    path('specializations/create/', views.specialization_create, name='specialization_create'),
    path('specializations/<int:pk>/edit/', views.specialization_edit, name='specialization_edit'),
    path('specializations/<int:pk>/delete/', views.specialization_delete, name='specialization_delete'),
    
    # Staff Role Management
    path('roles/', views.staff_role_list, name='staff_role_list'),
    path('roles/create/', views.staff_role_create, name='staff_role_create'),
    path('roles/<int:pk>/edit/', views.staff_role_edit, name='staff_role_edit'),
    path('roles/<int:pk>/delete/', views.staff_role_delete, name='staff_role_delete'),
    
    # Room Type Management
    path('room-types/', views.room_type_list, name='room_type_list'),
    path('room-types/create/', views.room_type_create, name='room_type_create'),
    path('room-types/<int:pk>/edit/', views.room_type_edit, name='room_type_edit'),
    path('room-types/<int:pk>/delete/', views.room_type_delete, name='room_type_delete'),
    
    # Expense Category Management
    path('expense-categories/', views.expense_category_list, name='expense_category_list'),
    path('expense-categories/create/', views.expense_category_create, name='expense_category_create'),
    path('expense-categories/<int:pk>/edit/', views.expense_category_edit, name='expense_category_edit'),
    path('expense-categories/<int:pk>/delete/', views.expense_category_delete, name='expense_category_delete'),
    
    # Reports
    path('reports/', views.report_dashboard, name='report_dashboard'),
    path('reports/doctors/', views.doctor_report, name='doctor_report'),
    path('reports/staff/', views.staff_report, name='staff_report'),
    path('reports/rooms/', views.room_report, name='room_report'),
    path('reports/expenses/', views.expense_report, name='expense_report'),
    
    # Settings
    path('settings/', views.settings_dashboard, name='settings_dashboard'),
    path('settings/hospital/', views.hospital_settings, name='hospital_settings'),
    path('settings/system/', views.system_settings, name='system_settings'),
    
    # Profile Management
    path('profile/', views.profile_view, name='profile'),
    path('profile/edit/', views.profile_edit, name='profile_edit'),
    path('profile/change-password/', views.change_password, name='change_password'),
    
    # Dashboard Widgets
    path('widgets/patient-stats/', views.patient_stats_widget, name='patient_stats_widget'),
    path('widgets/revenue-stats/', views.revenue_stats_widget, name='revenue_stats_widget'),
    
    # Quick Actions
    path('quick-actions/add-appointment/', views.quick_add_appointment, name='quick_add_appointment'),
    path('quick-actions/add-patient/', views.quick_add_patient, name='quick_add_patient'),
    
    # API endpoints for AJAX
    path('api/department-staff/<int:dept_id>/', views.get_department_staff, name='api_department_staff'),
    path('api/room-availability/', views.check_room_availability, name='api_room_availability'),
]
