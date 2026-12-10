using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>In-Patients → account: the doctor orders lab / radiology tests; they go on the IP account.</summary>
public partial class InpatientViewModel
{
    public bool CanOrderTests => Session.Can(Policies.OrderTests);
    public ObservableCollection<ServiceItemDto> TestServices { get; } = new();
    public OrderPriority[] Priorities { get; } = Enum.GetValues<OrderPriority>();
    [ObservableProperty] private ServiceItemDto? _orderTest;
    [ObservableProperty] private OrderPriority _orderPriority = OrderPriority.Routine;
    public bool ShowOrdering => CanOrderTests && IsOpen && !Billed;

    [RelayCommand]
    private Task OrderWardTest() => SelectedAdmission == null || OrderTest == null ? Task.CompletedTask : RunAsync(async () =>
    {
        var a = SelectedAdmission;
        await Api.PostAsync<List<OrderDto>>("api/orders", new CreateOrderRequest
        {
            PatientId = a.PatientId, AdmissionId = a.Id, ServiceItemIds = { OrderTest.Id }, Priority = OrderPriority
        });
        await LoadAccount(a.Id);
        OrderTest = null; OrderPriority = OrderPriority.Routine;
    }, $"{OrderTest?.Name} ordered — sent to the {(OrderTest?.Category == ServiceCategory.Radiology ? "radiology" : "lab")} worklist and added to the IP account.");
}
