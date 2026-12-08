from django.urls import path

from . import views

app_name = 'pharmacy'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),

    # Doctor prescriptions
    path('prescriptions/', views.PrescriptionList.as_view(), name='prescription_list'),
    path('prescription/<int:prescription_id>/dispense/', views.process_prescription, name='process_prescription'),
    path('prescription/<int:prescription_id>/cancel/', views.cancel_prescription, name='cancel_prescription'),

    # Sales & returns
    path('sales/', views.SaleList.as_view(), name='sale_list'),
    path('sale/new/', views.create_sale, name='create_sale'),
    path('sale/<int:sale_id>/', views.sale_detail, name='sale_detail'),
    path('sale/<int:sale_id>/print/', views.print_bill, name='print_bill'),
    path('sale/<int:sale_id>/return/', views.process_return, name='process_return'),
    path('returns/', views.ReturnList.as_view(), name='return_list'),

    # Medicines & categories
    path('medicines/', views.MedicineList.as_view(), name='medicine_list'),
    path('medicine/add/', views.AddMedicine.as_view(), name='add_medicine'),
    path('medicine/<int:medicine_id>/edit/', views.EditMedicine.as_view(), name='edit_medicine'),
    path('categories/', views.CategoryList.as_view(), name='category_list'),
    path('category/add/', views.AddCategory.as_view(), name='add_category'),
    path('category/<int:pk>/edit/', views.EditCategory.as_view(), name='edit_category'),

    # Stock
    path('stock/', views.StockList.as_view(), name='stock_list'),
    path('stock/add/', views.AddStock.as_view(), name='add_stock'),
    path('stock/<int:pk>/edit/', views.EditStock.as_view(), name='edit_stock'),
    path('stock/low/', views.low_stock, name='low_stock'),
    path('stock/expiring/', views.expiring_stock, name='expiring_stock'),

    # Reports
    path('reports/sales/', views.sales_report, name='sales_report'),
]
