document.addEventListener('DOMContentLoaded', function() {
    // Format numbers to Indian currency format
    const formatCurrency = (amount) => {
        return new Intl.NumberFormat('en-IN', {
            style: 'currency',
            currency: 'INR'
        }).format(amount);
    };

    // Add any interactive features here
    const amounts = document.querySelectorAll('.card-text');
    amounts.forEach(amount => {
        const value = parseFloat(amount.textContent.replace('₹', ''));
        amount.textContent = formatCurrency(value);
    });
}); 