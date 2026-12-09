using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MediVista.Desktop.ViewModels;

public static class Converters
{
    /// <summary>Red for critical lab values, dark amber otherwise.</summary>
    public static readonly IValueConverter CriticalBrush =
        new FuncValueConverter<bool, IBrush>(critical => critical ? new SolidColorBrush(Color.Parse("#C01048")) : new SolidColorBrush(Color.Parse("#B54708")));
}
