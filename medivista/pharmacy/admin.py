from django.contrib import admin
from django.utils.html import format_html
from .models import (
    Medicine, MedicineCategory, MedicineBatch, Sale, SaleItem,
    SaleReturn, SaleReturnItem, PharmacyPrescription, PrescriptionItem
)

class MedicineBatchInline(admin.TabularInline):
    model = MedicineBatch
    extra = 0
    fields = ['batch_number', 'expiry_date', 'mrp', 'current_stock']
    readonly_fields = ['current_stock']

class SaleItemInline(admin.TabularInline):
    model = SaleItem
    extra = 0
    fields = ['medicine_batch', 'quantity', 'price', 'total']
    readonly_fields = ['total']

class SaleReturnItemInline(admin.TabularInline):
    model = SaleReturnItem
    extra = 0
    fields = ['medicine_batch', 'quantity', 'price', 'total']
    readonly_fields = ['total']

class PrescriptionItemInline(admin.TabularInline):
    model = PrescriptionItem
    extra = 0
    fields = ['medicine_batch', 'prescribed_qty', 'price', 'total']
    readonly_fields = ['total']

@admin.register(MedicineCategory)
class MedicineCategoryAdmin(admin.ModelAdmin):
    list_display = ['name', 'description', 'is_active']
    list_filter = ['is_active']
    search_fields = ['name']
    readonly_fields = ['created_at']

@admin.register(Medicine)
class MedicineAdmin(admin.ModelAdmin):
    list_display = [
        'name', 'category', 'manufacturer', 
        'current_stock', 'reorder_level', 'is_active'
    ]
    list_filter = ['category', 'is_active', 'manufacturer']
    search_fields = ['name', 'manufacturer']
    readonly_fields = ['created_at']
    inlines = [MedicineBatchInline]
    
    fieldsets = (
        ('Basic Information', {
            'fields': (
                'name', 'category', 'manufacturer',
                'description', 'is_active'
            )
        }),
        ('Stock Settings', {
            'fields': (
                'reorder_level', 'current_stock'
            )
        }),
        ('Audit', {
            'fields': ('created_at',),
            'classes': ('collapse',)
        })
    )
    
    def current_stock(self, obj):
        return obj.get_current_stock()
    current_stock.short_description = 'Current Stock'

@admin.register(Sale)
class SaleAdmin(admin.ModelAdmin):
    list_display = [
        'invoice_number', 'patient_link', 'date',
        'total_amount', 'payment_type', 'created_by'
    ]
    list_filter = ['payment_type', 'date']
    search_fields = [
        'invoice_number', 'patient__name',
        'patient__patient_id'
    ]
    readonly_fields = [
        'invoice_number', 'created_at', 'created_by',
        'total_amount', 'net_amount'
    ]
    inlines = [SaleItemInline]
    date_hierarchy = 'date'
    
    fieldsets = (
        ('Sale Details', {
            'fields': (
                'invoice_number', 'patient', 'prescription',
                'payment_type'
            )
        }),
        ('Amount Details', {
            'fields': (
                'total_amount', 'discount', 'net_amount',
                'paid_amount'
            )
        }),
        ('Audit', {
            'fields': ('date', 'created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def patient_link(self, obj):
        if obj.patient:
            return format_html(
                '<a href="/admin/reception/patient/{}/">{}</a>',
                obj.patient.id, obj.patient.name
            )
        return '-'
    patient_link.short_description = 'Patient'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(SaleReturn)
class SaleReturnAdmin(admin.ModelAdmin):
    list_display = [
        'return_number', 'sale', 'return_date',
        'total_amount', 'created_by'
    ]
    list_filter = ['return_date']
    search_fields = [
        'return_number', 'sale__invoice_number',
        'sale__patient__name'
    ]
    readonly_fields = ['return_number', 'created_at', 'created_by']
    inlines = [SaleReturnItemInline]
    date_hierarchy = 'return_date'
    
    fieldsets = (
        ('Return Details', {
            'fields': (
                'return_number', 'sale', 'reason',
                'total_amount'
            )
        }),
        ('Audit', {
            'fields': ('return_date', 'created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(PharmacyPrescription)
class PharmacyPrescriptionAdmin(admin.ModelAdmin):
    list_display = [
        'prescription_number', 'get_patient', 'status',
        'created_at', 'created_by'
    ]
    list_filter = ['status', 'created_at']
    search_fields = [
        'prescription_number',
        'patient__name',
        'patient__patient_id'
    ]
    readonly_fields = ['prescription_number', 'created_at', 'created_by']
    inlines = [PrescriptionItemInline]
    
    fieldsets = (
        ('Prescription Details', {
            'fields': (
                'prescription_number', 'patient',
                'doctor_prescription', 'status'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_patient(self, obj):
        return obj.patient.name
    get_patient.short_description = 'Patient'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
