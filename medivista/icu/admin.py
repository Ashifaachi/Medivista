from django.contrib import admin

from .models import ICUAdmission, Treatment, VitalSign


class VitalSignInline(admin.TabularInline):
    model = VitalSign
    extra = 0


class TreatmentInline(admin.TabularInline):
    model = Treatment
    extra = 0


@admin.register(ICUAdmission)
class ICUAdmissionAdmin(admin.ModelAdmin):
    list_display = ('id', 'patient', 'doctor', 'room', 'admission_date', 'severity_level', 'ventilator_status', 'status')
    list_filter = ('status', 'severity_level', 'ventilator_status')
    search_fields = ('patient__first_name', 'patient__last_name', 'patient__patient_id')
    inlines = [VitalSignInline, TreatmentInline]
