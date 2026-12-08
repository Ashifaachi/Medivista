import datetime
from decimal import Decimal

from django import template
from django.urls import reverse, NoReverseMatch
from django.utils import timezone
from django.utils.html import format_html

register = template.Library()

STATUS_COLOURS = {
    'WAITING': 'warning', 'PENDING': 'warning', 'SCHEDULED': 'info', 'CONFIRMED': 'primary',
    'IN_PROGRESS': 'info', 'SAMPLE_COLLECTED': 'info', 'VITALS': 'info',
    'COMPLETED': 'success', 'DISPENSED': 'success', 'DISCHARGED': 'success', 'PAID': 'success',
    'ADMITTED': 'primary', 'TRANSFERRED': 'secondary', 'REFERRED': 'secondary',
    'CANCELLED': 'danger', 'NO_SHOW': 'dark', 'EXPIRED': 'dark',
    'CRITICAL': 'danger', 'SEVERE': 'warning', 'MODERATE': 'info', 'STABLE': 'success',
}


def resolve(obj, path):
    """Follow a dotted attribute path, calling zero-argument methods on the way."""
    value = obj
    for part in path.split('.'):
        if value is None:
            return None
        value = getattr(value, part, None)
        if callable(value) and not hasattr(value, 'all'):
            value = value()
    return value


@register.filter
def status_badge(value, label=None):
    if value in (None, ''):
        return ''
    colour = STATUS_COLOURS.get(str(value).upper(), 'secondary')
    return format_html('<span class="badge bg-{}">{}</span>', colour, label or str(value).replace('_', ' ').title())


@register.filter
def money(value):
    if value in (None, ''):
        return '₹0.00'
    try:
        return f'₹{Decimal(value):,.2f}'
    except Exception:
        return value


@register.simple_tag
def cell(obj, path):
    """Render one table cell for core/list.html."""
    parts = path.split('.')
    parent = resolve(obj, '.'.join(parts[:-1])) if len(parts) > 1 else obj
    last = parts[-1]
    if parent is None:
        return '—'
    raw = getattr(parent, last, None)
    display = getattr(parent, f'get_{last}_display', None)
    if last.endswith('status') or last in ('severity_level',):
        return status_badge(raw, display() if callable(display) else None)
    if callable(display):
        return display()
    if callable(raw) and not hasattr(raw, 'all'):
        raw = raw()
    if isinstance(raw, bool):
        return format_html('<span class="badge bg-{}">{}</span>', 'success' if raw else 'secondary', 'Yes' if raw else 'No')
    if isinstance(raw, datetime.datetime):
        return timezone.localtime(raw).strftime('%d %b %Y, %I:%M %p') if timezone.is_aware(raw) else raw.strftime('%d %b %Y, %I:%M %p')
    if isinstance(raw, datetime.date):
        return raw.strftime('%d %b %Y')
    if isinstance(raw, Decimal) and any(k in last for k in ('amount', 'fee', 'price', 'charge', 'total', 'cost', 'salary', 'balance', 'mrp', 'debit', 'credit')):
        return money(raw)
    if raw is None or raw == '':
        return '—'
    return raw


@register.simple_tag
def obj_url(url_name, obj):
    try:
        return reverse(url_name, args=[obj.pk])
    except NoReverseMatch:
        return '#'


@register.filter
def get_item(mapping, key):
    try:
        return mapping.get(key)
    except AttributeError:
        return None
