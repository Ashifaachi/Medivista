from django.urls import path

from . import views

app_name = 'docter'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),
    path('queue/', views.patient_queue, name='patient_queue'),

    # Consultation workspace
    path('token/<int:token_id>/start/', views.start_consultation, name='start_consultation'),
    path('patient/<int:patient_id>/consult/', views.walk_in_consultation, name='walk_in_consultation'),
    path('consultations/', views.ConsultationList.as_view(), name='consultation_list'),
    path('consultation/<int:consultation_id>/', views.consultation_detail, name='consultation_detail'),
    path('consultation/<int:consultation_id>/notes/', views.save_notes, name='save_notes'),
    path('consultation/<int:consultation_id>/complete/', views.complete_consultation, name='complete_consultation'),
    path('consultation/<int:consultation_id>/prescription/', views.add_prescription, name='add_prescription'),
    path('consultation/<int:consultation_id>/prescription/print/', views.print_prescription, name='print_prescription'),
    path('consultation/<int:consultation_id>/refer/', views.add_referral, name='add_referral'),
    path('referral/<int:referral_id>/', views.check_referral_status, name='check_referral_status'),

    # Patients & appointments
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    path('appointments/', views.AppointmentList.as_view(), name='appointment_list'),

    # Schedule
    path('schedule/', views.doctor_schedule, name='doctor_schedule'),
    path('schedule/add/', views.ScheduleCreate.as_view(), name='schedule_add'),
    path('schedule/<int:pk>/edit/', views.ScheduleUpdate.as_view(), name='schedule_edit'),
    path('schedule/<int:pk>/delete/', views.ScheduleDelete.as_view(), name='schedule_delete'),

    # Reports
    path('reports/', views.report, name='report'),
]
