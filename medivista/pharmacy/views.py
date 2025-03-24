from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Q, Sum, F
from django.utils import timezone
from .models import (
    Medicine, MedicineCategory, MedicineBatch, Sale, SaleItem,
    SaleReturn, SaleReturnItem, PharmacyPrescription, PrescriptionItem
)
from reception.models import Patient
from docter.models import Prescription

@login_required
def pharmacy_dashboard(request):
    """Dashboard view for pharmacy"""
    today = timezone.now().date()
    
    # Get sales summary
    today_sales = Sale.objects.filter(date__date=today)
    total_sales = today_sales.aggregate(
        total=Sum('total_amount'),
        net=Sum('net_amount')
    )
    
    # Get low stock alerts
    low_stock = Medicine.objects.filter(
        is_active=True,
        batches__current_stock__lte=F('reorder_level')
    ).distinct()
    
    # Get expiring medicines (within 30 days)
    thirty_days = timezone.now().date() + timezone.timedelta(days=30)
    expiring_soon = MedicineBatch.objects.filter(
        expiry_date__lte=thirty_days,
        expiry_date__gte=timezone.now().date(),
        current_stock__gt=0
    ).select_related('medicine')
    
    context = {
        'total_sales': total_sales['total'] or 0,
        'net_sales': total_sales['net'] or 0,
        'sale_count': today_sales.count(),
        'low_stock_count': low_stock.count(),
        'low_stock': low_stock[:10],
        'expiring_soon': expiring_soon[:10],
        'pending_prescriptions': PharmacyPrescription.objects.filter(status='PENDING').count()
    }
    return render(request, 'pharmacy/dashboard.html', context)

@login_required
def medicine_list(request):
    """View for listing medicines"""
    category = request.GET.get('category')
    query = request.GET.get('q')
    stock_filter = request.GET.get('stock')
    
    medicines = Medicine.objects.filter(is_active=True)
    
    if category:
        medicines = medicines.filter(category_id=category)
    if query:
        medicines = medicines.filter(
            Q(name__icontains=query) |
            Q(manufacturer__icontains=query)
        )
    if stock_filter == 'low':
        medicines = medicines.filter(stock__lte=F('reorder_level'))
    
    context = {
        'medicines': medicines,
        'categories': MedicineCategory.objects.filter(is_active=True),
        'selected_category': category
    }
    return render(request, 'pharmacy/medicine_list.html', context)

@login_required
def process_prescription(request, prescription_id):
    """View for processing doctor's prescription"""
    prescription = get_object_or_404(Prescription, id=prescription_id)
    
    if request.method == 'POST':
        try:
            # Create pharmacy prescription
            pharmacy_prescription = PharmacyPrescription.objects.create(
                patient=prescription.consultation.patient,
                prescription_number=f"RX{timezone.now().strftime('%Y%m%d')}{prescription.id}",
                doctor_prescription=prescription,
                created_by=request.user
            )
            
            # Process each prescribed medicine
            for prescribed_med in prescription.medicines.all():
                batch = MedicineBatch.objects.filter(
                    medicine=prescribed_med.medicine,
                    current_stock__gt=0,
                    expiry_date__gt=timezone.now().date()
                ).order_by('expiry_date').first()
                
                if not batch:
                    messages.warning(
                        request, 
                        f'Medicine {prescribed_med.medicine.name} out of stock!'
                    )
                    continue
                
                PrescriptionItem.objects.create(
                    prescription=pharmacy_prescription,
                    medicine_batch=batch,
                    prescribed_qty=prescribed_med.quantity,
                    price=batch.mrp,
                    total=batch.mrp * prescribed_med.quantity
                )
            
            messages.success(request, 'Prescription processed successfully')
            return redirect('pharmacy:create_sale', prescription_id=pharmacy_prescription.id)
            
        except Exception as e:
            messages.error(request, f'Error processing prescription: {str(e)}')
    
    context = {
        'prescription': prescription,
        'medicines': prescription.medicines.all()
    }
    return render(request, 'pharmacy/process_prescription.html', context)

