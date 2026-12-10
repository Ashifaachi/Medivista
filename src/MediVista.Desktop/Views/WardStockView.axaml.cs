using Avalonia.Controls;
using Avalonia.Input;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop.Views;

public partial class WardStockView : UserControl
{
    public WardStockView() => InitializeComponent();

    private void OnStockDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is WardStockViewModel vm) vm.AddIssueItemCommand.Execute(null);
    }
}
