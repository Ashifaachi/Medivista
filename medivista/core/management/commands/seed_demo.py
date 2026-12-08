"""Load demo data so every MediVista page has something to show.

    python manage.py seed_demo

Creates an administrator, one login per role, departments, doctors, rooms,
medicines with stock, patients and a day of activity. Safe to run once on an
empty database; it refuses to run twice.
"""
import datetime
from decimal import Decimal

from django.contrib.auth.models import User
from django.core.management.base import BaseCommand
from django.db import transaction
from django.utils import timezone

DEMO_PASSWORD = 'medivista123'
ADMIN_PASSWORD = 'admin@123'


class Command(BaseCommand):
    help = 'Load demo data (users, departments, doctors, rooms, medicines, patients and sample activity).'

    @transaction.atomic
    def handle(self, *args, **options):
        from accounts.models import Ledger, MedicinePurchase, MedicinePurchaseItem, Transaction, Vendor
        from admin_dashboard.models import (Department, Doctor, DoctorSchedule, Expense, ExpenseCategory, Room,
                                            RoomType, Specialization, Staff, StaffRole)
        from admit.models import Admission, Treatment as WardTreatment
        from docter.models import Consultation, PrescribedMedicine, Prescription, ReferralOrder, VitalSigns
        from docter.views import create_diagnostic_order
        from icu.models import ICUAdmission, VitalSign
        from lab.models import LabTest
        from pharmacy.models import Medicine, MedicineCategory
        from pharmacy.views import build_sale
        from reception.models import Appointment, Patient, Token

        if Department.objects.exists():
            self.stdout.write(self.style.WARNING('Demo data already present — nothing done.'))
            return

        now, today = timezone.now(), timezone.localdate()

        admin = User.objects.filter(username='admin').first()
        if admin is None:
            admin = User.objects.create_superuser('admin', 'admin@medivista.local', ADMIN_PASSWORD,
                                                  first_name='System', last_name='Admin')

        # --- master data
        depts = {}
        for name, spec_code, spec_name in [
            ('General Medicine', 'GEN', 'General Physician'), ('Cardiology', 'CARD', 'Cardiologist'),
            ('Orthopedics', 'ORTH', 'Orthopedic Surgeon'), ('Pediatrics', 'PED', 'Pediatrician'),
            ('Gynecology', 'GYN', 'Gynecologist'), ('Neurology', 'NEURO', 'Neurologist'),
        ]:
            depts[name] = (Department.objects.create(name=name, description=f'{name} department'),
                           Specialization.objects.create(name=spec_name, code=spec_code))
        support = Department.objects.create(name='Administration & Support', description='Non-clinical staff')

        roles = {code: StaffRole.objects.create(name=name, code=code) for code, name in [
            ('RECEPTIONIST', 'Receptionist'), ('NURSE', 'Nurse'), ('PHARMACIST', 'Pharmacist'),
            ('LAB_TECH', 'Lab Technician'), ('RADIOLOGIST', 'Radiology Technician'), ('ACCOUNTANT', 'Accountant'),
            ('ADMIN', 'Administrator'),
        ]}
        rtypes = {code: RoomType.objects.create(name=name, code=code) for code, name in [
            ('GENERAL', 'General Ward'), ('SEMI', 'Semi-Private'), ('PRIVATE', 'Private Room'), ('ICU', 'ICU Bed'),
        ]}
        gm = depts['General Medicine'][0]
        for num, rt, charge in [('101', 'GENERAL', 800), ('102', 'GENERAL', 800), ('103', 'GENERAL', 800),
                                ('104', 'SEMI', 1500), ('105', 'SEMI', 1500), ('201', 'PRIVATE', 3000),
                                ('202', 'PRIVATE', 3000), ('203', 'PRIVATE', 3500)]:
            Room.objects.create(room_number=num, department=gm, room_type=rtypes[rt], floor=f'Floor {num[0]}',
                                daily_charge=charge)
        for i in range(1, 5):
            Room.objects.create(room_number=f'ICU-{i}', department=depts['Cardiology'][0], room_type=rtypes['ICU'],
                                floor='Floor 3', daily_charge=8000)
        cats = {code: ExpenseCategory.objects.create(name=name, code=code) for code, name in [
            ('UTIL', 'Utilities'), ('SAL', 'Salaries'), ('MAINT', 'Maintenance'), ('SUPP', 'Supplies')]}

        # --- doctors and staff
        doctors = []
        for username, first, last, dept, fee, qual in [
            ('dr.anil', 'Anil', 'Kumar', 'General Medicine', 300, 'MBBS, MD'),
            ('dr.meera', 'Meera', 'Nair', 'Cardiology', 600, 'MBBS, MD, DM (Cardiology)'),
            ('dr.rahul', 'Rahul', 'Menon', 'Orthopedics', 500, 'MBBS, MS (Ortho)'),
            ('dr.fathima', 'Fathima', 'Rasheed', 'Pediatrics', 400, 'MBBS, DCH'),
            ('dr.lakshmi', 'Lakshmi', 'Pillai', 'Gynecology', 500, 'MBBS, DGO'),
            ('dr.joseph', 'Joseph', 'Thomas', 'Neurology', 700, 'MBBS, MD, DM (Neuro)'),
        ]:
            user = User.objects.create_user(username, f'{username}@medivista.local', DEMO_PASSWORD, first_name=first, last_name=last)
            dept, spec = depts[dept]
            doc = Doctor.objects.create(user=user, department=dept, specialization=spec, qualification=qual,
                                        experience_years=8, phone='9876500000', address='Kochi, Kerala',
                                        joining_date=datetime.date(2020, 6, 1), consultation_fee=fee)
            for day in range(6):
                DoctorSchedule.objects.create(doctor=doc, day_of_week=day, start_time=datetime.time(9),
                                              end_time=datetime.time(13))
            doctors.append(doc)

        for username, first, role in [('reception', 'Anjali', 'RECEPTIONIST'), ('nurse', 'Sini', 'NURSE'),
                                      ('pharmacist', 'Arjun', 'PHARMACIST'), ('labtech', 'Divya', 'LAB_TECH'),
                                      ('radiology', 'Vishnu', 'RADIOLOGIST'), ('accountant', 'Rekha', 'ACCOUNTANT')]:
            user = User.objects.create_user(username, f'{username}@medivista.local', DEMO_PASSWORD, first_name=first, last_name='(demo)')
            Staff.objects.create(user=user, department=support, role=roles[role], phone='9876511111', address='Kochi',
                                 joining_date=datetime.date(2022, 1, 10), salary=25000)

        # --- pharmacy: medicines and stock via a purchase
        mcats = {n: MedicineCategory.objects.create(name=n) for n in
                 ['Analgesics', 'Antibiotics', 'Antidiabetics', 'Cardiac', 'Antacids', 'Vitamins', 'Respiratory']}
        meds = []
        for name, cat, form, strength, cost, mrp, qty in [
            ('Paracetamol', 'Analgesics', 'TABLET', '500mg', 1.2, 2.0, 500),
            ('Ibuprofen', 'Analgesics', 'TABLET', '400mg', 2.5, 4.0, 300),
            ('Amoxicillin', 'Antibiotics', 'CAPSULE', '500mg', 6.0, 9.5, 200),
            ('Azithromycin', 'Antibiotics', 'TABLET', '500mg', 18.0, 26.0, 100),
            ('Metformin', 'Antidiabetics', 'TABLET', '500mg', 1.8, 3.0, 400),
            ('Atorvastatin', 'Cardiac', 'TABLET', '10mg', 4.0, 6.5, 250),
            ('Amlodipine', 'Cardiac', 'TABLET', '5mg', 2.0, 3.5, 250),
            ('Pantoprazole', 'Antacids', 'TABLET', '40mg', 3.5, 6.0, 300),
            ('Vitamin D3', 'Vitamins', 'CAPSULE', '60000 IU', 20.0, 30.0, 60),
            ('Salbutamol Inhaler', 'Respiratory', 'INHALER', '100mcg', 95.0, 140.0, 20),
            ('Cough Syrup (Dextromethorphan)', 'Respiratory', 'SYRUP', '100ml', 55.0, 85.0, 6),
        ]:
            meds.append((Medicine.objects.create(name=name, category=mcats[cat], manufacturer='Demo Pharma Ltd',
                                                 medicine_form=form, strength=strength, reorder_level=10),
                         Decimal(str(cost)), Decimal(str(mrp)), qty))

        vendor = Vendor.objects.create(name='Kerala Medical Distributors', contact_person='Mr. Sajeev', contact='9847000000',
                                       gst_number='32ABCDE1234F1Z5', drug_license='KL-EKM-12345')
        Vendor.objects.create(name='Southern Pharma Agencies', contact_person='Ms. Priya', contact='9847111111')
        purchase = MedicinePurchase.objects.create(vendor=vendor, invoice_number='KMD/2026/001', invoice_date=today,
                                                   payment_type='CREDIT', created_by=admin)
        total = Decimal('0')
        for i, (med, cost, mrp, qty) in enumerate(meds):
            line = cost * qty * Decimal('1.12')
            MedicinePurchaseItem.objects.create(purchase=purchase, medicine=med, batch_number=f'B{2600 + i}',
                                                expiry_date=today + datetime.timedelta(days=45 if i == 10 else 540),
                                                quantity=qty, purchase_price=cost, mrp=mrp, gst_percentage=12, total=line)
            total += line
        purchase.total_amount, purchase.gst_amount, purchase.paid_amount = total, total - total / Decimal('1.12'), total / 2
        purchase.save()

        # --- accounts
        ledgers = {n: Ledger.objects.create(name=n, account_type=t, opening_balance=ob) for n, t, ob in [
            ('Cash in Hand', 'ASSET', 50000), ('Bank — SBI', 'ASSET', 500000), ('Capital', 'LIABILITY', 550000),
            ('Consultation Income', 'INCOME', 0), ('Electricity', 'EXPENSE', 0), ('Salaries', 'EXPENSE', 0)]}
        Transaction.objects.create(ledger=ledgers['Electricity'], description='KSEB bill — November', debit=18500, created_by=admin)
        Transaction.objects.create(ledger=ledgers['Bank — SBI'], description='KSEB bill — November', credit=18500, created_by=admin)
        Expense.objects.create(title='KSEB electricity bill', department=support, category=cats['UTIL'], amount=18500,
                               date=today, description='Monthly electricity', bill_number='KSEB-1182', created_by=admin)
        Expense.objects.create(title='AC servicing', department=support, category=cats['MAINT'], amount=4200,
                               date=today - datetime.timedelta(days=3), description='OT and ICU AC units', created_by=admin)

        # --- patients
        patients = []
        for first, last, dob, gender, blood, allergy in [
            ('Ravi', 'Shankar', datetime.date(1968, 4, 12), 'M', 'B+', ''),
            ('Sneha', 'Joseph', datetime.date(1992, 9, 3), 'F', 'O+', 'Penicillin'),
            ('Mohammed', 'Ali', datetime.date(1955, 1, 20), 'M', 'A+', ''),
            ('Aiswarya', 'Krishnan', datetime.date(2018, 6, 15), 'F', 'AB+', ''),
            ('George', 'Mathew', datetime.date(1980, 11, 30), 'M', 'O-', 'Sulfa drugs'),
            ('Lakshmi', 'Devi', datetime.date(1975, 2, 8), 'F', 'B-', ''),
            ('Arun', 'Das', datetime.date(2001, 7, 22), 'M', 'A-', ''),
            ('Fathima', 'Beevi', datetime.date(1949, 12, 5), 'F', 'O+', ''),
        ]:
            patients.append(Patient.objects.create(
                first_name=first, last_name=last, date_of_birth=dob, gender=gender, blood_group=blood,
                phone='94470' + str(10000 + len(patients)), address='Ernakulam, Kerala', emergency_contact='9447099999',
                allergies=allergy, medical_history='Hypertension' if dob.year < 1970 else '', created_by=admin))

        # --- today's OP: tokens, vitals, a completed consultation with Rx and referrals
        tokens = []
        for p, doc in zip(patients[:6], [doctors[0], doctors[0], doctors[1], doctors[3], doctors[2], doctors[0]]):
            tokens.append(Token.objects.create(patient=p, doctor=doc, department=doc.department, fee=doc.consultation_fee,
                                               created_by=admin))
        for t in tokens[:4]:
            VitalSigns.objects.create(patient=t.patient, token=t, blood_pressure='130/85', pulse_rate=82,
                                      temperature=Decimal('98.6'), oxygen_saturation=98, weight=Decimal('68'),
                                      height=Decimal('168'), recorded_by=admin)
            t.status = 'VITALS'
            t.save(update_fields=['status'])

        t = tokens[0]
        c = Consultation.objects.create(patient=t.patient, doctor=t.doctor, token=t, token_number=t.token_number,
                                        vital_signs=t.latest_vitals, fee=t.fee, symptoms='Fever for 3 days, body ache',
                                        diagnosis='Acute viral fever', notes='Plenty of fluids, rest',
                                        follow_up_date=today + datetime.timedelta(days=5))
        rx = Prescription.objects.create(consultation=c, created_by=t.doctor.user, instructions='After food')
        PrescribedMedicine.objects.create(prescription=rx, medicine=meds[0][0], dosage='1 tab', frequency='1-1-1', duration='3 days', quantity=9)
        PrescribedMedicine.objects.create(prescription=rx, medicine=meds[7][0], dosage='1 tab', frequency='1-0-0', duration='5 days', quantity=5)
        ref = ReferralOrder.objects.create(consultation=c, referral_type='LAB', test_name='Complete Blood Count (CBC)')
        create_diagnostic_order(ref)
        ref2 = ReferralOrder.objects.create(consultation=c, referral_type='XRAY', test_name='Chest PA', is_urgent=True)
        create_diagnostic_order(ref2)
        ref3 = ReferralOrder.objects.create(consultation=c, referral_type='SCAN', test_name='USG Abdomen')
        create_diagnostic_order(ref3, 'USG')
        c.complete()
        c.status = 'REFERRED'
        c.save(update_fields=['status'])

        t2 = tokens[1]
        c2 = Consultation.objects.create(patient=t2.patient, doctor=t2.doctor, token=t2, token_number=t2.token_number,
                                         vital_signs=t2.latest_vitals, fee=t2.fee, symptoms='Burning sensation in stomach',
                                         diagnosis='Gastritis')
        rx2 = Prescription.objects.create(consultation=c2, created_by=t2.doctor.user)
        PrescribedMedicine.objects.create(prescription=rx2, medicine=meds[7][0], dosage='1 tab', frequency='1-0-1', duration='7 days', quantity=14)
        c2.complete()
        build_sale(admin, [(meds[7][0], 14)], patient=t2.patient, prescription=rx2)

        # a completed lab test from earlier
        LabTest.objects.create(patient=patients[2], test_name='Fasting Blood Sugar', normal_range='70-110', result='142',
                               is_abnormal=True, fee=150, status='COMPLETED', completed_at=now, created_by=admin)
        LabTest.objects.create(patient=patients[4], test_name='Lipid Profile', normal_range='', fee=600, created_by=admin)

        # walk-in pharmacy sale
        build_sale(admin, [(meds[1][0], 10), (meds[8][0], 4)], customer_name='Walk-in customer', payment_type='UPI')

        # appointments
        Appointment.objects.create(patient=patients[6], doctor=doctors[5], appointment_date=today + datetime.timedelta(days=1),
                                   appointment_time=datetime.time(10, 30), reason='Recurring headache', created_by=admin)
        Appointment.objects.create(patient=patients[7], doctor=doctors[1], appointment_date=today,
                                   appointment_time=datetime.time(11, 0), reason='Cardiac review', created_by=admin)

        # in-patient and ICU
        ward_room = Room.objects.get(room_number='201')
        adm = Admission.objects.create(patient=patients[2], doctor=doctors[1], room=ward_room,
                                       admission_date=now - datetime.timedelta(days=2), reason='Chest pain, observation',
                                       diagnosis='Unstable angina — rule out MI', advance_paid=5000, created_by=admin)
        ward_room.is_occupied = True
        ward_room.save()
        WardTreatment.objects.create(admission=adm, treatment_type='MEDICATION', description='IV fluids, Aspirin 75mg',
                                     doctor=doctors[1], cost=1200, created_by=admin)
        icu_room = Room.objects.get(room_number='ICU-1')
        icu = ICUAdmission.objects.create(patient=patients[7], doctor=doctors[1], room=icu_room,
                                          admission_date=now - datetime.timedelta(hours=20),
                                          reason_for_admission='Breathlessness, low SpO2', diagnosis='Acute exacerbation of COPD',
                                          severity_level='SEVERE', ventilator_status='NOT_REQUIRED', advance_paid=20000,
                                          created_by=admin)
        icu_room.is_occupied = True
        icu_room.save()
        VitalSign.objects.create(icu_admission=icu, blood_pressure='140/90', heart_rate=104, respiratory_rate=26,
                                 temperature=Decimal('99.4'), oxygen_saturation=91, gcs_score=15, recorded_by=admin,
                                 notes='On O2 via mask 4 L/min')

        self.stdout.write(self.style.SUCCESS('Demo data loaded.'))
        self.stdout.write(f'  Administrator: admin / {ADMIN_PASSWORD}')
        self.stdout.write(f'  Doctors: dr.anil, dr.meera, dr.rahul, dr.fathima, dr.lakshmi, dr.joseph / {DEMO_PASSWORD}')
        self.stdout.write(f'  Staff: reception, nurse, pharmacist, labtech, radiology, accountant / {DEMO_PASSWORD}')
