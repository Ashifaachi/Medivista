from django.contrib import admin

from .models import ScanImage, ScanResult, ScanTest, ScanVideo


class ScanImageInline(admin.TabularInline):
    model = ScanImage
    extra = 0


class ScanVideoInline(admin.TabularInline):
    model = ScanVideo
    extra = 0


@admin.register(ScanTest)
class ScanTestAdmin(admin.ModelAdmin):
    list_display = ('scan_type', 'specific_test', 'patient', 'test_date', 'status', 'is_urgent')
    list_filter = ('status', 'scan_type', 'is_urgent')
    search_fields = ('specific_test', 'patient__first_name', 'patient__patient_id')


@admin.register(ScanResult)
class ScanResultAdmin(admin.ModelAdmin):
    list_display = ('scan_test', 'uploaded_by', 'uploaded_at', 'is_critical')
    inlines = [ScanImageInline, ScanVideoInline]
