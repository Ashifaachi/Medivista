from django.urls import path
from . import views

app_name = 'docter'

urlpatterns = [
    # Dashboard and Queue
    path('', views.doctor_dashboard, name='dashboard'),
    path('queue/', views.patient_queue, name='patient_queue'),
    
    # Consultation Management
    path('consultation/start/<int:token_id>/', views.start_consultation, name='start_consultation'),
    path('consultation/<int:consultation_id>/', views.consultation_detail, name='consultation_detail'),
    path('consultation/<int:consultation_id>/complete/', views.complete_consultation, name='complete_consultation'),
    
    # Prescription Management
    path('consultation/<int:consultation_id>/prescription/', views.add_prescription, name='add_prescription'),
    # path('consultation/<int:consultation_id>/prescription/edit/', views.edit_prescription, name='edit_prescription'),
    # path('prescription/<int:prescription_id>/print/', views.print_prescription, name='print_prescription'),
    
    # Referral Management
    path('consultation/<int:consultation_id>/refer/', views.add_referral, name='add_referral'),
    # path('referral/<int:referral_id>/status/', views.check_referral_status, name='check_referral_status'),
    
    # Patient History
    # path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    # path('patient/<int:patient_id>/vitals/', views.patient_vitals, name='patient_vitals'),
    # path('patient/<int:patient_id>/tests/', views.patient_test_history, name='patient_test_history'),
    
    # Schedule Management
    # path('schedule/', views.doctor_schedule, name='doctor_schedule'),
    # path('schedule/update/', views.update_schedule, name='update_schedule'),
    # path('appointments/', views.appointment_list, name='appointment_list'),
    
    # Reports and Summaries
    # path('reports/daily/', views.daily_report, name='daily_report'),
    # path('reports/monthly/', views.monthly_report, name='monthly_report'),
    # path('consultation/<int:consultation_id>/summary/', views.consultation_summary, name='consultation_summary'),
]
