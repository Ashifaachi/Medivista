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

    /// <summary>Red for readings outside the normal range, normal text otherwise.</summary>
    public static readonly IValueConverter AlertBrush =
        new FuncValueConverter<bool, IBrush>(bad => bad ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#101828")));

    /// <summary>Stopped / completed drug orders are dimmed.</summary>
    public static readonly IValueConverter ActiveOpacity = new FuncValueConverter<bool, double>(active => active ? 1.0 : 0.5);

    /// <summary>Struck-out notes are dimmed.</summary>
    public static readonly IValueConverter StruckOpacity = new FuncValueConverter<bool, double>(struck => struck ? 0.55 : 1.0);

    public static readonly IValueConverter StrikeThrough =
        new FuncValueConverter<bool, TextDecorationCollection?>(struck => struck ? TextDecorations.Strikethrough : null);

    /// <summary>Triage colour for the casualty board.</summary>
    public static readonly IValueConverter TriageBrush = new FuncValueConverter<MediVista.Shared.TriageLevel, IBrush>(t => new SolidColorBrush(Color.Parse(t switch
    {
        MediVista.Shared.TriageLevel.Red => "#D92D20",
        MediVista.Shared.TriageLevel.Orange => "#E8590C",
        MediVista.Shared.TriageLevel.Yellow => "#CA8504",
        MediVista.Shared.TriageLevel.Green => "#039855",
        _ => "#101828"
    })));
}
