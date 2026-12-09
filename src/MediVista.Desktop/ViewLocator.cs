using Avalonia.Controls;
using Avalonia.Controls.Templates;
using MediVista.Desktop.ViewModels;

namespace MediVista.Desktop;

/// <summary>Finds the view for a view model by name: FooViewModel -> FooView.</summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (data is null) return null;
        var name = data.GetType().FullName!.Replace(".ViewModels.", ".Views.").Replace("ViewModel", "View");
        var type = Type.GetType(name);
        return type != null ? (Control)Activator.CreateInstance(type)! : new TextBlock { Text = "View not found: " + name };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
