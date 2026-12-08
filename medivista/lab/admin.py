from django.contrib import admin

from .models import LabTest


@admin.register(LabTest)
class LabTestAdmin(admin.ModelAdmin):
    list_display = ('test_name', 'patient', 'test_date', 'status', 'is_urgent', 'fee')
    list_filter = ('status', 'is_urgent', 'sample_type')
    search_fields = ('test_name', 'patient__first_name', 'patient__patient_id')
