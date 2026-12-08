from django.urls import path

from . import views

app_name = 'admin_dashboard'


def crud_urls(prefix, name):
    return [
        path(f'{prefix}/', getattr(views, f'{name}_list'), name=f'{name}_list'),
        path(f'{prefix}/create/', getattr(views, f'{name}_create'), name=f'{name}_create'),
        path(f'{prefix}/<int:pk>/edit/', getattr(views, f'{name}_edit'), name=f'{name}_edit'),
        path(f'{prefix}/<int:pk>/delete/', getattr(views, f'{name}_delete'), name=f'{name}_delete'),
    ]


urlpatterns = [
    # Authentication
    path('', views.login_view, name='login'),
    path('logout/', views.logout_view, name='logout'),

    # Dashboard & reports
    path('dashboard/', views.dashboard, name='dashboard'),
    path('reports/', views.report_dashboard, name='report_dashboard'),

    # Profile
    path('profile/', views.profile_view, name='profile'),
    path('profile/edit/', views.profile_edit, name='profile_edit'),
    path('profile/change-password/', views.change_password, name='change_password'),

    # JSON helpers
    path('api/department-staff/<int:dept_id>/', views.get_department_staff, name='api_department_staff'),
    path('api/room-availability/', views.check_room_availability, name='api_room_availability'),
]

urlpatterns += crud_urls('departments', 'department')
urlpatterns += crud_urls('specializations', 'specialization')
urlpatterns += crud_urls('doctors', 'doctor')
urlpatterns += crud_urls('roles', 'staff_role')
urlpatterns += crud_urls('staff', 'staff')
urlpatterns += crud_urls('room-types', 'room_type')
urlpatterns += crud_urls('rooms', 'room')
urlpatterns += crud_urls('expense-categories', 'expense_category')
urlpatterns += crud_urls('expenses', 'expense')
