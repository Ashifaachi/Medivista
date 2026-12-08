from django.urls import path

from . import views

app_name = 'reception'

urlpatterns = [
    path('', views.reception_dashboard, name='dashboard'),

    # Patients
    path('patients/', views.PatientList.as_view(), name='patient_list'),
    path('patient/register/', views.RegisterPatient.as_view(), name='register_patient'),
    path('patient/<int:patient_id>/', views.patient_detail, name='patient_detail'),
    path('patient/<int:patient_id>/edit/', views.UpdatePatient.as_view(), name='update_patient'),

    # OP tokens
    path('tokens/', views.TokenList.as_view(), name='token_list'),
    path('token/generate/', views.generate_token, name='generate_token'),
    path('token/<int:token_id>/print/', views.print_token, name='print_token'),
    path('token/<int:token_id>/cancel/', views.cancel_token, name='cancel_token'),

    # Appointments
    path('appointments/', views.AppointmentList.as_view(), name='appointment_list'),
    path('appointment/new/', views.NewAppointment.as_view(), name='new_appointment'),
    path('appointment/<int:pk>/edit/', views.EditAppointment.as_view(), name='appointment_edit'),
    path('appointment/<int:pk>/check-in/', views.appointment_checkin, name='appointment_checkin'),
]
