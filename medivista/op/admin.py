from django.contrib import admin
from django.utils.html import format_html
from .models import (
    OPDepartment, OPConsultation, VitalSigns, 
    Diagnosis, Treatment, Prescription, PrescribedMedicine
)

class PrescribedMedicineInline(admin.TabularInline):
    model = PrescribedMedicine
    extra = 0
    fields = ['medicine', 'dosage', 'frequency', 'duration']

@admin.register(OPDepartment)
class OPDepartmentAdmin(admin.ModelAdmin):
    list_display = ['name', 'description', 'is_active', 'daily_token_limit']
    list_filter = ['is_active']
    search_fields = ['name']
    readonly_fields = ['created_at']
    
    fieldsets = (
        ('Basic Information', {
            'fields': ('name', 'description', 'is_active')
        }),
        ('Settings', {
            'fields': ('daily_token_limit',)
        }),
        ('Audit', {
            'fields': ('created_at',),
            'classes': ('collapse',)
        })
    )

@admin.register(OPConsultation)
class OPConsultationAdmin(admin.ModelAdmin):
    list_display = [
        'consultation_id', 'patient_link', 'doctor_link',
        'consultation_date', 'status', 'has_prescription'
    ]
    list_filter = ['status', 'consultation_date', 'doctor']
    search_fields = [
        'consultation_id', 'patient__name',
        'patient__patient_id'
    ]
    readonly_fields = ['consultation_id', 'created_at']
    inlines = [PrescribedMedicineInline]
    date_hierarchy = 'consultation_date'
    
    fieldsets = (
        ('Consultation Details', {
            'fields': (
                'consultation_id', 'patient', 'doctor',
                'token_number', 'vital_signs', 'status'
            )
        }),
        ('Medical Details', {
            'fields': (
                'symptoms', 'diagnosis', 'notes'
            )
        }),
        ('Charges', {
            'fields': ('fee',)
        }),
        ('Audit', {
            'fields': ('consultation_date', 'created_at'),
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
    
    def has_prescription(self, obj):
        return hasattr(obj, 'prescription')
    has_prescription.boolean = True
    has_prescription.short_description = 'Prescription'

@admin.register(VitalSigns)
class VitalSignsAdmin(admin.ModelAdmin):
    list_display = [
        'patient', 'date', 'blood_pressure', 'pulse_rate',
        'temperature', 'is_critical', 'recorded_by'
    ]
    list_filter = ['date', 'is_critical']
    search_fields = ['patient__name', 'patient__patient_id']
    readonly_fields = ['created_at', 'recorded_by']
    
    fieldsets = (
        ('Patient Information', {
            'fields': ('patient',)
        }),
        ('Vital Signs', {
            'fields': (
                'blood_pressure', 'pulse_rate', 'temperature',
                'respiratory_rate', 'height', 'weight', 'is_critical'
            )
        }),
        ('Notes', {
            'fields': ('notes',)
        }),
        ('Audit', {
            'fields': ('date', 'recorded_by', 'created_at'),
            'classes': ('collapse',)
        })
    )
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.recorded_by = request.user
        
        # Check if vitals are critical
        if (
            obj.temperature > 39 or
            obj.pulse_rate > 120 or
            obj.respiratory_rate > 30
        ):
            obj.is_critical = True
        
        obj.save()

@admin.register(Prescription)
class PrescriptionAdmin(admin.ModelAdmin):
    list_display = [
        'get_patient', 'get_doctor', 'created_at', 'created_by'
    ]
    list_filter = ['created_at', 'consultation__doctor']
    search_fields = [
        'consultation__patient__name',
        'consultation__consultation_id'
    ]
    readonly_fields = ['created_at', 'created_by']
    inlines = [PrescribedMedicineInline]
    
    fieldsets = (
        ('Prescription Details', {
            'fields': (
                'consultation', 'instructions'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_patient(self, obj):
        return obj.consultation.patient.name
    get_patient.short_description = 'Patient'
    
    def get_doctor(self, obj):
        return f"{obj.consultation.doctor.user.first_name} {obj.consultation.doctor.user.last_name}"
    get_doctor.short_description = 'Doctor'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
