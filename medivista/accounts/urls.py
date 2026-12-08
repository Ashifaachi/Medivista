from django.urls import path

from . import views

app_name = 'accounts'

urlpatterns = [
    path('', views.dashboard, name='dashboard'),

    # Purchases
    path('purchases/', views.PurchaseList.as_view(), name='purchase_list'),
    path('purchase/new/', views.purchase_entry, name='purchase_entry'),
    path('purchase/<int:purchase_id>/', views.purchase_detail, name='purchase_detail'),
    path('purchase/<int:purchase_id>/pay/', views.record_payment, name='record_payment'),
    path('purchase/<int:purchase_id>/return/', views.process_return, name='process_return'),
    path('purchase-returns/', views.PurchaseReturnList.as_view(), name='purchase_return_list'),

    # Vendors
    path('vendors/', views.VendorList.as_view(), name='vendor_list'),
    path('vendor/add/', views.AddVendor.as_view(), name='add_vendor'),
    path('vendor/<int:pk>/edit/', views.EditVendor.as_view(), name='edit_vendor'),

    # Ledgers & transactions
    path('ledgers/', views.LedgerList.as_view(), name='ledger_list'),
    path('ledger/add/', views.AddLedger.as_view(), name='add_ledger'),
    path('ledger/<int:pk>/edit/', views.EditLedger.as_view(), name='edit_ledger'),
    path('ledger/<int:ledger_id>/', views.ledger_detail, name='ledger_detail'),
    path('transactions/', views.TransactionList.as_view(), name='transaction_list'),
    path('transaction/add/', views.AddTransaction.as_view(), name='add_transaction'),
    path('transactions/export/', views.export_transactions, name='export_transactions'),

    # Expenses
    path('expenses/', views.ExpenseList.as_view(), name='expense_list'),
    path('expense/add/', views.AddExpense.as_view(), name='add_expense'),

    # Statements & reports
    path('reports/income-statement/', views.income_statement, name='income_statement'),
    path('reports/cash-flow/', views.cash_flow, name='cash_flow'),
    path('reports/balances/', views.balance_sheet, name='balance_sheet'),
    path('reports/purchases/', views.purchase_report, name='purchase_report'),
    path('reports/sales/', views.sales_report, name='sales_report'),
]
