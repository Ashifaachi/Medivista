using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MediVista.Desktop.Services;
using MediVista.Shared;

namespace MediVista.Desktop.ViewModels;

/// <summary>In-Patients → Discharge summary: the doctor writes it, finalises at discharge; anyone on the ward can print it.</summary>
public partial class InpatientViewModel
{
    public const int SummaryTab = 4;

    [ObservableProperty] private DischargeSummaryDto? _summary;
    [ObservableProperty] private DateTime? _summaryFollowUp;
    public ObservableCollection<PrescriptionItemDto> SummaryMeds { get; } = new();
    private int? _summaryFor;

    public bool CanEditSummary => CanAdvise && Summary is { IsFinal: false } && SelectedAdmission?.Status != AdmissionStatus.Cancelled;
    public bool CanFinalizeSummary => CanEditSummary && SelectedAdmission?.Status is AdmissionStatus.DischargeAdvised or AdmissionStatus.Discharged;
    public bool CanReopenSummary => Session.User?.Role == Roles.Admin && Summary is { IsFinal: true };
    public string SummaryHeader => SelectedAdmission == null ? "Select an in-patient on the In-patients tab." :
        $"{SelectedAdmission.PatientName} · {SelectedAdmission.IpNo} · {SelectedAdmission.StatusLabel}" +
        (SelectedAdmission.DischargeType == DischargeType.Death ? " · DEATH SUMMARY" : "");

    private void SummaryTabOpened(int value)
    {
        if (value == SummaryTab && SelectedAdmission is { } a && _summaryFor != a.Id) _ = RunAsync(() => LoadSummary(a.Id));
        if (value == SummaryTab && SelectedAdmission == null) { Summary = null; RefreshSummaryFlags(); }
    }

    private async Task LoadSummary(int admissionId)
    {
        ShowSummary(await Api.GetAsync<DischargeSummaryDto>($"api/admissions/{admissionId}/discharge-summary"));
        _summaryFor = admissionId;
    }

    private void ShowSummary(DischargeSummaryDto d)
    {
        Summary = d;
        SummaryFollowUp = d.FollowUpDate?.ToDateTime(TimeOnly.MinValue);
        SummaryMeds.Clear();
        foreach (var m in d.Medications) SummaryMeds.Add(m);
        RefreshSummaryFlags();
    }

    private void RefreshSummaryFlags()
    {
        OnPropertyChanged(nameof(CanEditSummary));
        OnPropertyChanged(nameof(CanReopenSummary));
        OnPropertyChanged(nameof(CanFinalizeSummary));
        OnPropertyChanged(nameof(SummaryHeader));
    }

    private DischargeSummaryDto SummaryInput(bool allergyOverride = false)
    {
        var d = Summary!;
        d.FollowUpDate = SummaryFollowUp is { } f ? DateOnly.FromDateTime(f) : null;
        d.Medications = SummaryMeds.Where(m => !string.IsNullOrWhiteSpace(m.DrugName)).ToList();
        d.AllergyOverride = allergyOverride;
        return d;
    }

    [RelayCommand] private void AddSummaryMed() => SummaryMeds.Add(new PrescriptionItemDto { Route = "Oral" });
    [RelayCommand] private void RemoveSummaryMed(PrescriptionItemDto m) => SummaryMeds.Remove(m);

    /// <summary>Starts the discharge medicines from the medicines the patient got from the pharmacy during the stay.</summary>
    [RelayCommand]
    private Task CopyIpMedicines() => SelectedAdmission == null ? Task.CompletedTask : RunAsync(async () =>
    {
        var acc = Account ?? await Api.GetAsync<IpAccountDto>($"api/admissions/{SelectedAdmission.Id}/account");
        var added = 0;
        foreach (var name in acc.PharmacyBills.SelectMany(b => b.Medicines).Distinct())
            if (SummaryMeds.All(m => !string.Equals(m.DrugName, name, StringComparison.OrdinalIgnoreCase)))
            {
                SummaryMeds.Add(new PrescriptionItemDto { DrugName = name, Route = "Oral" });
                added++;
            }
        Info = added == 0 ? "No new medicines from the IP pharmacy bills." : $"{added} medicines added — fill in dose, frequency and days.";
    });

    [RelayCommand]
    private Task SaveSummary() => SelectedAdmission == null || Summary == null ? Task.CompletedTask : RunAsync(async () =>
        ShowSummary(await Api.PutAsync<DischargeSummaryDto>($"api/admissions/{SelectedAdmission.Id}/discharge-summary", SummaryInput())),
        "Draft saved.");

    [RelayCommand]
    private async Task FinalizeSummary()
    {
        if (SelectedAdmission == null || Summary == null) return;
        if (!await Dialogs.ConfirmAsync("Finalise summary", "Finalise the discharge summary? After this only Admin can reopen it.", "Finalise")) return;
        var id = SelectedAdmission.Id;
        try
        {
            IsBusy = true; Error = null; Info = null;
            ShowSummary(await Api.PostAsync<DischargeSummaryDto>($"api/admissions/{id}/discharge-summary/finalize", SummaryInput()));
            Info = "Discharge summary finalised.";
        }
        catch (ApiException ex) when (ex.Message.Contains("ALLERGY WARNING"))
        {
            IsBusy = false;
            if (!await Dialogs.ConfirmAsync("Allergy warning", ex.Message.Replace("ALLERGY WARNING: ", "") +
                    "\n\nKeep the medicine anyway? This is recorded in the audit log.", "Keep and finalise")) return;
            await RunAsync(async () => ShowSummary(await Api.PostAsync<DischargeSummaryDto>($"api/admissions/{id}/discharge-summary/finalize", SummaryInput(true))),
                "Discharge summary finalised.");
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ReopenSummary()
    {
        if (SelectedAdmission == null) return;
        var reason = await Dialogs.PromptAsync("Reopen summary", "Why is the final summary reopened?");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await RunAsync(async () => ShowSummary(await Api.PostAsync<DischargeSummaryDto>(
            $"api/admissions/{SelectedAdmission.Id}/discharge-summary/reopen", new ReasonRequest { Reason = reason })), "Summary reopened for correction.");
    }

    [RelayCommand]
    private Task PrintSummary() => SelectedAdmission is not { } a ? Task.CompletedTask :
        RunAsync(() => Api.OpenPrintAsync($"api/print/discharge-summary/{a.Id}", "Summary" + a.IpNo));
}
