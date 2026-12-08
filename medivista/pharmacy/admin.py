from django.contrib import admin

from .models import Medicine, MedicineBatch, MedicineCategory, Sale, SaleItem, SaleReturn, SaleReturnItem


class BatchInline(admin.TabularInline):
    model = MedicineBatch
    extra = 0


class SaleItemInline(admin.TabularInline):
    model = SaleItem
    extra = 0


class SaleReturnItemInline(admin.TabularInline):
    model = SaleReturnItem
    extra = 0


@admin.register(Medicine)
class MedicineAdmin(admin.ModelAdmin):
    list_display = ('name', 'strength', 'medicine_form', 'category', 'total_stock', 'reorder_level', 'is_active')
    list_filter = ('category', 'medicine_form', 'is_active')
    search_fields = ('name', 'manufacturer')
    inlines = [BatchInline]


@admin.register(MedicineBatch)
class MedicineBatchAdmin(admin.ModelAdmin):
    list_display = ('medicine', 'batch_number', 'expiry_date', 'current_stock', 'mrp', 'is_active')
    list_filter = ('is_active',)
    search_fields = ('medicine__name', 'batch_number')


@admin.register(Sale)
class SaleAdmin(admin.ModelAdmin):
    list_display = ('bill_number', 'date', 'buyer', 'net_amount', 'paid_amount', 'payment_type')
    list_filter = ('payment_type',)
    search_fields = ('bill_number', 'patient__first_name', 'customer_name')
    inlines = [SaleItemInline]


@admin.register(SaleReturn)
class SaleReturnAdmin(admin.ModelAdmin):
    list_display = ('return_number', 'sale', 'date', 'total_amount')
    inlines = [SaleReturnItemInline]


admin.site.register(MedicineCategory, list_display=('name', 'is_active'))
