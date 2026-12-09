using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    [ObservableProperty] private string _serverUrl = Session.Config.ServerUrl;
    [ObservableProperty] private string _username = Session.Config.LastUsername ?? "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _showServer;

    public event Action? LoggedIn;

    [RelayCommand]
    private void ToggleServer() => ShowServer = !ShowServer;

    [RelayCommand]
    private async Task Login()
    {
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            Error = "Enter username and password.";
            return;
        }
        if (!Uri.TryCreate(ServerUrl.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            Error = "Server address must start with http:// or https://";
            ShowServer = true;
            return;
        }
        var ok = await RunAsync(async () =>
        {
            Api.Configure(ServerUrl.Trim());
            Api.SetToken(null);
            var r = await Api.PostAsync<LoginResponse>("api/auth/login", new LoginRequest { Username = Username.Trim(), Password = Password });
            Api.SetToken(r.Token);
            Session.User = r.User;
            Session.Hospital = await Api.GetAsync<HospitalSettingDto>("api/settings");
            Session.Config.ServerUrl = ServerUrl.Trim();
            Session.Config.LastUsername = Username.Trim();
            Session.Config.Save();
        });
        if (ok)
        {
            Password = "";
            LoggedIn?.Invoke();
        }
    }
}
