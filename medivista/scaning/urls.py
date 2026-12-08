from django.urls import path

from . import views

app_name = 'scaning'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),
    path('scans/', views.scan_list, name='scan_list'),
    path('new/', views.new_scan, name='new_scan'),
    path('<int:scan_id>/', views.scan_detail, name='scan_detail'),
    path('<int:scan_id>/status/', views.update_status, name='update_status'),
    path('<int:scan_id>/report/', views.add_result, name='add_result'),
    path('<int:scan_id>/upload/image/', views.upload_image, name='upload_image'),
    path('<int:scan_id>/upload/video/', views.upload_video, name='upload_video'),
    path('image/<int:image_id>/delete/', views.delete_image, name='delete_image'),
    path('video/<int:video_id>/delete/', views.delete_video, name='delete_video'),
    path('<int:scan_id>/print/', views.print_report, name='print_report'),
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
]
