"""End-to-end tests of the main hospital workflows, driven through the real views.

Run with:  python manage.py test
"""
import datetime
from decimal import Decimal

from django.contrib.auth.models import User
from django.core.management import call_command
from django.test import TestCase
from django.urls import reverse
from django.utils import timezone

from accounts.models import MedicinePurchase, Vendor
from admin_dashboard.models import Department, Doctor, Room
from admit.models import Admission
from docter.models import Consultation, Prescription
from icu.models import ICUAdmission
from lab.models import LabTest
from pharmacy.models import Medicine, MedicineBatch, Sale
from reception.models import Patient, Token
from x_ray.models import XRayTest


class SeededTestCase(TestCase):
    @classmethod
    def setUpTestData(cls):
        call_command('seed_demo', stdout=open('nul' if __import__('os').name == 'nt' else '/dev/null', 'w'))

    def login(self, username):
        self.client.force_login(User.objects.get(username=username))


class AccessTests(SeededTestCase):
    def test_login_page_and_redirect(self):
        self.assertEqual(self.client.get('/').status_code, 200)
        resp = self.client.post('/', {'username': 'admin', 'password': 'admin@123'})
        self.assertRedirects(resp, reverse('home'), fetch_redirect_response=False)

    def test_anonymous_user_is_sent_to_login(self):
        resp = self.client.get(reverse('reception:dashboard'))
        self.assertEqual(resp.status_code, 302)
        self.assertIn(reverse('login'), resp['Location'])

    def test_role_access(self):
        self.login('pharmacist')
        self.assertEqual(self.client.get(reverse('pharmacy:dashboard')).status_code, 200)
        self.assertRedirects(self.client.get(reverse('reception:dashboard')), reverse('home'), fetch_redirect_response=False)
        self.assertRedirects(self.client.get(reverse('home')), reverse('pharmacy:dashboard'), fetch_redirect_response=False)

    def test_doctor_lands_on_doctor_dashboard(self):
        self.login('dr.anil')
        self.assertRedirects(self.client.get(reverse('home')), reverse('docter:dashboard'), fetch_redirect_response=False)
        self.assertEqual(self.client.get(reverse('docter:patient_queue')).status_code, 200)
        self.assertNotEqual(self.client.get(reverse('admin_dashboard:doctor_list')).status_code, 200)


