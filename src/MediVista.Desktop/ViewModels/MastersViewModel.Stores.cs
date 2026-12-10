using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>Masters → Stores: pharmacy, central store and ward / department stores.</summary>
public partial class MastersViewModel
{
    public ObservableCollection<StoreDto> StoreList { get; } = new();
    public StoreType[] StoreTypes { get; } = Enum.GetValues<StoreType>();
    [ObservableProperty] private StoreDto? _selectedStoreItem;
    [ObservableProperty] private StoreDto _storeForm = new();

    private async Task LoadStores()
    {
        StoreList.Clear();
        foreach (var s in await Api.GetAsync<List<StoreDto>>("api/stores?includeInactive=true")) StoreList.Add(s);
    }

    partial void OnSelectedStoreItemChanged(StoreDto? value)
    {
        if (value != null)
            StoreForm = new StoreDto { Id = value.Id, Code = value.Code, Name = value.Name, Type = value.Type, DepartmentId = value.DepartmentId, IsActive = value.IsActive };
    }

    [RelayCommand]
    private void NewStore() { SelectedStoreItem = null; StoreForm = new StoreDto { Type = StoreType.SubStore }; }

    [RelayCommand]
    private Task SaveStore() => RunAsync(async () =>
    {
        if (StoreForm.Id == 0) await Api.PostAsync<StoreDto>("api/stores", StoreForm);
        else await Api.PutAsync<StoreDto>($"api/stores/{StoreForm.Id}", StoreForm);
        await LoadStores();
        NewStore();
    }, "Store saved.");
}
