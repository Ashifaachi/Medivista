using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        var vm = new LoginViewModel();
        DataContext = vm;
        vm.LoggedIn += () =>
        {
            var main = new MainWindow();
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow = main;
            main.Show();
            Close();
        };
        Opened += (_, _) => (string.IsNullOrEmpty(vm.Username) ? this.FindControl<TextBox>("UserBox") : this.FindControl<TextBox>("PassBox"))?.Focus();
        Closed += (_, _) =>
        {
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d && d.MainWindow == this)
                d.Shutdown();
        };
    }
}