class PatientFlowTests(SeededTestCase):
    """Reception -> OP vitals -> doctor -> lab / X-ray -> pharmacy."""

    def test_full_outpatient_visit(self):
        self.login('admin')
        doctor = Doctor.objects.get(user__username='dr.joseph')

        # Reception registers the patient and issues a token
        resp = self.client.post(reverse('reception:register_patient'), {
            'first_name': 'Test', 'last_name': 'Patient', 'date_of_birth': '1990-01-01', 'gender': 'M',
            'blood_group': 'O+', 'phone': '9999999999', 'address': 'Kochi', 'allergies': 'None'})
        patient = Patient.objects.get(first_name='Test')
        self.assertRedirects(resp, reverse('reception:patient_detail', args=[patient.pk]))
        self.assertTrue(patient.patient_id.startswith('PAT'))

        resp = self.client.post(reverse('reception:generate_token'), {
            'patient': patient.pk, 'department': doctor.department_id, 'doctor': doctor.pk, 'fee': '700',
            'priority': 0, 'is_paid': 'on'})
        token = Token.objects.get(patient=patient)
        self.assertRedirects(resp, reverse('reception:print_token', args=[token.pk]))
        self.assertEqual(token.token_number, 1)

        # OP nurse records vitals
        self.client.post(reverse('op:record_vitals', args=[token.pk]), {
            'blood_pressure': '120/80', 'pulse_rate': 72, 'temperature': '98.4', 'weight': '70', 'height': '175'})
        token.refresh_from_db()
        self.assertEqual(token.status, 'VITALS')

        # Doctor consults, prescribes and refers
        self.client.get(reverse('docter:start_consultation', args=[token.pk]))
        consultation = Consultation.objects.get(token=token)
        self.assertIsNotNone(consultation.vital_signs)
        self.client.post(reverse('docter:save_notes', args=[consultation.pk]),
                         {'symptoms': 'Headache', 'diagnosis': 'Migraine', 'notes': ''})
        paracetamol = Medicine.objects.get(name='Paracetamol')
        self.client.post(reverse('docter:add_prescription', args=[consultation.pk]), {
            'medicine': [paracetamol.pk], 'dosage': ['1 tab'], 'frequency': ['1-0-1'], 'duration': ['5 days'],
            'quantity': ['10'], 'item_instructions': [''], 'instructions': 'After food'})
        self.client.post(reverse('docter:add_referral', args=[consultation.pk]),
                         {'referral_type': 'LAB', 'test_name': 'CBC', 'referral_notes': ''})
        self.client.post(reverse('docter:add_referral', args=[consultation.pk]),
                         {'referral_type': 'XRAY', 'test_name': 'Skull AP', 'referral_notes': '', 'is_urgent': 'on'})
        self.client.post(reverse('docter:complete_consultation', args=[consultation.pk]))
        consultation.refresh_from_db()
        token.refresh_from_db()
        self.assertEqual(consultation.status, 'REFERRED')
        self.assertEqual(token.status, 'COMPLETED')

        # Lab enters the result -> referral completed
        lab = LabTest.objects.get(consultation=consultation)
        self.client.post(reverse('lab:collect_sample', args=[lab.pk]), {'sample_type': 'BLOOD'})
        self.client.post(reverse('lab:add_result', args=[lab.pk]), {'result_value': '13.5', 'result': 'Hb normal'})
        lab.refresh_from_db()
        self.assertEqual(lab.status, 'COMPLETED')
        self.assertTrue(lab.referral.is_completed)

        # X-ray report
        xray = XRayTest.objects.get(consultation=consultation)
        self.assertTrue(xray.is_urgent)
        self.client.post(reverse('x_ray:add_result', args=[xray.pk]), {'findings': 'No fracture', 'impression': 'Normal study'})
        xray.refresh_from_db()
        self.assertEqual(xray.status, 'COMPLETED')
        self.assertEqual(self.client.get(reverse('x_ray:print_report', args=[xray.pk])).status_code, 200)

        # Pharmacy dispenses: stock drops by 10, prescription dispensed
        stock_before = paracetamol.total_stock
        rx = Prescription.objects.get(consultation=consultation)
        resp = self.client.post(reverse('pharmacy:process_prescription', args=[rx.pk]), {
            'medicine': [paracetamol.pk], 'quantity': ['10'], 'payment_type': 'CASH', 'discount': '0'})
        sale = Sale.objects.get(prescription=rx)
        self.assertRedirects(resp, reverse('pharmacy:print_bill', args=[sale.pk]))
        rx.refresh_from_db()
        self.assertEqual(rx.status, 'DISPENSED')
        self.assertEqual(paracetamol.total_stock, stock_before - 10)
        self.assertEqual(sale.net_amount, Decimal('20.00'))

        # Patient page shows everything
        page = self.client.get(reverse('reception:patient_detail', args=[patient.pk]))
        self.assertContains(page, 'Migraine')
        self.assertContains(page, 'CBC')


