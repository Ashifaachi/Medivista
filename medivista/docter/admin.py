from django.contrib import admin
from django.utils.html import format_html
from .models import (
    VitalSigns, Consultation, Prescription,
    PrescribedMedicine, ReferralOrder
)

class PrescribedMedicineInline(admin.TabularInline):
    model = PrescribedMedicine
    extra = 0
    fields = ['medicine', 'dosage', 'frequency', 'duration']

class ReferralOrderInline(admin.TabularInline):
    model = ReferralOrder
    extra = 0
    fields = ['referral_type', 'referral_notes', 'is_completed', 'completed_date']
    readonly_fields = ['completed_date']

@admin.register(VitalSigns)
class VitalSignsAdmin(admin.ModelAdmin):
    list_display = ('patient', 'date', 'blood_pressure', 'pulse_rate', 'temperature')
    list_filter = ('date',)
    search_fields = ('patient__name',)

@admin.register(Consultation)
class ConsultationAdmin(admin.ModelAdmin):
    list_display = ('token_number', 'patient', 'doctor', 'consultation_date', 'status')
    list_filter = ('status', 'consultation_date', 'doctor')
    search_fields = ('patient__name', 'token_number')
    inlines = [ReferralOrderInline]

@admin.register(Prescription)
class PrescriptionAdmin(admin.ModelAdmin):
    list_display = ('consultation', 'date', 'created_by')
    list_filter = ('date',)
    search_fields = ('consultation__patient__name',)
    inlines = [PrescribedMedicineInline]
