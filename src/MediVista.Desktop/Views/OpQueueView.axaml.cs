using Avalonia.Controls;
using Avalonia.Input;
using MediVista.Desktop.ViewModels;
using MediVista.Shared;

namespace MediVista.Desktop.Views;

public partial class OpQueueView : UserControl
{
    public OpQueueView() => InitializeComponent();

    private void OnTestDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is OpQueueViewModel vm && sender is ListBox { SelectedItem: ServiceItemDto t }) vm.AddTestCommand.Execute(t);
    }

    private void OnDrugDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is OpQueueViewModel vm && sender is ListBox { SelectedItem: DrugDto d }) vm.AddDrugCommand.Execute(d);
    }
}