class PharmacyTests(SeededTestCase):
    def test_sale_rejects_more_than_stock(self):
        self.login('pharmacist')
        syrup = Medicine.objects.get(name__startswith='Cough Syrup')
        count = Sale.objects.count()
        self.client.post(reverse('pharmacy:create_sale'), {'medicine': [syrup.pk], 'quantity': [syrup.total_stock + 1],
                                                          'payment_type': 'CASH'})
        self.assertEqual(Sale.objects.count(), count)

    def test_return_restores_stock(self):
        self.login('pharmacist')
        sale = Sale.objects.filter(prescription__isnull=True).first()
        item = sale.items.first()
        batch = item.medicine_batch
        before = batch.current_stock
        self.client.post(reverse('pharmacy:process_return', args=[sale.pk]), {f'qty_{item.pk}': 2, 'reason': 'Unused'})
        batch.refresh_from_db()
        self.assertEqual(batch.current_stock, before + 2)

    def test_purchase_entry_creates_batch(self):
        self.login('accountant')
        med = Medicine.objects.get(name='Ibuprofen')
        vendor = Vendor.objects.first()
        expiry = (timezone.localdate() + datetime.timedelta(days=400)).isoformat()
        self.client.post(reverse('accounts:purchase_entry'), {
            'vendor': vendor.pk, 'invoice_number': 'TEST-INV-1', 'invoice_date': timezone.localdate().isoformat(),
            'medicine': [med.pk], 'batch_number': ['NEWB1'], 'expiry_date': [expiry], 'quantity': ['100'],
            'purchase_price': ['2.00'], 'mrp': ['4.00'], 'gst_percentage': ['12'], 'discount': '0', 'paid_amount': '0'})
        purchase = MedicinePurchase.objects.get(invoice_number='TEST-INV-1')
        self.assertEqual(purchase.total_amount, Decimal('224.00'))
        self.assertEqual(MedicineBatch.objects.get(medicine=med, batch_number='NEWB1').current_stock, 100)


class InpatientTests(SeededTestCase):
    def test_admit_transfer_discharge(self):
        self.login('nurse')
        patient = Patient.objects.get(first_name='Arun')
        doctor = Doctor.objects.first()
        room = Room.available().first()
        self.client.post(reverse('admit:new_admission'), {
            'patient': patient.pk, 'doctor': doctor.pk, 'room': room.pk,
            'admission_date': timezone.localtime().strftime('%Y-%m-%dT%H:%M'), 'reason': 'Observation', 'diet': 'NORMAL',
            'advance_paid': '1000'})
        adm = Admission.objects.get(patient=patient)
        room.refresh_from_db()
        self.assertTrue(room.is_occupied)

        other = Room.available().first()
        self.client.post(reverse('admit:room_transfer', args=[adm.pk]), {'new_room': other.pk, 'reason': 'Upgrade'})
        room.refresh_from_db()
        other.refresh_from_db()
        self.assertFalse(room.is_occupied)
        self.assertTrue(other.is_occupied)

        self.client.post(reverse('admit:discharge_patient', args=[adm.pk]), {
            'discharge_date': timezone.localtime().strftime('%Y-%m-%dT%H:%M'), 'discharge_summary': 'Stable',
            'final_payment': '0'})
        adm.refresh_from_db()
        other.refresh_from_db()
        self.assertEqual(adm.status, 'DISCHARGED')
        self.assertFalse(other.is_occupied)
        self.assertEqual(self.client.get(reverse('admit:print_bill', args=[adm.pk])).status_code, 200)

    def test_ward_to_icu_closes_ward_stay(self):
        self.login('nurse')
        ward = Admission.objects.get(status='ADMITTED')
        icu_bed = Room.available(icu=True).first()
        self.client.post(reverse('icu:new_admission'), {
            'patient': ward.patient_id, 'doctor': ward.doctor_id, 'room': icu_bed.pk,
            'admission_date': timezone.localtime().strftime('%Y-%m-%dT%H:%M'),
            'reason_for_admission': 'Deteriorating', 'severity_level': 'CRITICAL', 'ventilator_status': 'NOT_REQUIRED',
            'advance_paid': '0'})
        self.assertTrue(ICUAdmission.objects.filter(patient=ward.patient, status='ADMITTED').exists())
        ward.refresh_from_db()
        self.assertEqual(ward.status, 'TRANSFERRED')
        self.assertFalse(ward.room.is_occupied)


class TokenTests(SeededTestCase):
    def test_token_numbers_are_per_department_per_day(self):
        dept = Department.objects.get(name='Neurology')
        doctor = dept.doctors.first()
        admin = User.objects.get(username='admin')
        patient = Patient.objects.first()
        t1 = Token.objects.create(patient=patient, doctor=doctor, department=dept, fee=1, created_by=admin)
        t2 = Token.objects.create(patient=patient, doctor=doctor, department=dept, fee=1, created_by=admin)
        self.assertEqual((t1.token_number, t2.token_number), (1, 2))
