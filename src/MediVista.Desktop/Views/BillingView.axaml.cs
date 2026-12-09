using Avalonia.Controls;
using Avalonia.Input;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop.Views;

public partial class BillingView : UserControl
{
    public BillingView() => InitializeComponent();

    private void OnServiceDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is BillingViewModel vm) vm.AddServiceCommand.Execute(null);
    }
}
