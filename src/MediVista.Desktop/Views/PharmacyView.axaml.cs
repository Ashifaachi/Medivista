using Avalonia.Controls;
using Avalonia.Input;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop.Views;

public partial class PharmacyView : UserControl
{
    public PharmacyView() => InitializeComponent();

    private void OnStockDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is PharmacyViewModel vm) vm.AddStockCommand.Execute(null);
    }
}
