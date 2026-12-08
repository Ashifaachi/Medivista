"""Shared page classes used by every module.

GenericList / GenericCreate / GenericUpdate / GenericDelete render the shared
templates in templates/core/, so simple CRUD pages need no template of their own.
"""
from django.contrib import messages
from django.contrib.auth.decorators import login_required
from django.contrib.auth.mixins import LoginRequiredMixin, UserPassesTestMixin
from django.db.models import ProtectedError, Q
from django.shortcuts import redirect
from django.urls import reverse_lazy
from django.views.generic import CreateView, DeleteView, ListView, UpdateView

from .modules import MODULE_BY_KEY, allowed_modules


@login_required
def home(request):
    """Send each user to the first module their role can open."""
    keys = allowed_modules(request.user)
    if 'admin_dashboard' in keys:
        return redirect('admin_dashboard:dashboard')
    if hasattr(request.user, 'doctor'):
        return redirect('docter:dashboard')
    if keys:
        return redirect(MODULE_BY_KEY[keys[0]]['links'][0][1])
    messages.warning(request, 'Your account has no department access yet. Ask the administrator to assign a role.')
    return redirect('admin_dashboard:profile')


class AdminRequiredMixin(UserPassesTestMixin):
    def test_func(self):
        return self.request.user.is_superuser


class PageMixin(LoginRequiredMixin):
    page_title = ''
    back_url = None

    def get_page_title(self):
        return self.page_title

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx['page_title'] = self.get_page_title()
        ctx['back_url'] = self.back_url
        return ctx


class GenericList(PageMixin, ListView):
    """Table page. Configure with `columns`, `row_actions`, `header_actions`,
    `search_fields` and an optional `status_field` for a status filter."""
    template_name = 'core/list.html'
    paginate_by = 25
    columns = []            # [(label, 'dotted.path')]
    row_actions = []        # [(label, 'ns:url_name', 'fa-icon', 'btn-outline-primary')]
    header_actions = []     # [(label, 'ns:url_name', 'fa-icon')]
    search_fields = []
    status_field = None
    filter_choices = None   # defaults to the model field's choices

    def get_queryset(self):
        qs = super().get_queryset()
        q = self.request.GET.get('q', '').strip()
        if q and self.search_fields:
            cond = Q()
            for field in self.search_fields:
                cond |= Q(**{f'{field}__icontains': q})
            qs = qs.filter(cond)
        status = self.request.GET.get('status')
        if self.status_field and status:
            qs = qs.filter(**{self.status_field: status})
        return qs

    def get_filter_choices(self):
        if not self.status_field:
            return None
        if self.filter_choices is not None:
            return self.filter_choices
        field = self.model._meta.get_field(self.status_field)
        return field.choices

    def get_context_data(self, **kwargs):
        ctx = super().get_context_data(**kwargs)
        ctx.update({
            'columns': self.columns,
            'row_actions': self.row_actions,
            'header_actions': self.header_actions,
            'searchable': bool(self.search_fields),
            'filter_choices': self.get_filter_choices(),
            'q': self.request.GET.get('q', ''),
            'current_status': self.request.GET.get('status', ''),
        })
        return ctx


class FormPageMixin(PageMixin):
    template_name = 'core/form.html'
    success_message = 'Saved successfully.'
    form_widgets_class = True

    def get_form(self, form_class=None):
        form = super().get_form(form_class)
        style_form(form)
        return form

    def form_valid(self, form):
        obj = form.instance
        if hasattr(obj, 'created_by_id') and not obj.created_by_id:
            obj.created_by = self.request.user
        response = super().form_valid(form)
        messages.success(self.request, self.success_message)
        return response


class GenericCreate(FormPageMixin, CreateView):
    success_message = 'Created successfully.'


class GenericUpdate(FormPageMixin, UpdateView):
    success_message = 'Updated successfully.'


class GenericDelete(PageMixin, DeleteView):
    template_name = 'core/confirm_delete.html'

    def form_valid(self, form):
        try:
            response = super().form_valid(form)
        except ProtectedError:
            messages.error(self.request, f'"{self.object}" is in use by other records and cannot be deleted. Mark it inactive instead.')
            return redirect(self.get_success_url())
        messages.success(self.request, f'"{self.object}" deleted.')
        return response


def style_form(form):
    """Give every widget a Bootstrap class and HTML5 date/time inputs."""
    from django import forms as djforms
    for field in form.fields.values():
        w = field.widget
        if isinstance(w, djforms.DateTimeInput) and not isinstance(w, djforms.SplitDateTimeWidget):
            w.input_type = 'datetime-local'
            w.format = '%Y-%m-%dT%H:%M'
        elif isinstance(w, djforms.DateInput):
            w.input_type = 'date'
            w.format = '%Y-%m-%d'
        elif isinstance(w, djforms.TimeInput):
            w.input_type = 'time'
            w.format = '%H:%M'
        if isinstance(w, djforms.Textarea):
            w.attrs.setdefault('rows', 3)
        if isinstance(w, djforms.CheckboxInput):
            w.attrs['class'] = 'form-check-input'
        elif isinstance(w, (djforms.Select, djforms.SelectMultiple)):
            w.attrs['class'] = 'form-select'
        else:
            w.attrs['class'] = 'form-control'
    return form


def model_form(model, fields, **widgets):
    """Build a styled ModelForm class on the fly."""
    from django import forms as djforms

    meta = type('Meta', (), {'model': model, 'fields': fields, 'widgets': widgets})

    def __init__(self, *args, **kwargs):
        djforms.ModelForm.__init__(self, *args, **kwargs)
        style_form(self)

    return type(f'{model.__name__}Form', (djforms.ModelForm,), {'Meta': meta, '__init__': __init__})


def lazy(name, **kwargs):
    return reverse_lazy(name, kwargs=kwargs or None)
