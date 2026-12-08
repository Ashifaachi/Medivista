from django.contrib import admin

from .models import Consultation, PrescribedMedicine, Prescription, ReferralOrder, VitalSigns


class PrescribedMedicineInline(admin.TabularInline):
    model = PrescribedMedicine
    extra = 0


class ReferralOrderInline(admin.TabularInline):
    model = ReferralOrder
    extra = 0


@admin.register(VitalSigns)
class VitalSignsAdmin(admin.ModelAdmin):
    list_display = ('patient', 'date', 'blood_pressure', 'pulse_rate', 'temperature', 'oxygen_saturation')
    search_fields = ('patient__first_name', 'patient__patient_id')


@admin.register(Consultation)
class ConsultationAdmin(admin.ModelAdmin):
    list_display = ('id', 'patient', 'doctor', 'consultation_date', 'status')
    list_filter = ('status', 'doctor')
    search_fields = ('patient__first_name', 'patient__patient_id')
    inlines = [ReferralOrderInline]


@admin.register(Prescription)
class PrescriptionAdmin(admin.ModelAdmin):
    list_display = ('id', 'consultation', 'date', 'status')
    list_filter = ('status',)
    inlines = [PrescribedMedicineInline]
