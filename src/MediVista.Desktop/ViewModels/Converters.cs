using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MediVista.Desktop.ViewModels;

public static class Converters
{
    /// <summary>Red for critical lab values, dark amber otherwise.</summary>
    public static readonly IValueConverter CriticalBrush =
        new FuncValueConverter<bool, IBrush>(critical => critical ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#B54708")));

    /// <summary>Red when true (short stock, expired, below reorder), normal text otherwise.</summary>
    public static readonly IValueConverter WarnBrush =
        new FuncValueConverter<bool, IBrush>(warn => warn ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#344054")));
}
