using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _loggingOut;

    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel();
        DataContext = vm;
        vm.LoggedOut += () =>
        {
            if (_loggingOut) return;
            _loggingOut = true;
            var login = new LoginWindow();
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow = login;
            login.Show();
            Close();
        };
        Closed += (_, _) =>
        {
            if (!_loggingOut && Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
                d.Shutdown();
        };
    }
}
