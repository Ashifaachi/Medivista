from django.contrib import admin

from .models import (Department, Doctor, DoctorAvailability, DoctorProfile, DoctorRating, DoctorReview,
                     DoctorSchedule, Expense, ExpenseCategory, Room, RoomType, Specialization, Staff, StaffRole)


@admin.register(Doctor)
class DoctorAdmin(admin.ModelAdmin):
    list_display = ('doctor_id', 'name', 'department', 'specialization', 'consultation_fee', 'is_active')
    list_filter = ('is_active', 'department', 'specialization')
    search_fields = ('doctor_id', 'user__username', 'user__first_name', 'user__last_name')


@admin.register(Staff)
class StaffAdmin(admin.ModelAdmin):
    list_display = ('staff_id', 'full_name', 'department', 'role', 'phone', 'is_active')
    list_filter = ('department', 'role', 'is_active')
    search_fields = ('staff_id', 'user__first_name', 'user__last_name', 'phone')


@admin.register(Room)
class RoomAdmin(admin.ModelAdmin):
    list_display = ('room_number', 'room_type', 'department', 'floor', 'daily_charge', 'is_occupied', 'is_active')
    list_filter = ('room_type', 'department', 'is_occupied', 'is_active')
    search_fields = ('room_number',)


@admin.register(Expense)
class ExpenseAdmin(admin.ModelAdmin):
    list_display = ('title', 'department', 'category', 'amount', 'date')
    list_filter = ('category', 'department', 'date')
    search_fields = ('title', 'bill_number')


for model in (Department, Specialization, StaffRole, RoomType, ExpenseCategory):
    admin.site.register(model, list_display=('name', 'is_active'), search_fields=('name',))

for model in (DoctorSchedule, DoctorAvailability, DoctorRating, DoctorReview, DoctorProfile):
    admin.site.register(model)
