from django.urls import path
from . import views

app_name = 'scaning'

urlpatterns = [
    # Dashboard
    path('', views.scan_dashboard, name='dashboard'),
    
    # Scan Management
    path('scans/', views.scan_list, name='scan_list'),
    path('scan/new/', views.new_scan, name='new_scan'),
    path('scan/new/<int:referral_id>/', views.new_scan, name='new_scan_from_referral'),
    path('scan/<int:scan_id>/', views.scan_detail, name='scan_detail'),
    
    # Result Management
    path('scan/<int:scan_id>/result/', views.add_result, name='add_result'),
    path('scan/<int:scan_id>/status/', views.update_status, name='update_status'),
    
    # Image/Video Management
    path('scan/<int:scan_id>/upload/', views.upload_media, name='upload_media'),
    path('scan/<int:scan_id>/images/', views.manage_images, name='manage_images'),
    path('scan/<int:scan_id>/videos/', views.manage_videos, name='manage_videos'),
    
    # Reports and Printing
    path('scan/<int:scan_id>/print/', views.print_report, name='print_report'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
    
    # Patient History
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
