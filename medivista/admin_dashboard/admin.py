from django.contrib import admin
from .models import (
    Department, Doctor, Staff, Room, Expense,
    Specialization, StaffRole, RoomType, ExpenseCategory,
    DoctorSchedule, DoctorAvailability, DoctorRating,
    DoctorReview, DoctorProfile
)

@admin.register(Doctor)
class DoctorAdmin(admin.ModelAdmin):
    list_display = ('doctor_id', 'user', 'department', 'specialization', 'is_active')
    list_filter = ('is_active', 'department', 'specialization')
    search_fields = ('user__username', 'user__first_name', 'user__last_name', 'doctor_id')

@admin.register(Department)
class DepartmentAdmin(admin.ModelAdmin):
    list_display = ('name', 'is_active')
    list_filter = ('is_active',)
    search_fields = ('name',)
    readonly_fields = ['created_at']
    
    fieldsets = (
        ('Basic Information', {
            'fields': ('name', 'description', 'is_active')
        }),
        ('Settings', {
            'fields': ('daily_token_limit',)
        }),
        ('Audit', {
            'fields': ('created_at',),
            'classes': ('collapse',)
        })
    )

@admin.register(Staff)
class StaffAdmin(admin.ModelAdmin):
    list_display = ['employee_id', 'get_full_name', 'department', 'role', 'phone', 'is_active']
    list_filter = ['department', 'role', 'is_active']
    search_fields = ['employee_id', 'user__first_name', 'user__last_name', 'phone']
    readonly_fields = ['created_at', 'created_by']
    
    fieldsets = (
        ('Basic Information', {
            'fields': (
                'user', 'employee_id', 'department', 'role',
                'phone', 'address', 'is_active'
            )
        }),
        ('Professional Details', {
            'fields': ('qualification', 'joining_date', 'salary')
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def get_full_name(self, obj):
        return f"{obj.user.first_name} {obj.user.last_name}"
    get_full_name.short_description = 'Name'

@admin.register(Room)
class RoomAdmin(admin.ModelAdmin):
    list_display = ['room_number', 'room_type', 'floor', 'is_occupied', 'daily_charge', 'is_active']
    list_filter = ['room_type', 'floor', 'is_occupied', 'is_active']
    search_fields = ['room_number']
    readonly_fields = ['created_at']
    
    fieldsets = (
        ('Room Information', {
            'fields': (
                'room_number', 'room_type', 'floor',
                'daily_charge', 'is_active'
            )
        }),
        ('Status', {
            'fields': ('is_occupied',)
        }),
        ('Audit', {
            'fields': ('created_at',),
            'classes': ('collapse',)
        })
    )
    
    def get_readonly_fields(self, request, obj=None):
        if obj:  # If this is an existing object
            return self.readonly_fields + ['room_number']  # Room number can't be changed once created
        return self.readonly_fields

@admin.register(Expense)
class ExpenseAdmin(admin.ModelAdmin):
    list_display = ['title', 'category', 'amount', 'date', 'bill_number', 'created_by']
    list_filter = ['category', 'date']
    search_fields = ['title', 'bill_number', 'description']
    date_hierarchy = 'date'
    readonly_fields = ['created_at', 'created_by']
    
    fieldsets = (
        ('Expense Details', {
            'fields': (
                'title', 'category', 'amount',
                'date', 'bill_number', 'description'
            )
        }),
        ('Audit', {
            'fields': ('created_at', 'created_by'),
            'classes': ('collapse',)
        })
    )
    
    def save_model(self, request, obj, form, change):
        if not change:  # If creating new object
            obj.created_by = request.user
        obj.save()
