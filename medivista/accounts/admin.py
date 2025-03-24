from django.contrib import admin
from .models import (
    Ledger, Transaction, Vendor, MedicinePurchase, 
    MedicinePurchaseItem, MedicinePurchaseReturn, 
    MedicinePurchaseReturnItem
)

class TransactionInline(admin.TabularInline):
    model = Transaction
    extra = 0
    readonly_fields = ['created_at', 'created_by']
    fields = ['date', 'description', 'reference_no', 'debit', 'credit', 'created_at', 'created_by']

@admin.register(Ledger)
class LedgerAdmin(admin.ModelAdmin):
    list_display = ['name', 'account_type', 'is_active', 'balance']
    list_filter = ['account_type', 'is_active']
    search_fields = ['name']
    inlines = [TransactionInline]
    
    def balance(self, obj):
        return obj.get_balance()
    balance.short_description = 'Current Balance'

@admin.register(Transaction)
class TransactionAdmin(admin.ModelAdmin):
    list_display = ['date', 'ledger', 'description', 'debit', 'credit', 'created_by']
    list_filter = ['date', 'ledger__account_type']
    search_fields = ['description', 'reference_no', 'ledger__name']
    date_hierarchy = 'date'
    readonly_fields = ['created_at', 'created_by']

class MedicinePurchaseItemInline(admin.TabularInline):
    model = MedicinePurchaseItem
    extra = 0
    fields = ['medicine', 'quantity', 'rate', 'total']
    readonly_fields = ['total']

@admin.register(Vendor)
class VendorAdmin(admin.ModelAdmin):
    list_display = ['name', 'contact_person', 'phone', 'gst_number', 'is_active']
    list_filter = ['is_active']
    search_fields = ['name', 'contact_person', 'phone', 'gst_number']
    readonly_fields = ['created_at', 'created_by']

@admin.register(MedicinePurchase)
class MedicinePurchaseAdmin(admin.ModelAdmin):
    list_display = ['invoice_number', 'vendor', 'invoice_date', 'total_amount', 'payment_status']
    list_filter = ['payment_status', 'invoice_date']
    search_fields = ['invoice_number', 'vendor__name']
    date_hierarchy = 'invoice_date'
    inlines = [MedicinePurchaseItemInline]
    readonly_fields = ['created_at', 'created_by']

    def get_readonly_fields(self, request, obj=None):
        if obj and obj.payment_status == 'PAID':  # If purchase is paid
            return self.readonly_fields + ['vendor', 'invoice_number', 'invoice_date', 'payment_status']
        return self.readonly_fields

class MedicinePurchaseReturnItemInline(admin.TabularInline):
    model = MedicinePurchaseReturnItem
    extra = 0
    fields = ['medicine', 'quantity', 'rate', 'total']
    readonly_fields = ['total']

@admin.register(MedicinePurchaseReturn)
class MedicinePurchaseReturnAdmin(admin.ModelAdmin):
    list_display = ['return_number', 'purchase', 'return_date', 'total_amount']
    list_filter = ['return_date']
    search_fields = ['return_number', 'purchase__invoice_number']
    date_hierarchy = 'return_date'
    inlines = [MedicinePurchaseReturnItemInline]
    readonly_fields = ['created_at', 'created_by']

    def get_readonly_fields(self, request, obj=None):
        if obj:  # If this is an existing object
            return self.readonly_fields + ['purchase', 'return_number', 'return_date']
        return self.readonly_fields
