"""Module registry: navigation, colours and role-based access for every department.

Each entry drives the sidebar (core/layout.html) and the access check in
core.middleware.ModuleAccessMiddleware. The key is the URL namespace of the app.
"""

MODULES = [
    {
        'key': 'reception', 'title': 'Reception', 'icon': 'fa-concierge-bell', 'color': '#0d6efd',
        'links': [
            ('Dashboard', 'reception:dashboard', 'fa-gauge'),
            ('Patients', 'reception:patient_list', 'fa-users'),
            ('Register Patient', 'reception:register_patient', 'fa-user-plus'),
            ('Tokens', 'reception:token_list', 'fa-ticket'),
            ('Generate Token', 'reception:generate_token', 'fa-plus-circle'),
            ('Appointments', 'reception:appointment_list', 'fa-calendar-check'),
            ('New Appointment', 'reception:new_appointment', 'fa-calendar-plus'),
        ],
    },
    {
        'key': 'op', 'title': 'Out Patient', 'icon': 'fa-stethoscope', 'color': '#6610f2',
        'links': [
            ('Dashboard', 'op:dashboard', 'fa-gauge'),
            ('OP Queue', 'op:queue', 'fa-list-ol'),
            ('Consultations', 'op:consultation_list', 'fa-notes-medical'),
            ('Departments', 'op:department_list', 'fa-building'),
        ],
    },
    {
        'key': 'docter', 'title': 'Doctor', 'icon': 'fa-user-doctor', 'color': '#0dcaf0',
        'links': [
            ('Dashboard', 'docter:dashboard', 'fa-gauge'),
            ('Patient Queue', 'docter:patient_queue', 'fa-users-line'),
            ('Consultations', 'docter:consultation_list', 'fa-notes-medical'),
            ('Appointments', 'docter:appointment_list', 'fa-calendar-check'),
            ('My Schedule', 'docter:doctor_schedule', 'fa-clock'),
            ('Reports', 'docter:report', 'fa-chart-line'),
        ],
    },
    {
        'key': 'lab', 'title': 'Laboratory', 'icon': 'fa-flask', 'color': '#198754',
        'links': [
            ('Dashboard', 'lab:dashboard', 'fa-gauge'),
            ('Tests', 'lab:test_list', 'fa-vials'),
            ('New Test', 'lab:new_test', 'fa-plus-circle'),
            ('Samples', 'lab:sample_list', 'fa-vial'),
            ('Daily Report', 'lab:daily_report', 'fa-calendar-day'),
            ('Monthly Report', 'lab:monthly_report', 'fa-calendar-alt'),
        ],
    },
    {
        'key': 'x_ray', 'title': 'X-Ray', 'icon': 'fa-x-ray', 'color': '#495057',
        'links': [
            ('Dashboard', 'x_ray:dashboard', 'fa-gauge'),
            ('X-Ray Tests', 'x_ray:xray_list', 'fa-list'),
            ('New X-Ray', 'x_ray:new_xray', 'fa-plus-circle'),
            ('Daily Report', 'x_ray:daily_report', 'fa-calendar-day'),
            ('Monthly Report', 'x_ray:monthly_report', 'fa-calendar-alt'),
        ],
    },
    {
        'key': 'scaning', 'title': 'Scanning', 'icon': 'fa-circle-radiation', 'color': '#d63384',
        'links': [
            ('Dashboard', 'scaning:dashboard', 'fa-gauge'),
            ('Scans', 'scaning:scan_list', 'fa-list'),
            ('New Scan', 'scaning:new_scan', 'fa-plus-circle'),
            ('Daily Report', 'scaning:daily_report', 'fa-calendar-day'),
            ('Monthly Report', 'scaning:monthly_report', 'fa-calendar-alt'),
        ],
    },
    {
        'key': 'pharmacy', 'title': 'Pharmacy', 'icon': 'fa-prescription-bottle-medical', 'color': '#fd7e14',
        'links': [
            ('Dashboard', 'pharmacy:dashboard', 'fa-gauge'),
            ('Prescriptions', 'pharmacy:prescription_list', 'fa-prescription'),
            ('New Sale', 'pharmacy:create_sale', 'fa-cash-register'),
            ('Sales', 'pharmacy:sale_list', 'fa-receipt'),
            ('Returns', 'pharmacy:return_list', 'fa-rotate-left'),
            ('Medicines', 'pharmacy:medicine_list', 'fa-pills'),
            ('Categories', 'pharmacy:category_list', 'fa-tags'),
            ('Stock', 'pharmacy:stock_list', 'fa-boxes-stacked'),
            ('Low Stock', 'pharmacy:low_stock', 'fa-triangle-exclamation'),
            ('Expiring', 'pharmacy:expiring_stock', 'fa-hourglass-end'),
            ('Sales Report', 'pharmacy:sales_report', 'fa-chart-bar'),
        ],
    },
    {
        'key': 'admit', 'title': 'Admission', 'icon': 'fa-bed-pulse', 'color': '#20c997',
        'links': [
            ('Dashboard', 'admit:dashboard', 'fa-gauge'),
            ('Admissions', 'admit:admission_list', 'fa-list'),
            ('New Admission', 'admit:new_admission', 'fa-plus-circle'),
            ('Bed Status', 'admit:bed_status', 'fa-bed'),
        ],
    },
    {
        'key': 'icu', 'title': 'ICU', 'icon': 'fa-heart-pulse', 'color': '#dc3545',
        'links': [
            ('Dashboard', 'icu:dashboard', 'fa-gauge'),
            ('ICU Admissions', 'icu:admission_list', 'fa-list'),
            ('New ICU Admission', 'icu:new_admission', 'fa-plus-circle'),
            ('Bed Status', 'icu:bed_status', 'fa-bed'),
            ('Occupancy Report', 'icu:occupancy_report', 'fa-chart-pie'),
        ],
    },
    {
        'key': 'accounts', 'title': 'Accounts', 'icon': 'fa-calculator', 'color': '#6f42c1',
        'links': [
            ('Dashboard', 'accounts:dashboard', 'fa-gauge'),
            ('Purchases', 'accounts:purchase_list', 'fa-truck'),
            ('Purchase Entry', 'accounts:purchase_entry', 'fa-plus-circle'),
            ('Purchase Returns', 'accounts:purchase_return_list', 'fa-rotate-left'),
            ('Vendors', 'accounts:vendor_list', 'fa-handshake'),
            ('Ledgers', 'accounts:ledger_list', 'fa-book'),
            ('Transactions', 'accounts:transaction_list', 'fa-money-bill-transfer'),
            ('Expenses', 'accounts:expense_list', 'fa-wallet'),
            ('Income Statement', 'accounts:income_statement', 'fa-file-invoice-dollar'),
            ('Cash Flow', 'accounts:cash_flow', 'fa-money-bill-trend-up'),
            ('Ledger Balances', 'accounts:balance_sheet', 'fa-scale-balanced'),
            ('Purchase Report', 'accounts:purchase_report', 'fa-chart-bar'),
        ],
    },
    {
        'key': 'admin_dashboard', 'title': 'Administration', 'icon': 'fa-hospital', 'color': '#212529',
        'links': [
            ('Dashboard', 'admin_dashboard:dashboard', 'fa-gauge'),
            ('Departments', 'admin_dashboard:department_list', 'fa-building'),
            ('Specializations', 'admin_dashboard:specialization_list', 'fa-award'),
            ('Doctors', 'admin_dashboard:doctor_list', 'fa-user-doctor'),
            ('Staff Roles', 'admin_dashboard:staff_role_list', 'fa-id-badge'),
            ('Staff', 'admin_dashboard:staff_list', 'fa-people-group'),
            ('Room Types', 'admin_dashboard:room_type_list', 'fa-layer-group'),
            ('Rooms', 'admin_dashboard:room_list', 'fa-door-open'),
            ('Expense Categories', 'admin_dashboard:expense_category_list', 'fa-tags'),
            ('Expenses', 'admin_dashboard:expense_list', 'fa-wallet'),
            ('Reports', 'admin_dashboard:report_dashboard', 'fa-chart-pie'),
        ],
    },
]

