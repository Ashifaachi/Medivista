using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MediVista.Desktop.ViewModels;

public static class Converters
{
    /// <summary>Red for critical lab values, dark amber otherwise.</summary>
    public static readonly IValueConverter CriticalBrush =
        new FuncValueConverter<bool, IBrush>(critical => critical ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#B54708")));

    /// <summary>Bed board tile colour: free green, occupied blue, discharge advised amber, cleaning peach, blocked grey.</summary>
    public static readonly IValueConverter BedBrush =
        new FuncValueConverter<MediVista.Shared.BedDto?, IBrush>(b => new SolidColorBrush(Color.Parse(b switch
        {
            null => "#FFFFFF",
            { Status: MediVista.Shared.BedStatus.Occupied, DischargeAdvised: true } => "#FEF0C7",
            { Status: MediVista.Shared.BedStatus.Occupied } => "#D1E9FF",
            { Status: MediVista.Shared.BedStatus.Available } => "#D1FADF",
            { Status: MediVista.Shared.BedStatus.Cleaning } => "#FFEAD5",
            _ => "#EAECF0"
        })));

    /// <summary>Red when true (short stock, expired, below reorder), normal text otherwise.</summary>
    public static readonly IValueConverter WarnBrush =
        new FuncValueConverter<bool, IBrush>(warn => warn ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#344054")));
}
