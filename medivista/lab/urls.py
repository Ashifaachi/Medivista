from django.urls import path

from . import views

app_name = 'lab'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),

    # Tests
    path('tests/', views.test_list, name='test_list'),
    path('test/new/', views.new_test, name='new_test'),
    path('test/<int:test_id>/', views.test_detail, name='test_detail'),
    path('test/<int:test_id>/result/', views.add_result, name='add_result'),
    path('test/<int:test_id>/status/', views.update_status, name='update_status'),
    path('test/<int:test_id>/status/update/', views.update_status, name='update_test_status'),
    path('test/<int:test_id>/print/', views.print_report, name='print_report'),

    # Samples
    path('samples/', views.sample_list, name='sample_list'),
    path('test/<int:test_id>/collect/', views.collect_sample, name='collect_sample'),

    # History & reports
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
]
