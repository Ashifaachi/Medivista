from django.contrib import admin

from .models import Admission, RoomTransfer, Treatment


class TreatmentInline(admin.TabularInline):
    model = Treatment
    extra = 0


@admin.register(Admission)
class AdmissionAdmin(admin.ModelAdmin):
    list_display = ('id', 'patient', 'doctor', 'room', 'admission_date', 'status')
    list_filter = ('status',)
    search_fields = ('patient__first_name', 'patient__last_name', 'patient__patient_id')
    inlines = [TreatmentInline]


admin.site.register(RoomTransfer)
