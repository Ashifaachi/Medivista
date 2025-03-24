from django.shortcuts import render, redirect, get_object_or_404
from django.contrib.auth.decorators import login_required
from django.contrib import messages
from django.db.models import Sum, Q, F
from django.utils import timezone
from .models import (
    Ledger, Transaction, Vendor, MedicinePurchase, 
    MedicinePurchaseItem, MedicinePurchaseReturn, 
    MedicinePurchaseReturnItem
)
from pharmacy.models import Medicine

@login_required
def dashboard(request):
    """Financial dashboard view"""
    # Get date range
    end_date = timezone.now()
    start_date = end_date - timezone.timedelta(days=30)
    
    # Calculate summary
    income = Transaction.objects.filter(
        ledger__account_type='INCOME',
        date__range=[start_date, end_date]
    ).aggregate(total=Sum('credit'))['total'] or 0

    expense = Transaction.objects.filter(
        ledger__account_type='EXPENSE',
        date__range=[start_date, end_date]
    ).aggregate(total=Sum('debit'))['total'] or 0

    # Get recent transactions
    recent_transactions = Transaction.objects.select_related('ledger')\
        .order_by('-date')[:10]

    context = {
        'total_income': income,
        'total_expense': expense,
        'profit': income - expense,
        'recent_transactions': recent_transactions,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'accounts/dashboard.html', context)

@login_required
def vendor_list(request):
    """View for listing vendors"""
    vendors = Vendor.objects.filter(is_active=True)
    return render(request, 'accounts/vendor_list.html', {'vendors': vendors})

@login_required
def add_vendor(request):
    """View for adding new vendor"""
    if request.method == 'POST':
        try:
            vendor = Vendor(
                name=request.POST.get('name'),
                contact_person=request.POST.get('contact_person'),
                phone=request.POST.get('phone'),
                email=request.POST.get('email'),
                gst_number=request.POST.get('gst_number'),
                drug_license=request.POST.get('drug_license'),
                address=request.POST.get('address'),
                created_by=request.user
            )
            vendor.save()
            messages.success(request, 'Vendor added successfully')
            return redirect('accounts:vendor_list')
        except Exception as e:
            messages.error(request, f'Error adding vendor: {str(e)}')
    
    return render(request, 'accounts/add_vendor.html')

@login_required
def purchase_entry(request):
    """View for medicine purchase entry"""
    if request.method == 'POST':
        try:
            # Create purchase
            purchase = MedicinePurchase(
                vendor_id=request.POST.get('vendor'),
                invoice_number=request.POST.get('invoice_number'),
                invoice_date=request.POST.get('invoice_date'),
                total_amount=request.POST.get('total_amount'),
                gst_amount=request.POST.get('gst_amount'),
                net_amount=request.POST.get('net_amount'),
                created_by=request.user
            )
            purchase.save()
            
            # Add purchase items
            medicines = request.POST.getlist('medicine')
            quantities = request.POST.getlist('quantity')
            rates = request.POST.getlist('rate')
            
            for i in range(len(medicines)):
                MedicinePurchaseItem.objects.create(
                    purchase=purchase,
                    medicine_id=medicines[i],
                    quantity=quantities[i],
                    rate=rates[i],
                    total=float(quantities[i]) * float(rates[i])
                )
            
            messages.success(request, 'Purchase entry added successfully')
            return redirect('accounts:purchase_list')
            
        except Exception as e:
            messages.error(request, f'Error adding purchase: {str(e)}')
    
    context = {
        'vendors': Vendor.objects.filter(is_active=True),
        'medicines': Medicine.objects.filter(is_active=True)
    }
    return render(request, 'accounts/purchase_entry.html', context)

@login_required
def purchase_list(request):
    """View for listing purchases"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    vendor = request.GET.get('vendor')
    
    purchases = MedicinePurchase.objects.select_related('vendor')
    
    if start_date and end_date:
        purchases = purchases.filter(invoice_date__range=[start_date, end_date])
    if vendor:
        purchases = purchases.filter(vendor_id=vendor)
    
    context = {
        'purchases': purchases,
        'vendors': Vendor.objects.filter(is_active=True),
        'selected_vendor': vendor,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'accounts/purchase_list.html', context)

@login_required
def process_return(request, purchase_id):
    """View for processing purchase returns"""
    purchase = get_object_or_404(MedicinePurchase, id=purchase_id)
    
    if request.method == 'POST':
        try:
            return_obj = MedicinePurchaseReturn.objects.create(
                purchase=purchase,
                return_date=timezone.now(),
                reason=request.POST.get('reason'),
                total_amount=request.POST.get('total_amount'),
                created_by=request.user
            )
            
            # Process return items
            medicines = request.POST.getlist('medicine')
            quantities = request.POST.getlist('quantity')
            rates = request.POST.getlist('rate')
            
            for i in range(len(medicines)):
                MedicinePurchaseReturnItem.objects.create(
                    purchase_return=return_obj,
                    medicine_id=medicines[i],
                    quantity=quantities[i],
                    rate=rates[i],
                    total=float(quantities[i]) * float(rates[i])
                )
            
            messages.success(request, 'Return processed successfully')
            return redirect('accounts:purchase_list')
            
        except Exception as e:
            messages.error(request, f'Error processing return: {str(e)}')
    
    context = {
        'purchase': purchase,
        'items': purchase.items.all()
    }
    return render(request, 'accounts/process_return.html', context)

@login_required
def transaction_list(request):
    """View for listing transactions"""
    start_date = request.GET.get('start_date')
    end_date = request.GET.get('end_date')
    ledger = request.GET.get('ledger')
    transaction_type = request.GET.get('type')
    
    transactions = Transaction.objects.select_related('ledger')
    
    if start_date and end_date:
        transactions = transactions.filter(date__range=[start_date, end_date])
    if ledger:
        transactions = transactions.filter(ledger_id=ledger)
    if transaction_type:
        if transaction_type == 'credit':
            transactions = transactions.filter(credit__gt=0)
        else:
            transactions = transactions.filter(debit__gt=0)
        
    context = {
        'transactions': transactions,
        'ledgers': Ledger.objects.all(),
        'selected_ledger': ledger,
        'selected_type': transaction_type,
        'start_date': start_date,
        'end_date': end_date
    }
    return render(request, 'accounts/transaction_list.html', context)

@login_required
def add_transaction(request):
    """View for adding manual transaction"""
    if request.method == 'POST':
        try:
            transaction = Transaction(
                ledger_id=request.POST.get('ledger'),
                description=request.POST.get('description'),
                reference_no=request.POST.get('reference_no'),
                created_by=request.user
            )
            
            if request.POST.get('type') == 'credit':
                transaction.credit = request.POST.get('amount')
            else:
                transaction.debit = request.POST.get('amount')
                
            transaction.save()
            
            messages.success(request, 'Transaction added successfully')
            return redirect('accounts:transaction_list')
            
        except Exception as e:
            messages.error(request, f'Error adding transaction: {str(e)}')

    context = {
        'ledgers': Ledger.objects.all()
    }
    return render(request, 'accounts/add_transaction.html', context)
