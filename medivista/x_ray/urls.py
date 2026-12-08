from django.urls import path

from . import views

app_name = 'x_ray'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),
    path('tests/', views.xray_list, name='xray_list'),
    path('new/', views.new_xray, name='new_xray'),
    path('<int:xray_id>/', views.xray_detail, name='xray_detail'),
    path('<int:xray_id>/status/', views.update_status, name='update_status'),
    path('<int:xray_id>/report/', views.add_result, name='add_result'),
    path('<int:xray_id>/upload/', views.upload_image, name='upload_image'),
    path('image/<int:image_id>/delete/', views.delete_image, name='delete_image'),
    path('<int:xray_id>/print/', views.print_report, name='print_report'),
    path('patient/<int:patient_id>/history/', views.patient_history, name='patient_history'),
    path('reports/daily/', views.daily_report, name='daily_report'),
    path('reports/monthly/', views.monthly_report, name='monthly_report'),
]
