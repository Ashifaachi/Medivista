from django.contrib import admin
from django.utils.html import format_html
from .models import Admission, Treatment

class TreatmentInline(admin.TabularInline):
    model = Treatment
    extra = 0
    readonly_fields = ['created_at', 'created_by']
    fields = ['treatment_plan', 'instructions', 'created_at', 'created_by']
    
    def has_delete_permission(self, request, obj=None):
        return False  # Prevent deletion of treatment records

@admin.register(Admission)
class AdmissionAdmin(admin.ModelAdmin):
    list_display = ('patient', 'doctor', 'room', 'admission_date', 'status')
    list_filter = ('status', 'admission_date')
    search_fields = ('patient__first_name', 'patient__last_name', 'doctor__user__first_name')
    date_hierarchy = 'admission_date'

@admin.register(Treatment)
class TreatmentAdmin(admin.ModelAdmin):
    list_display = ('admission', 'treatment_type', 'doctor', 'start_date', 'cost')
    list_filter = ('treatment_type', 'start_date')
    search_fields = ('admission__patient__first_name', 'description')
    date_hierarchy = 'start_date'
