from django.urls import path

from . import views

app_name = 'admit'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),
    path('admissions/', views.AdmissionList.as_view(), name='admission_list'),
    path('new/', views.new_admission, name='new_admission'),
    path('beds/', views.bed_status, name='bed_status'),
    path('<int:admission_id>/', views.admission_detail, name='admission_detail'),
    path('<int:admission_id>/treatment/', views.add_treatment, name='update_treatment'),
    path('<int:admission_id>/transfer/', views.room_transfer, name='room_transfer'),
    path('<int:admission_id>/diet/', views.update_diet, name='update_diet'),
    path('<int:admission_id>/discharge/', views.discharge_patient, name='discharge_patient'),
    path('<int:admission_id>/bill/', views.print_bill, name='print_bill'),
    path('<int:admission_id>/summary/', views.print_summary, name='print_summary'),
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
