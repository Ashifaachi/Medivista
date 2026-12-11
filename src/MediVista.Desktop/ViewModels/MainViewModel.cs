using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class NavItem : ObservableObject
{
    public string Title { get; init; } = "";
    public string Icon { get; init; } = "";
    public Func<ViewModelBase> Create { get; init; } = null!;
    [ObservableProperty] private bool _isActive;
}

public partial class MainViewModel : ViewModelBase
{
    public static MainViewModel? Current { get; private set; }

    public ObservableCollection<NavItem> Nav { get; } = new();
    [ObservableProperty] private ViewModelBase? _page;
    [ObservableProperty] private string _pageTitle = "";

    public string HospitalName => Session.Hospital.Name;
    public string UserLine => $"{Session.User?.FullName}  ·  {Session.User?.Role}";
    public event Action? LoggedOut;

    public MainViewModel()
    {
        Current = this;
        void Add(string title, string icon, Func<ViewModelBase> create, bool allowed)
        {
            if (allowed) Nav.Add(new NavItem { Title = title, Icon = icon, Create = create });
        }
        Add("Dashboard", "◧", () => new DashboardViewModel(), true);
        Add("Patients", "👤", () => new PatientsViewModel(), Session.Can(Policies.PatientRead));
        Add("New OP Visit", "＋", () => new OpRegistrationViewModel(), Session.Can(Policies.FrontOffice));
        Add(Session.IsDoctor ? "My Patients" : "OP Queue", "☰", () => new OpQueueViewModel(), Session.Can(Policies.ClinicalQueue));
        Add("Appointments", "🗓", () => new AppointmentsViewModel(), Session.Can(Policies.FrontOffice));
        Add("Emergency", "⚠", () => new EmergencyViewModel(), Session.Can(Policies.Emergency));
        Add("In-Patients", "🛏", () => new InpatientViewModel(), Session.Can(Policies.InpatientView));
        Add("Operation Theatre", "✚", () => new OtViewModel(), Session.Can(Policies.InpatientView));
        Add("Laboratory", "🧪", () => new LabViewModel(), Session.Can(Policies.Lab) || Session.Can(Policies.LabValidate));
        Add("Radiology", "🩻", () => new RadiologyViewModel(), Session.Can(Policies.Radiology));
        Add("Pharmacy", "💊", () => new PharmacyViewModel(), Session.Can(Policies.Pharmacy));
        Add("Stores & Purchase", "📦", () => new InventoryViewModel(), Session.Can(Policies.Inventory) || Session.Can(Policies.PurchaseApproval));
        Add("Pharmacy Reports", "📈", () => new PharmacyReportsViewModel(), Session.Can(Policies.PharmacyReports));
        Add("Ward Stock", "🩹", () => new WardStockViewModel(), Session.Can(Policies.WardStock));
        Add("New Bill", "₹", () => new BillingViewModel(), Session.Can(Policies.Billing));
        Add("Bills & Receipts", "🧾", () => new BillsViewModel(), Session.Can(Policies.Billing) || Session.Can(Policies.Reports));
        Add("Reports", "📊", () => new ReportsViewModel(), Session.Can(Policies.Reports) || Session.Can(Policies.Billing));
        Add("Masters", "⚙", () => new MastersViewModel(), Session.Can(Policies.Masters));
        Add("Users", "🔑", () => new UsersViewModel(), Session.Can(Policies.Users));
        Add("Change Password", "🔒", () => new ChangePasswordViewModel(false), true);

        Api.SessionExpired += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => LoggedOut?.Invoke());

        if (Session.User?.MustChangePassword == true) Show(new ChangePasswordViewModel(true), "Change Password");
        else Navigate(Nav[0]);
    }

    [RelayCommand]
    private void Navigate(NavItem item)
    {
        if (Page is ChangePasswordViewModel { Forced: true }) return;   // must set a new password first
        foreach (var n in Nav) n.IsActive = n == item;
        Show(item.Create(), item.Title);
    }

    /// <summary>Opens a page from another page (e.g. "Bill this patient").</summary>
    public void Show(ViewModelBase page, string title)
    {
        Page?.OnLeave();
        Page = page;
        PageTitle = title;
        _ = page.LoadAsync();
    }

    public void GoTo(string navTitle, ViewModelBase page)
    {
        foreach (var n in Nav) n.IsActive = n.Title == navTitle;
        Show(page, navTitle);
    }

    [RelayCommand]
    private void Logout()
    {
        Api.SetToken(null);
        Session.User = null;
        LoggedOut?.Invoke();
    }
}
