"""
URL configuration for medivista project.

The `urlpatterns` list routes URLs to views. For more information please see:
    https://docs.djangoproject.com/en/5.1/topics/http/urls/
Examples:
Function views
    1. Add an import:  from my_app import views
    2. Add a URL to urlpatterns:  path('', views.home, name='home')
Class-based views
    1. Add an import:  from other_app.views import Home
    2. Add a URL to urlpatterns:  path('', Home.as_view(), name='home')
Including another URLconf
    1. Import the include() function: from django.urls import include, path
    2. Add a URL to urlpatterns:  path('blog/', include('blog.urls'))
"""
from django.contrib import admin
from django.urls import path, include
from django.conf import settings
from django.conf.urls.static import static
from django.shortcuts import redirect

def redirect_to_login(request):
    return redirect('admin_dashboard:login')

urlpatterns = [
    # Root redirect to login
    path('', redirect_to_login, name='home'),
    
    # Django admin
    path('admin/', admin.site.urls),
    
    # App URLs
    path('', include('admin_dashboard.urls')),  # Admin dashboard at root level
    path('reception/', include('reception.urls')),
    path('doctor/', include('docter.urls')),
    # path('nurse/', include('nurse.urls')),  # Comment out or remove this line since nurse app doesn't exist
    path('pharmacy/', include('pharmacy.urls')),
    path('laboratory/', include('laboratory.urls')),
    path('radiology/', include('radiology.urls')),
    path('billing/', include('billing.urls')),
    path('patient/', include('patient.urls')),
    path('appointment/', include('appointment.urls')),
]

# Serve media files in development
if settings.DEBUG:
    urlpatterns += static(settings.MEDIA_URL, document_root=settings.MEDIA_ROOT)
    urlpatterns += static(settings.STATIC_URL, document_root=settings.STATIC_ROOT)

# Custom admin site settings
admin.site.site_header = 'MediVista Administration'
admin.site.site_title = 'MediVista Admin Portal'
admin.site.index_title = 'Welcome to MediVista Administration'
