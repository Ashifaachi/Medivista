from .modules import MODULE_BY_KEY, MODULES, allowed_modules


def navigation(request):
    """Sidebar data: the modules this user may open and the current module."""
    match = getattr(request, 'resolver_match', None)
    namespace = match.namespace if match else ''
    keys = allowed_modules(request.user) if hasattr(request, 'user') else []
    return {
        'nav_modules': [m for m in MODULES if m['key'] in keys],
        'current_module': MODULE_BY_KEY.get(namespace),
        'current_view': match.view_name if match else '',
        'hospital_name': 'MediVista Hospital',
        'referer': request.META.get('HTTP_REFERER', ''),
    }
