from django.urls import path
from . import views

app_name = 'op'

urlpatterns = [
    # Dashboard
    path('', views.op_dashboard, name='dashboard'),
    
    # Consultation Management
    path('consultations/', views.consultation_list, name='consultation_list'),
    path('consultation/<int:consultation_id>/', views.view_consultation, name='view_consultation'),
    path('consultation/<int:consultation_id>/edit/', views.edit_consultation, name='edit_consultation'),
    
    # Vital Signs
    path('vitals/record/<int:patient_id>/', views.record_vitals, name='record_vitals'),
    path('vitals/history/<int:patient_id>/', views.vitals_history, name='vitals_history'),
    
    # Prescription Management
    path('consultation/<int:consultation_id>/prescribe/', views.add_prescription, name='add_prescription'),
    path('prescription/<int:prescription_id>/print/', views.print_prescription, name='print_prescription'),
    
    # Department Management
    path('departments/', views.department_list, name='department_list'),
    path('department/<int:dept_id>/doctors/', views.department_doctors, name='department_doctors'),
    
    # Search and Filters
    path('search/', views.search_consultations, name='search_consultations'),
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
