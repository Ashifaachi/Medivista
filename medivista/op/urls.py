from django.urls import path

from . import views

app_name = 'op'

urlpatterns = [
    path('', views.op_dashboard, name='dashboard'),
    path('queue/', views.queue, name='queue'),

    # Vitals
    path('token/<int:token_id>/vitals/', views.record_vitals, name='record_vitals'),
    path('vitals/history/<int:patient_id>/', views.vitals_history, name='vitals_history'),

    # Consultations & prescriptions
    path('consultations/', views.ConsultationList.as_view(), name='consultation_list'),
    path('consultation/<int:consultation_id>/', views.view_consultation, name='view_consultation'),
    path('prescription/<int:prescription_id>/print/', views.print_prescription, name='print_prescription'),

    # Departments
    path('departments/', views.department_list, name='department_list'),
    path('department/<int:dept_id>/doctors/', views.department_doctors, name='department_doctors'),

    # History
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
