from django.contrib import admin
from django.utils.html import format_html
from .models import Patient, Token, Appointment

@admin.register(Patient)
class PatientAdmin(admin.ModelAdmin):
    list_display = [
        'patient_id', 'name', 'age', 'gender', 
        'phone', 'blood_group', 'is_active'
    ]
    list_filter = ['gender', 'blood_group', 'is_active']
    search_fields = [
        'patient_id', 'name', 'phone', 
        'emergency_contact'
    ]
    readonly_fields = ['patient_id', 'created_at', 'created_by']
    
    fieldsets = (
        ('Basic Information', {
            'fields': (
                'patient_id', 'name', 'age', 'gender',
                'blood_group', 'is_active'
            )
        }),
        ('Contact Details', {
            'fields': (
                'phone', 'emergency_contact', 'address'
            )
        }),
        ('Medical Information', {
            'fields': (
                'medical_history', 'allergies'
            ),
            'classes': ('collapse',)
        }),
        ('Audit', {
            'fields': ('registration_date', 'created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(Token)
class TokenAdmin(admin.ModelAdmin):
    list_display = [
        'token_number', 'patient_link', 'doctor_link',
        'department', 'date', 'status'
    ]
    list_filter = ['status', 'date', 'department', 'doctor']
    search_fields = [
        'token_number', 'patient__name',
        'patient__patient_id'
    ]
    readonly_fields = ['created_at', 'created_by']
    date_hierarchy = 'date'
    
    fieldsets = (
        ('Token Details', {
            'fields': (
                'token_number', 'patient', 'doctor',
                'department', 'status'
            )
        }),
        ('Priority Settings', {
            'fields': (
                'priority', 'is_follow_up'
            )
        }),
        ('Audit', {
            'fields': ('date', 'created_at', 'created_by'),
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
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(Appointment)
class AppointmentAdmin(admin.ModelAdmin):
    list_display = [
        'patient_link', 'doctor_link', 'date',
        'time_slot', 'status'
    ]
    list_filter = ['status', 'date', 'doctor', 'time_slot']
    search_fields = [
        'patient__name', 'patient__patient_id',
        'doctor__user__first_name'
    ]
    readonly_fields = ['created_at', 'created_by']
    date_hierarchy = 'date'
    
    fieldsets = (
        ('Appointment Details', {
            'fields': (
                'patient', 'doctor', 'date',
                'time_slot', 'status'
            )
        }),
        ('Additional Information', {
            'fields': ('reason',)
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
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
