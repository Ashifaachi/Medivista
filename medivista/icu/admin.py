from django.contrib import admin
from django.utils.html import format_html
from .models import ICUAdmission, Treatment, VitalSign

class VitalSignInline(admin.TabularInline):
    model = VitalSign
    extra = 0
    readonly_fields = ['created_at']
    fields = ['timestamp', 'blood_pressure', 'heart_rate', 'respiratory_rate', 
             'temperature', 'oxygen_saturation', 'gcs_score', 'notes', 'recorded_by']

class TreatmentInline(admin.TabularInline):
    model = Treatment
    extra = 0
    readonly_fields = ['created_at', 'created_by']
    fields = ['treatment_plan', 'instructions', 'created_at', 'created_by']
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of treatment records

@admin.register(ICUAdmission)
class ICUAdmissionAdmin(admin.ModelAdmin):
    list_display = ('patient', 'doctor', 'room', 'admission_date', 'ventilator_status', 'severity_level', 'status')
    list_filter = ('status', 'ventilator_status', 'severity_level', 'admission_date')
    search_fields = ('patient__first_name', 'patient__last_name', 'doctor__user__first_name')
    date_hierarchy = 'admission_date'
    inlines = [VitalSignInline, TreatmentInline]
    
    fieldsets = (
        ('Admission Details', {
            'fields': (
                'admission_id', 'patient', 'doctor',
                'room_number', 'reason', 'status'
            )
        }),
        ('Dates', {
            'fields': (
                'admission_date', 'discharge_date'
            )
        }),
        ('Critical Care', {
            'fields': (
                'is_critical', 'ventilator_support',
                'oxygen_support'
            ),
            'classes': ('wide',)
        }),
        ('Charges', {
            'fields': (
                'daily_charge', 'days_admitted', 'total_charges'
            )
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
    
    def days_admitted(self, obj):
        return obj.get_days_admitted()
    days_admitted.short_description = 'Days Admitted'
    
    def total_charges(self, obj):
        return obj.calculate_charges()
    total_charges.short_description = 'Total Charges'
    
    def get_readonly_fields(self, request, obj=None):
        if obj and obj.status == 'DISCHARGED':  # If patient is discharged
            return self.readonly_fields + [
                'patient', 'doctor', 'room_number',
                'admission_date', 'discharge_date', 'status'
            ]
        return self.readonly_fields
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()

@admin.register(Treatment)
class TreatmentAdmin(admin.ModelAdmin):
    list_display = ('icu_admission', 'treatment_type', 'doctor', 'start_date', 'is_emergency', 'cost')
    list_filter = ('treatment_type', 'is_emergency', 'start_date')
    search_fields = ('icu_admission__patient__first_name', 'description')
    date_hierarchy = 'start_date'
    
    fieldsets = (
        ('Treatment Details', {
            'fields': (
                'admission', 'treatment_plan', 'instructions'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_patient(self, obj):
        return obj.admission.patient.name
    get_patient.short_description = 'Patient'
    
    def treatment_summary(self, obj):
        return obj.treatment_plan[:50] + '...' if len(obj.treatment_plan) > 50 else obj.treatment_plan
    treatment_summary.short_description = 'Treatment Summary'
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of treatment records

@admin.register(VitalSign)
class VitalSignAdmin(admin.ModelAdmin):
    list_display = ('icu_admission', 'timestamp', 'blood_pressure', 'heart_rate', 
                   'oxygen_saturation', 'gcs_score')
    list_filter = ('timestamp', 'recorded_by')
    search_fields = ('icu_admission__patient__first_name',)
    date_hierarchy = 'timestamp'
