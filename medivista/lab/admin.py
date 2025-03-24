from django.contrib import admin
from django.utils.html import format_html
from .models import LabTest

@admin.register(LabTest)
class LabTestAdmin(admin.ModelAdmin):
    list_display = [
        'test_id', 'patient_link', 'test_name', 
        'test_date', 'status', 'is_abnormal'
    ]
    list_filter = ['status', 'test_date', 'is_abnormal']
    search_fields = [
        'test_id', 'patient__name', 
        'patient__patient_id', 'test_name'
    ]
    readonly_fields = [
        'test_id', 'created_at', 'created_by',
        'completed_date'
    ]
    date_hierarchy = 'test_date'
    
    fieldsets = (
        ('Test Information', {
            'fields': (
                'test_id', 'patient', 'consultation',
                'test_name', 'status'
            )
        }),
        ('Test Details', {
            'fields': (
                'normal_range', 'result', 'result_value',
                'is_abnormal', 'notes'
            )
        }),
        ('Dates', {
            'fields': (
                'test_date', 'completed_date'
            )
        }),
        ('Charges', {
            'fields': ('fee',)
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def patient_link(self, obj):
        return format_html(
            '<a href="/admin/reception/patient/{}/">{}</a>',
            obj.patient.id, obj.patient.name
        )
    patient_link.short_description = 'Patient'
    
    def get_readonly_fields(self, request, obj=None):
        if obj and obj.status == 'COMPLETED':  # If test is completed
            return self.readonly_fields + [
                'patient', 'consultation', 'test_name',
                'normal_range', 'test_date', 'fee'
            ]
        return self.readonly_fields
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        
        # Check if result is outside normal range
        if obj.result_value and obj.normal_range:
            try:
                value = float(obj.result_value)
                min_val, max_val = map(float, obj.normal_range.split('-'))
                obj.is_abnormal = value < min_val or value > max_val
            except (ValueError, AttributeError):
                pass
        
        obj.save()
    
    def has_delete_permission(self, request, obj=None):
        if obj and obj.status == 'COMPLETED':
            return False  # Prevent deletion of completed tests
        return True