@login_required
def create_sale(request, prescription_id=None):
    """View for creating new sale"""
    pharmacy_prescription = None
    if prescription_id:
        pharmacy_prescription = get_object_or_404(PharmacyPrescription, id=prescription_id)
    
    if request.method == 'POST':
        try:
            # Create sale
            sale = Sale(
                patient_id=request.POST.get('patient'),
                prescription=pharmacy_prescription,
                payment_type=request.POST.get('payment_type'),
                total_amount=request.POST.get('total_amount'),
                discount=request.POST.get('discount', 0),
                net_amount=request.POST.get('net_amount'),
                paid_amount=request.POST.get('paid_amount'),
                created_by=request.user
            )
            sale.save()
            
            # Add sale items and update stock
            medicine_batches = request.POST.getlist('medicine_batch')
            quantities = request.POST.getlist('quantity')
            prices = request.POST.getlist('price')
            
            for i in range(len(medicine_batches)):
                batch = MedicineBatch.objects.get(id=medicine_batches[i])
                quantity = int(quantities[i])
                
                if batch.current_stock < quantity:
                    raise ValueError(f'Insufficient stock for {batch.medicine.name}')
                
                SaleItem.objects.create(
                    sale=sale,
                    medicine_batch=batch,
                    quantity=quantity,
                    price=prices[i],
                    total=float(quantity) * float(prices[i])
                )
                
                # Update stock
                batch.current_stock -= quantity
                batch.save()
            
            if pharmacy_prescription:
                pharmacy_prescription.status = 'COMPLETED'
                pharmacy_prescription.save()
            
            messages.success(request, 'Sale completed successfully')
            return redirect('pharmacy:print_bill', sale_id=sale.id)
            
        except Exception as e:
            messages.error(request, f'Error creating sale: {str(e)}')
    
    context = {
        'prescription': pharmacy_prescription,
        'patients': Patient.objects.filter(is_active=True),
        'medicine_batches': MedicineBatch.objects.filter(
            current_stock__gt=0,
            expiry_date__gt=timezone.now().date()
        ).select_related('medicine')
    }
    return render(request, 'pharmacy/create_sale.html', context)

@login_required
def process_return(request, sale_id):
    """View for processing medicine returns"""
    sale = get_object_or_404(Sale, id=sale_id)
    
    if request.method == 'POST':
        try:
            return_obj = SaleReturn.objects.create(
                sale=sale,
                return_number=f"RET{timezone.now().strftime('%Y%m%d')}{sale.id}",
                reason=request.POST.get('reason'),
                total_amount=request.POST.get('total_amount'),
                created_by=request.user
            )
            
            # Process return items and update stock
            medicine_batches = request.POST.getlist('medicine_batch')
            quantities = request.POST.getlist('quantity')
            prices = request.POST.getlist('price')
            
            for i in range(len(medicine_batches)):
                batch = MedicineBatch.objects.get(id=medicine_batches[i])
                quantity = int(quantities[i])
                
                SaleReturnItem.objects.create(
                    sale_return=return_obj,
                    medicine_batch=batch,
                    quantity=quantity,
                    price=prices[i],
                    total=float(quantity) * float(prices[i])
                )
                
                # Update stock
                batch.current_stock += quantity
                batch.save()
            
            messages.success(request, 'Return processed successfully')
            return redirect('pharmacy:sale_list')
            
        except Exception as e:
            messages.error(request, f'Error processing return: {str(e)}')
    
    context = {
        'sale': sale,
        'sale_items': sale.items.all()
    }
    return render(request, 'pharmacy/process_return.html', context)

@login_required
def print_bill(request, sale_id):
    """View for printing sale bill"""
    sale = get_object_or_404(Sale, id=sale_id)
    
    context = {
        'sale': sale,
        'items': sale.items.all(),
        'hospital_name': 'Your Hospital Name',
        'hospital_address': 'Hospital Address',
        'print_date': timezone.now()
    }
    return render(request, 'pharmacy/print_bill.html', context)
