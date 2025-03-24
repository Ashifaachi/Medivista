from django.urls import path
from . import views

app_name = 'accounts'

urlpatterns = [
    # Dashboard
    path('', views.dashboard, name='dashboard'),
    
    # Vendor Management
    path('vendors/', views.vendor_list, name='vendor_list'),
    path('vendors/add/', views.add_vendor, name='add_vendor'),
    
    # Purchase Management
    path('purchase/entry/', views.purchase_entry, name='purchase_entry'),
    path('purchase/list/', views.purchase_list, name='purchase_list'),
    path('purchase/<int:purchase_id>/return/', views.process_return, name='process_return'),
    
    # Transaction Management
    path('transactions/', views.transaction_list, name='transaction_list'),
    path('transactions/add/', views.add_transaction, name='add_transaction'),
    
    # Reports
    path('reports/sales/', views.sales_report, name='sales_report'),
    path('reports/purchases/', views.purchase_report, name='purchase_report'),
    path('reports/expenses/', views.expense_report, name='expense_report'),
    
    # Financial Statements
    path('statements/income/', views.income_statement, name='income_statement'),
    path('statements/balance/', views.balance_sheet, name='balance_sheet'),
    path('statements/cashflow/', views.cash_flow, name='cash_flow'),
    
    # Ledger Management
    path('ledgers/', views.ledger_list, name='ledger_list'),
    path('ledgers/add/', views.add_ledger, name='add_ledger'),
    path('ledgers/<int:ledger_id>/', views.ledger_detail, name='ledger_detail'),
    
    # Expense Management
    path('expenses/', views.expense_list, name='expense_list'),
    path('expenses/add/', views.add_expense, name='add_expense'),
    
    # Print/Export
    path('print/bill/<int:bill_id>/', views.print_bill, name='print_bill'),
    path('export/transactions/', views.export_transactions, name='export_transactions'),
]
