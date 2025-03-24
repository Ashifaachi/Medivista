from django.urls import path
from . import views

app_name = 'pharmacy'

urlpatterns = [
    # Dashboard
    path('', views.pharmacy_dashboard, name='dashboard'),
    
    # Medicine Management
    path('medicines/', views.medicine_list, name='medicine_list'),
    path('medicines/add/', views.add_medicine, name='add_medicine'),
    path('medicines/<int:medicine_id>/edit/', views.edit_medicine, name='edit_medicine'),
    
    # Stock Management
    path('stock/', views.stock_list, name='stock_list'),
    path('stock/add/', views.add_stock, name='add_stock'),
    path('stock/low/', views.low_stock, name='low_stock'),
    path('stock/expiring/', views.expiring_stock, name='expiring_stock'),
    
    # Sales Management
    path('sales/', views.sale_list, name='sale_list'),
    path('sale/new/', views.create_sale, name='create_sale'),
    path('sale/<int:sale_id>/', views.sale_detail, name='sale_detail'),
    path('sale/<int:sale_id>/return/', views.process_return, name='process_return'),
    
    # Prescription Management
    path('prescriptions/', views.prescription_list, name='prescription_list'),
    path('prescription/<int:prescription_id>/process/', views.process_prescription, name='process_prescription'),
    
    # Reports and Printing
    path('reports/sales/', views.sales_report, name='sales_report'),
    path('reports/stock/', views.stock_report, name='stock_report'),
    path('sale/<int:sale_id>/print/', views.print_bill, name='print_bill'),
    
    # Category Management
    path('categories/', views.category_list, name='category_list'),
    path('categories/add/', views.add_category, name='add_category'),
]
