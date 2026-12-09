using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;

namespace MediVista.Desktop.Services;

/// <summary>Small modal dialogs: confirm, and ask for a reason / amount.</summary>
public static class Dialogs
{
    private static Window? Owner =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public static async Task<bool> ConfirmAsync(string title, string message, string ok = "Yes")
    {
        var result = false;
        var w = Make(title, out var panel, out var buttons);
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        buttons.Children.Add(Btn("Cancel", () => w.Close()));
        buttons.Children.Add(Btn(ok, () => { result = true; w.Close(); }, primary: true));
        await Show(w);
        return result;
    }

    /// <summary>Asks for text (e.g. a cancel reason). Returns null if cancelled.</summary>
    public static async Task<string?> PromptAsync(string title, string message, string? initial = null, bool required = true)
    {
        string? result = null;
        var w = Make(title, out var panel, out var buttons);
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var box = new TextBox { Text = initial, AcceptsReturn = false };
        var err = new TextBlock { Foreground = Brushes.Firebrick, IsVisible = false, Text = "This is required." };
        panel.Children.Add(box);
        panel.Children.Add(err);
        buttons.Children.Add(Btn("Cancel", () => w.Close()));
        buttons.Children.Add(Btn("OK", () =>
        {
            if (required && string.IsNullOrWhiteSpace(box.Text)) { err.IsVisible = true; return; }
            result = box.Text?.Trim() ?? "";
            w.Close();
        }, primary: true));
        w.Opened += (_, _) => box.Focus();
        await Show(w);
        return result;
    }

    public static async Task InfoAsync(string title, string message)
    {
        var w = Make(title, out var panel, out var buttons);
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        buttons.Children.Add(Btn("OK", () => w.Close(), primary: true));
        await Show(w);
    }

    private static Window Make(string title, out StackPanel panel, out StackPanel buttons)
    {
        panel = new StackPanel { Spacing = 10, Margin = new Thickness(20) };
        buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 0, 20, 16) };
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(panel);
        return new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = root, ShowInTaskbar = false
        };
    }

    private static Button Btn(string text, Action click, bool primary = false)
    {
        var b = new Button { Content = text, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = primary, IsCancel = !primary };
        if (primary) b.Classes.Add("primary");
        b.Click += (_, _) => click();
        return b;
    }

    private static Task Show(Window w) => Owner != null ? w.ShowDialog(Owner) : ShowStandalone(w);

    private static Task ShowStandalone(Window w)
    {
        var tcs = new TaskCompletionSource();
        w.Closed += (_, _) => tcs.TrySetResult();
        w.Show();
        return tcs.Task;
    }
}
