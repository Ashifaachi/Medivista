from django.contrib import messages
from django.shortcuts import redirect

from .modules import MODULE_BY_KEY, OPEN_URL_NAMES, allowed_modules


class ModuleAccessMiddleware:
    """Blocks signed-in users from opening modules their role does not cover.

    Anonymous users are left to @login_required / LoginRequiredMixin, which send
    them to the login page.
    """

    def __init__(self, get_response):
        self.get_response = get_response

    def __call__(self, request):
        return self.get_response(request)

    def process_view(self, request, view_func, view_args, view_kwargs):
        match = request.resolver_match
        if match is None or not request.user.is_authenticated:
            return None
        namespace = match.namespace
        if namespace not in MODULE_BY_KEY or match.view_name in OPEN_URL_NAMES:
            return None
        if namespace in allowed_modules(request.user):
            return None
        messages.error(request, f"You don't have access to {MODULE_BY_KEY[namespace]['title']}.")
        return redirect('home')
