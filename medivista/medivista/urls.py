"""MediVista URL configuration."""
from django.contrib import admin
from django.urls import path, include
from django.conf import settings
from django.conf.urls.static import static

from admin_dashboard import views as admin_views
from core.views import home

urlpatterns = [
    # Role-based landing page and short names used by templates
    path('home/', home, name='home'),
    path('login/', admin_views.login_view, name='login'),
    path('logout/', admin_views.logout_view, name='logout'),

    # Django admin
    path('admin/', admin.site.urls),

    # Admin dashboard lives at the site root (login, dashboard, management pages)
    path('', include('admin_dashboard.urls')),

    # Department modules
    path('reception/', include('reception.urls')),
    path('op/', include('op.urls')),
    path('doctor/', include('docter.urls')),
    path('admit/', include('admit.urls')),
    path('icu/', include('icu.urls')),
    path('pharmacy/', include('pharmacy.urls')),
    path('lab/', include('lab.urls')),
    path('scanning/', include('scaning.urls')),
    path('xray/', include('x_ray.urls')),
    path('accounts/', include('accounts.urls')),
]

if settings.DEBUG:
    urlpatterns += static(settings.MEDIA_URL, document_root=settings.MEDIA_ROOT)

admin.site.site_header = 'MediVista Administration'
admin.site.site_title = 'MediVista Admin Portal'
admin.site.index_title = 'Welcome to MediVista Administration'
