"""Helpers for report pages: reading date filters and formatting rows."""
import datetime

from django.utils import timezone

from .templatetags.core_tags import money  # noqa: F401  (re-exported for views)


def parse_date(value, default=None):
    try:
        return datetime.date.fromisoformat(value)
    except (TypeError, ValueError):
        return default


def selected_date(request):
    return parse_date(request.GET.get('date'), timezone.localdate())


def selected_month(request):
    """Return (first_day, last_day, 'YYYY-MM') for ?month=YYYY-MM (default: this month)."""
    today = timezone.localdate()
    try:
        year, month = (int(x) for x in request.GET.get('month', '').split('-'))
        first = datetime.date(year, month, 1)
    except ValueError:
        first = today.replace(day=1)
    nxt = (first.replace(day=28) + datetime.timedelta(days=4)).replace(day=1)
    return first, nxt - datetime.timedelta(days=1), first.strftime('%Y-%m')


def date_range(request, days=30):
    end = parse_date(request.GET.get('end'), timezone.localdate())
    start = parse_date(request.GET.get('start'), end - datetime.timedelta(days=days - 1))
    return start, end


def fmt_dt(value):
    if not value:
        return '—'
    if isinstance(value, datetime.datetime):
        return timezone.localtime(value).strftime('%d %b %Y %I:%M %p')
    return value.strftime('%d %b %Y')
