from django.contrib import admin

from .models import XRayImage, XRayResult, XRayTest


class XRayImageInline(admin.TabularInline):
    model = XRayImage
    extra = 0


@admin.register(XRayTest)
class XRayTestAdmin(admin.ModelAdmin):
    list_display = ('test_type', 'body_part', 'patient', 'ordered_date', 'status', 'is_urgent')
    list_filter = ('status', 'is_urgent')
    search_fields = ('test_type', 'body_part', 'patient__first_name', 'patient__patient_id')


@admin.register(XRayResult)
class XRayResultAdmin(admin.ModelAdmin):
    list_display = ('test', 'technician', 'created_at', 'is_critical')
    inlines = [XRayImageInline]
