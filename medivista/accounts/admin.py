from django.contrib import admin

from .models import (Ledger, MedicinePurchase, MedicinePurchaseItem, MedicinePurchaseReturn,
                     MedicinePurchaseReturnItem, Transaction, Vendor)


class PurchaseItemInline(admin.TabularInline):
    model = MedicinePurchaseItem
    extra = 0


class PurchaseReturnItemInline(admin.TabularInline):
    model = MedicinePurchaseReturnItem
    extra = 0


@admin.register(Ledger)
class LedgerAdmin(admin.ModelAdmin):
    list_display = ('name', 'account_type', 'balance', 'is_active')
    list_filter = ('account_type', 'is_active')


@admin.register(Transaction)
class TransactionAdmin(admin.ModelAdmin):
    list_display = ('reference_no', 'date', 'ledger', 'description', 'debit', 'credit')
    list_filter = ('ledger__account_type', 'date')
    search_fields = ('reference_no', 'description')


@admin.register(Vendor)
class VendorAdmin(admin.ModelAdmin):
    list_display = ('name', 'contact_person', 'contact', 'gst_number', 'is_active')
    search_fields = ('name', 'gst_number')


@admin.register(MedicinePurchase)
class MedicinePurchaseAdmin(admin.ModelAdmin):
    list_display = ('invoice_number', 'vendor', 'invoice_date', 'total_amount', 'paid_amount')
    search_fields = ('invoice_number', 'vendor__name')
    inlines = [PurchaseItemInline]


@admin.register(MedicinePurchaseReturn)
class MedicinePurchaseReturnAdmin(admin.ModelAdmin):
    list_display = ('return_number', 'purchase', 'return_date', 'total_amount')
    inlines = [PurchaseReturnItemInline]
