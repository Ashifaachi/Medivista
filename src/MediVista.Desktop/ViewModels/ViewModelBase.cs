using CommunityToolkit.Mvvm.ComponentModel;
using MediVista.Desktop.Services;

namespace MediVista.Desktop.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    protected static ApiClient Api => Session.Api;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _info;

    /// <summary>Runs server work with a busy flag and shows any error message on the page.</summary>
    protected async Task<bool> RunAsync(Func<Task> work, string? success = null)
    {
        Error = null;
        Info = null;
        IsBusy = true;
        try
        {
            await work();
            if (success != null) Info = success;
            return true;
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception ex) { Error = "Unexpected error: " + ex.Message; }
        finally { IsBusy = false; }
        return false;
    }

    /// <summary>Called when the page is opened.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>Called when the user moves to another page (stop timers here).</summary>
    public virtual void OnLeave() { }
}
