from django.contrib import admin
from django.utils.html import format_html
from .models import XRayTest, XRayResult, XRayImage

class XRayImageInline(admin.TabularInline):
    model = XRayImage
    extra = 0
    fields = ['image', 'description']
    readonly_fields = ['created_at']

class XRayResultInline(admin.StackedInline):
    model = XRayResult
    extra = 0
    fields = ['findings', 'impression', 'radiologist_comment', 'is_critical']
    readonly_fields = ['created_at', 'created_by']
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of X-ray results

@admin.register(XRayTest)
class XRayTestAdmin(admin.ModelAdmin):
    list_display = [
        'test_id', 'patient_link', 'doctor_link', 
        'test_type', 'test_date', 'status'
    ]
    list_filter = ['status', 'test_type', 'test_date']
    search_fields = [
        'test_id', 'patient__name', 
        'patient__patient_id', 'specific_test'
    ]
    readonly_fields = [
        'test_id', 'created_at', 'created_by',
        'completed_date'
    ]
    date_hierarchy = 'test_date'
    inlines = [XRayResultInline, XRayImageInline]
    
    fieldsets = (
        ('Test Information', {
            'fields': (
                'test_id', 'patient', 'consultation',
                'doctor', 'status'
            )
        }),
        ('X-Ray Details', {
            'fields': (
                'test_type', 'specific_test',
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
        if obj and obj.status == 'COMPLETED':  # If X-ray is completed
            return self.readonly_fields + [
                'patient', 'consultation', 'doctor',
                'test_type', 'specific_test', 'test_date', 'fee'
            ]
        return self.readonly_fields
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(XRayResult)
class XRayResultAdmin(admin.ModelAdmin):
    list_display = [
        'xray', 'get_patient', 'is_critical',
        'created_at', 'created_by'
    ]
    list_filter = ['is_critical', 'created_at']
    search_fields = [
        'xray__test_id', 'xray__patient__name',
        'findings', 'impression'
    ]
    readonly_fields = ['created_at', 'created_by']
    
    fieldsets = (
        ('Result Details', {
            'fields': (
                'xray', 'findings', 'impression',
                'radiologist_comment', 'is_critical'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_patient(self, obj):
        return obj.xray.patient.name
    get_patient.short_description = 'Patient'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of X-ray results
