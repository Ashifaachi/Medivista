from django.urls import path
from . import views

app_name = 'admit'

urlpatterns = [
    # Admission Management
    path('', views.admission_list, name='admission_list'),
    path('new/', views.new_admission, name='new_admission'),
    path('new/<int:consultation_id>/', views.new_admission, name='new_admission_from_op'),
    path('<int:admission_id>/', views.admission_detail, name='admission_detail'),
    
    # Treatment Management
    path('<int:admission_id>/treatment/', views.update_treatment, name='update_treatment'),
    path('<int:admission_id>/treatment/history/', views.treatment_history, name='treatment_history'),
    
    # Room Management
    path('<int:admission_id>/transfer/', views.room_transfer, name='room_transfer'),
    path('<int:admission_id>/bed-status/', views.update_bed_status, name='update_bed_status'),
    
    # Patient Care
    path('<int:admission_id>/vitals/', views.update_vitals, name='update_vitals'),
    path('<int:admission_id>/notes/', views.add_notes, name='add_notes'),
    path('<int:admission_id>/diet/', views.update_diet, name='update_diet'),
    
    # Discharge Process
    path('<int:admission_id>/discharge/', views.discharge_patient, name='discharge_patient'),
    path('<int:admission_id>/discharge/summary/', views.discharge_summary, name='discharge_summary'),
    
    # Reports and Printing
    path('<int:admission_id>/print/summary/', views.print_summary, name='print_summary'),
    path('<int:admission_id>/print/bill/', views.print_bill, name='print_bill'),
    
    # Search and Filters
    path('search/', views.search_admissions, name='search_admissions'),
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
