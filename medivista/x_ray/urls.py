from django.urls import path
from . import views

app_name = 'x_ray'

urlpatterns = [
    # Dashboard
    path('', views.xray_dashboard, name='dashboard'),
    
    # X-ray Management
    path('xrays/', views.xray_list, name='xray_list'),
    path('xray/new/', views.new_xray, name='new_xray'),
    path('xray/new/<int:referral_id>/', views.new_xray, name='new_xray_from_referral'),
    path('xray/<int:xray_id>/', views.xray_detail, name='xray_detail'),
    
    # Result Management
    path('xray/<int:xray_id>/result/', views.add_result, name='add_result'),
    path('xray/<int:xray_id>/status/', views.update_status, name='update_status'),
    
    # Image Management
    path('xray/<int:xray_id>/upload/', views.upload_image, name='upload_image'),
    path('xray/<int:xray_id>/images/', views.manage_images, name='manage_images'),
    
    # Reports and Printing
    path('xray/<int:xray_id>/print/', views.print_report, name='print_report'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
    
    # Patient History
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
]
