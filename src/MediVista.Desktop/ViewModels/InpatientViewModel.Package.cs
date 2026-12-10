using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>In-Patients → account: put a fixed-price package on the admission.</summary>
public partial class InpatientViewModel
{
    public ObservableCollection<IpPackageDto> Packages { get; } = new();
    [ObservableProperty] private IpPackageDto? _chargePackage;

    public string PackageText => SelectedAdmission?.PackageText is { } t
        ? $"Package: {t}{(SelectedAdmission.PackageNote is { } n ? $" ({n})" : "")}"
        : "No package — itemised billing";
    public bool ShowRemovePackage => ShowCharging && SelectedAdmission?.PackageId != null;

    [RelayCommand]
    private async Task ApplyPackage()
    {
        if (SelectedAdmission == null || ChargePackage == null) return;
        var p = ChargePackage;
        var text = await Dialogs.PromptAsync("Package", $"{p.Name}\nIncludes: {p.IncludesText}.\n\nPrice ₹ (a different price needs a Manager):",
            p.Amount.ToString("0.00", CultureInfo.InvariantCulture));
        if (text == null) return;
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)) { Error = "Enter the price as a number."; return; }
        string? note = null;
        if (amount != p.Amount)
        {
            note = await Dialogs.PromptAsync("Package price", $"List price is ₹ {p.Amount:0.00}. Why ₹ {amount:0.00}?");
            if (note == null) return;
        }
        await SetPackage(new IpPackageRequest { PackageId = p.Id, Amount = amount, Note = note }, $"Package '{p.Name}' applied.");
    }

    [RelayCommand]
    private async Task RemovePackage()
    {
        if (SelectedAdmission?.PackageId == null) return;
        var why = await Dialogs.PromptAsync("Remove package", "Bill this admission item by item instead?\nReason:");
        if (why == null) return;
        await SetPackage(new IpPackageRequest { Note = why }, "Package removed — itemised billing.");
    }

    private Task SetPackage(IpPackageRequest r, string msg)
    {
        var id = SelectedAdmission!.Id;
        return RunAsync(async () =>
        {
            var a = await Api.PutAsync<AdmissionDto>($"api/admissions/{id}/package", r);
            await Reload(a);
            ChargePackage = null;
        }, msg);
    }
}