MODULE_BY_KEY = {m['key']: m for m in MODULES}

# Staff role code -> module keys that role may open. Superusers can open everything.
ROLE_MODULES = {
    'RECEPTIONIST': ['reception', 'op'],
    'NURSE': ['op', 'admit', 'icu'],
    'PHARMACIST': ['pharmacy'],
    'LAB_TECH': ['lab'],
    'RADIOLOGIST': ['x_ray', 'scaning'],
    'ACCOUNTANT': ['accounts', 'pharmacy'],
    'ADMIN': [m['key'] for m in MODULES],
}
DOCTOR_MODULES = ['docter', 'op', 'admit', 'icu', 'lab', 'x_ray', 'scaning']

# Namespaces that every signed-in user may open (login/logout, profile).
OPEN_URL_NAMES = {'admin_dashboard:login', 'admin_dashboard:logout', 'admin_dashboard:profile',
                  'admin_dashboard:profile_edit', 'admin_dashboard:change_password'}


def allowed_modules(user):
    """Return the module keys the given user may open."""
    if not user.is_authenticated:
        return []
    if user.is_superuser:
        return [m['key'] for m in MODULES]
    keys = []
    if hasattr(user, 'doctor'):
        keys += DOCTOR_MODULES
    staff = getattr(user, 'staff', None)
    if staff is not None and staff.is_active:
        keys += ROLE_MODULES.get(staff.role.code, [])
    # keep registry order, drop duplicates
    return [m['key'] for m in MODULES if m['key'] in set(keys)]
