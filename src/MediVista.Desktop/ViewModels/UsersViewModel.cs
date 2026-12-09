using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

public partial class UsersViewModel : ViewModelBase
{
    public ObservableCollection<UserDto> Users { get; } = new();
    public List<DepartmentDto> Departments { get; private set; } = new();

    [ObservableProperty] private UserDto? _selected;
    [ObservableProperty] private SaveUserRequest _form = new();
    [ObservableProperty] private DepartmentDto? _department;
    [ObservableProperty] private int _editingId;

    public bool IsNew => EditingId == 0;

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Departments = await Lookups.Departments();
        OnPropertyChanged(nameof(Departments));
        await Reload();
    });

    private async Task Reload()
    {
        Users.Clear();
        foreach (var u in await Api.GetAsync<List<UserDto>>("api/users")) Users.Add(u);
    }

    partial void OnSelectedChanged(UserDto? value)
    {
        if (value == null) return;
        EditingId = value.Id;
        Form = new SaveUserRequest { Username = value.Username, FullName = value.FullName, Email = value.Email, Phone = value.Phone, Role = value.Role, DepartmentId = value.DepartmentId, IsActive = value.IsActive };
        Department = Departments.FirstOrDefault(d => d.Id == value.DepartmentId);
        OnPropertyChanged(nameof(IsNew));
    }

    [RelayCommand]
    private void New()
    {
        Selected = null; EditingId = 0; Department = null;
        Form = new SaveUserRequest();
        OnPropertyChanged(nameof(IsNew));
    }

    [RelayCommand]
    private Task Save() => RunAsync(async () =>
    {
        Form.DepartmentId = Department?.Id;
        if (IsNew) await Api.PostAsync<UserDto>("api/users", Form);
        else await Api.PutAsync<UserDto>($"api/users/{EditingId}", Form);
        await Reload();
        if (IsNew) New();
    }, IsNew ? "User created. They must change the password at first login." : "User saved.");

    [RelayCommand]
    private async Task ResetPassword()
    {
        if (IsNew) return;
        var p = await Dialogs.PromptAsync("Reset password", $"New temporary password for {Form.Username} (min 8 characters, letters and numbers):");
        if (p == null) return;
        await RunAsync(() => Api.PostAsync($"api/users/{EditingId}/reset-password", new ResetPasswordRequest { NewPassword = p }),
            "Password reset. The user must change it at next login.");
    }
}

public partial class ChangePasswordViewModel : ViewModelBase
{
    public bool Forced { get; }
    [ObservableProperty] private string _current = "";
    [ObservableProperty] private string _new = "";
    [ObservableProperty] private string _confirm = "";

    public string Intro => Forced
        ? "For security, set your own password before using MediVista."
        : "Choose a password with at least 8 characters including letters and numbers.";

    public ChangePasswordViewModel(bool forced) => Forced = forced;

    [RelayCommand]
    private async Task Save()
    {
        if (New != Confirm) { Error = "The new passwords do not match."; return; }
        if (await RunAsync(() => Api.PostAsync("api/auth/change-password", new ChangePasswordRequest { CurrentPassword = Current, NewPassword = New }),
                "Password changed."))
        {
            Current = New = Confirm = "";
            if (Session.User != null) Session.User.MustChangePassword = false;
            if (Forced && MainViewModel.Current is { } main) main.NavigateCommand.Execute(main.Nav[0]);
        }
    }
}
