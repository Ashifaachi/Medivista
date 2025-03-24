from django.urls import path
from . import views

app_name = 'lab'

urlpatterns = [
    # Dashboard
    path('', views.lab_dashboard, name='dashboard'),
    
    # Test Management
    path('tests/', views.test_list, name='test_list'),
    path('test/new/', views.new_test, name='new_test'),
    path('test/new/<int:referral_id>/', views.new_test, name='new_test_from_referral'),
    path('test/<int:test_id>/', views.test_detail, name='test_detail'),
    
    # Result Management
    path('test/<int:test_id>/result/', views.add_result, name='add_result'),
    path('test/<int:test_id>/status/', views.update_test_status, name='update_test_status'),
    
    # Reports and Printing
    path('test/<int:test_id>/print/', views.print_report, name='print_report'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
    
    # Patient History
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    
    # Sample Management
    path('samples/', views.sample_list, name='sample_list'),
    path('samples/collect/', views.collect_sample, name='collect_sample'),
    path('samples/<int:sample_id>/status/', views.update_sample_status, name='update_sample_status'),
]
