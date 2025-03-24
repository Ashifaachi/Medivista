from django.urls import path
from . import views

app_name = 'icu'

urlpatterns = [
    # Dashboard
    path('', views.icu_dashboard, name='dashboard'),
    
    # Admission Management
    path('admissions/', views.admission_list, name='admission_list'),
    path('admission/new/', views.new_admission, name='new_admission'),
    path('admission/new/<int:referral_id>/', views.new_admission, name='new_admission_from_referral'),
    path('admission/<int:admission_id>/', views.admission_detail, name='admission_detail'),
    
    # Patient Monitoring
    path('admission/<int:admission_id>/vitals/', views.update_vitals, name='update_vitals'),
    path('admission/<int:admission_id>/vitals/history/', views.vitals_history, name='vitals_history'),
    
    # Treatment Management
    path('admission/<int:admission_id>/treatment/', views.treatment_notes, name='treatment_notes'),
    path('admission/<int:admission_id>/treatment/history/', views.treatment_history, name='treatment_history'),
    
    # Room/Bed Management
    path('admission/<int:admission_id>/transfer/', views.room_transfer, name='room_transfer'),
    path('beds/status/', views.bed_status, name='bed_status'),
    
    # Discharge Process
    path('admission/<int:admission_id>/discharge/', views.discharge_patient, name='discharge_patient'),
    path('admission/<int:admission_id>/discharge/summary/', views.discharge_summary, name='discharge_summary'),
    
    # Reports and Printing
    path('admission/<int:admission_id>/print/summary/', views.print_summary, name='print_summary'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/occupancy/', views.occupancy_report, name='occupancy_report'),
    
    # Patient History
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
