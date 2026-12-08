from django.contrib import admin

from .models import Appointment, Patient, Token


@admin.register(Patient)
class PatientAdmin(admin.ModelAdmin):
    list_display = ('patient_id', 'name', 'gender', 'phone', 'blood_group', 'registration_date', 'is_active')
    list_filter = ('gender', 'blood_group', 'is_active')
    search_fields = ('patient_id', 'first_name', 'last_name', 'phone')


@admin.register(Token)
class TokenAdmin(admin.ModelAdmin):
    list_display = ('token_number', 'date', 'department', 'patient', 'doctor', 'status', 'fee')
    list_filter = ('date', 'department', 'status')
    search_fields = ('patient__first_name', 'patient__patient_id')


@admin.register(Appointment)
class AppointmentAdmin(admin.ModelAdmin):
    list_display = ('patient', 'doctor', 'appointment_date', 'appointment_time', 'status')
    list_filter = ('status', 'appointment_date', 'doctor')
    search_fields = ('patient__first_name', 'patient__patient_id')
