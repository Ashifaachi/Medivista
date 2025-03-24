from django.contrib import admin
from django.utils.html import format_html
from .models import ScanTest, ScanResult, ScanImage, ScanVideo

class ScanImageInline(admin.TabularInline):
    model = ScanImage
    extra = 0
    fields = ['image', 'description']
    readonly_fields = ['created_at']

class ScanVideoInline(admin.TabularInline):
    model = ScanVideo
    extra = 0
    fields = ['video', 'description']
    readonly_fields = ['created_at']

class ScanResultInline(admin.StackedInline):
    model = ScanResult
    extra = 0
    fields = ['findings', 'impression', 'radiologist_comment', 'is_critical']
    readonly_fields = ['created_at', 'created_by']
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of scan results

@admin.register(ScanTest)
class ScanTestAdmin(admin.ModelAdmin):
    list_display = [
        'test_id', 'patient_link', 'doctor_link', 
        'scan_type', 'test_date', 'status'
    ]
    list_filter = ['status', 'scan_type', 'test_date']
    search_fields = [
        'test_id', 'patient__name', 
        'patient__patient_id', 'specific_test'
    ]
    readonly_fields = [
        'test_id', 'created_at', 'created_by',
        'completed_date'
    ]
    date_hierarchy = 'test_date'
    inlines = [ScanResultInline, ScanImageInline, ScanVideoInline]
    
    fieldsets = (
        ('Test Information', {
            'fields': (
                'test_id', 'patient', 'consultation',
                'doctor', 'status'
            )
        }),
        ('Scan Details', {
            'fields': (
                'scan_type', 'specific_test',
                'notes'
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
    
    def doctor_link(self, obj):
        return format_html(
            '<a href="/admin/docter/doctor/{}/">{} {}',
            obj.doctor.id, obj.doctor.user.first_name, obj.doctor.user.last_name
        )
    doctor_link.short_description = 'Doctor'
    
    def get_readonly_fields(self, request, obj=None):
        if obj and obj.status == 'COMPLETED':  # If scan is completed
            return self.readonly_fields + [
                'patient', 'consultation', 'doctor',
                'scan_type', 'specific_test', 'test_date', 'fee'
            ]
        return self.readonly_fields
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(ScanResult)
class ScanResultAdmin(admin.ModelAdmin):
    list_display = [
        'scan', 'get_patient', 'is_critical',
        'created_at', 'created_by'
    ]
    list_filter = ['is_critical', 'created_at']
    search_fields = [
        'scan__test_id', 'scan__patient__name',
        'findings', 'impression'
    ]
    readonly_fields = ['created_at', 'created_by']
    
    fieldsets = (
        ('Result Details', {
            'fields': (
                'scan', 'findings', 'impression',
                'radiologist_comment', 'is_critical'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_patient(self, obj):
        return obj.scan.patient.name
    get_patient.short_description = 'Patient'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of scan results
