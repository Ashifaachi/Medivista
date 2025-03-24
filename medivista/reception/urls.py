from django.urls import path
from . import views

app_name = 'reception'

urlpatterns = [
    # Dashboard
    path('', views.reception_dashboard, name='dashboard'),
    
    # Patient Management
    path('patients/', views.patient_list, name='patient_list'),
    path('patient/register/', views.register_patient, name='register_patient'),
    path('patient/<int:patient_id>/', views.patient_detail, name='patient_detail'),
    path('patient/<int:patient_id>/edit/', views.update_patient, name='update_patient'),
    # path('patient/search/', views.search_patient, name='search_patient'),
    
    # Token Management
    path('tokens/', views.token_list, name='token_list'),
    path('token/generate/', views.generate_token, name='generate_token'),
    # path('token/<int:token_id>/cancel/', views.cancel_token, name='cancel_token'),
    path('token/<int:token_id>/print/', views.print_token, name='print_token'),
    
    # Appointment Management
    path('appointments/', views.appointment_list, name='appointment_list'),
    path('appointment/new/', views.new_appointment, name='new_appointment'),
    # path('appointment/<int:appointment_id>/', views.appointment_detail, name='appointment_detail'),
    # path('appointment/<int:appointment_id>/reschedule/', views.reschedule_appointment, name='reschedule_appointment'),
    # path('appointment/<int:appointment_id>/cancel/', views.cancel_appointment, name='cancel_appointment'),
    
    # Department Management
    # path('departments/', views.department_list, name='department_list'),
    # path('department/<int:dept_id>/schedule/', views.department_schedule, name='department_schedule'),
    # path('department/<int:dept_id>/doctors/', views.department_doctors, name='department_doctors'),
    
    # Reports
    # path('reports/daily/', views.daily_report, name='daily_report'),
    # path('reports/monthly/', views.monthly_report, name='monthly_report'),
    # path('reports/department/', views.department_report, name='department_report'),
]
