using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    [ObservableProperty] private DashboardDto _data = new();
    public bool ShowStock => Services.Session.Can(MediVista.Shared.Policies.StockView);
    public bool ShowInpatients => Services.Session.Can(MediVista.Shared.Policies.InpatientView);
    public string Greeting => $"{(DateTime.Now.Hour < 12 ? "Good morning" : DateTime.Now.Hour < 17 ? "Good afternoon" : "Good evening")}, {Services.Session.User?.FullName}";

    [RelayCommand]
    public override Task LoadAsync() => RunAsync(async () => Data = await Api.GetAsync<DashboardDto>("api/reports/dashboard"));
}
