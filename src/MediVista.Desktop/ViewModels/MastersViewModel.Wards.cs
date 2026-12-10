using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Masters → Wards &amp; beds: bed tariff (categories), wards and beds.</summary>
public partial class MastersViewModel
{
    public ObservableCollection<BedCategoryDto> BedCategoryList { get; } = new();
    public ObservableCollection<WardDto> WardList { get; } = new();
    public ObservableCollection<BedDto> BedList { get; } = new();
    public ObservableCollection<StoreDto> WardStoreOptions { get; } = new();

    [ObservableProperty] private BedCategoryDto? _selectedBedCategory;
    [ObservableProperty] private BedCategoryDto _bedCategoryForm = new();
    [ObservableProperty] private WardDto? _selectedWard;
    [ObservableProperty] private WardDto _wardForm = new();
    [ObservableProperty] private BedDto? _selectedBed;
    [ObservableProperty] private BedDto _bedForm = new();
    [ObservableProperty] private WardDto? _bedFormWard;
    [ObservableProperty] private BedCategoryDto? _bedFormCategory;
    [ObservableProperty] private StoreDto? _wardFormStore;
    public ObservableCollection<IpPackageDto> PackageList { get; } = new();
    [ObservableProperty] private IpPackageDto? _selectedPackage;
    [ObservableProperty] private IpPackageDto _packageForm = new();
    [ObservableProperty] private decimal _packageDays = 1;

    private async Task LoadWards()
    {
        BedCategoryList.Clear();
        foreach (var c in await Api.GetAsync<List<BedCategoryDto>>("api/bed-categories?includeInactive=true")) BedCategoryList.Add(c);
        WardList.Clear();
        foreach (var w in await Api.GetAsync<List<WardDto>>("api/wards?includeInactive=true")) WardList.Add(w);
        WardStoreOptions.Clear();
        WardStoreOptions.Add(new StoreDto { Id = 0, Name = "(none)" });
        foreach (var s in StoreList.Where(s => s.IsActive)) WardStoreOptions.Add(s);
        WardFormStore = WardStoreOptions.FirstOrDefault(s => s.Id == (WardForm.StoreId ?? 0));
        PackageList.Clear();
        foreach (var p in await Api.GetAsync<List<IpPackageDto>>("api/ip-packages?includeInactive=true")) PackageList.Add(p);
        await LoadBeds();
    }

    private async Task LoadBeds()
    {
        BedList.Clear();
        var q = SelectedWard != null ? $"&wardId={SelectedWard.Id}" : "";
        foreach (var b in await Api.GetAsync<List<BedDto>>($"api/beds?includeInactive=true{q}")) BedList.Add(b);
    }

    // ----- IP packages
    partial void OnSelectedPackageChanged(IpPackageDto? v)
    {
        if (v == null) return;
        PackageForm = new IpPackageDto
        {
            Id = v.Id, Code = v.Code, Name = v.Name, Amount = v.Amount, StayDays = v.StayDays, IncludesConsultation = v.IncludesConsultation,
            IncludesProcedures = v.IncludesProcedures, IncludesLab = v.IncludesLab, IncludesRadiology = v.IncludesRadiology, Notes = v.Notes, IsActive = v.IsActive
        };
        PackageDays = v.StayDays;
    }

    [RelayCommand] private void NewPackage() { SelectedPackage = null; PackageForm = new IpPackageDto(); PackageDays = 1; }

    [RelayCommand]
    private Task SavePackage() => RunAsync(async () =>
    {
        PackageForm.StayDays = (int)PackageDays;
        if (PackageForm.Id == 0) await Api.PostAsync<IpPackageDto>("api/ip-packages", PackageForm);
        else await Api.PutAsync<IpPackageDto>($"api/ip-packages/{PackageForm.Id}", PackageForm);
        await LoadWards();
        NewPackage();
    }, "Package saved. Admissions that already have it keep their agreed price.");

    // ----- bed tariff
    partial void OnSelectedBedCategoryChanged(BedCategoryDto? v)
    {
        if (v != null)
            BedCategoryForm = new BedCategoryDto { Id = v.Id, Code = v.Code, Name = v.Name, DailyRate = v.DailyRate, NursingRate = v.NursingRate, IsIntensive = v.IsIntensive, IsActive = v.IsActive };
    }

    [RelayCommand] private void NewBedCategory() { SelectedBedCategory = null; BedCategoryForm = new BedCategoryDto(); }

    [RelayCommand]
    private Task SaveBedCategory() => RunAsync(async () =>
    {
        if (BedCategoryForm.Id == 0) await Api.PostAsync<BedCategoryDto>("api/bed-categories", BedCategoryForm);
        else await Api.PutAsync<BedCategoryDto>($"api/bed-categories/{BedCategoryForm.Id}", BedCategoryForm);
        await LoadWards();
        NewBedCategory();
    }, "Bed tariff saved. New admissions and future bed-days use the new rate.");

    // ----- wards
    partial void OnSelectedWardChanged(WardDto? v)
    {
        if (v != null)
        {
            WardForm = new WardDto { Id = v.Id, Code = v.Code, Name = v.Name, Floor = v.Floor, StoreId = v.StoreId, IsActive = v.IsActive };
            WardFormStore = WardStoreOptions.FirstOrDefault(s => s.Id == (v.StoreId ?? 0));
            BedFormWard = WardList.FirstOrDefault(w => w.Id == v.Id);
        }
        _ = RunAsync(LoadBeds);
    }

    [RelayCommand] private void NewWard() { SelectedWard = null; WardForm = new WardDto(); WardFormStore = WardStoreOptions.FirstOrDefault(); }

    [RelayCommand]
    private Task SaveWard() => RunAsync(async () =>
    {
        WardForm.StoreId = WardFormStore is { Id: > 0 } s ? s.Id : null;
        if (WardForm.Id == 0) await Api.PostAsync<WardDto>("api/wards", WardForm);
        else await Api.PutAsync<WardDto>($"api/wards/{WardForm.Id}", WardForm);
        await LoadWards();
        NewWard();
    }, "Ward saved.");

    // ----- beds
    partial void OnSelectedBedChanged(BedDto? v)
    {
        if (v == null) return;
        BedForm = new BedDto { Id = v.Id, WardId = v.WardId, BedNo = v.BedNo, RoomNo = v.RoomNo, BedCategoryId = v.BedCategoryId, IsActive = v.IsActive };
        BedFormWard = WardList.FirstOrDefault(w => w.Id == v.WardId);
        BedFormCategory = BedCategoryList.FirstOrDefault(c => c.Id == v.BedCategoryId);
    }

    [RelayCommand]
    private void NewBed()
    {
        SelectedBed = null;
        BedForm = new BedDto();
        BedFormWard = SelectedWard != null ? WardList.FirstOrDefault(w => w.Id == SelectedWard.Id) : null;
    }

    [RelayCommand]
    private Task SaveBed()
    {
        if (BedFormWard == null || BedFormCategory == null) { Error = "Choose the ward and the bed category."; return Task.CompletedTask; }
        return SaveBedCore();
    }

    private Task SaveBedCore() => RunAsync(async () =>
    {
        if (BedFormWard == null || BedFormCategory == null) return;
        BedForm.WardId = BedFormWard.Id;
        BedForm.BedCategoryId = BedFormCategory.Id;
        if (BedForm.Id == 0) await Api.PostAsync<BedDto>("api/beds", BedForm);
        else await Api.PutAsync<BedDto>($"api/beds/{BedForm.Id}", BedForm);
        await LoadWards();
        NewBed();
    }, "Bed saved.");
}
