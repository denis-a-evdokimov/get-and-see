using System.Windows;

namespace GetAndSee.Gui;

internal static class ThemeManager
{
    public static void Apply()
    {
        string palette = SystemParameters.HighContrast ? "HighContrast" : "Light";
        ResourceDictionary colors = new()
        {
            Source = new Uri($"Resources/Theme.{palette}.xaml", UriKind.Relative),
        };
        var merged = System.Windows.Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? previous = merged.FirstOrDefault(static dictionary =>
            dictionary.Source?.OriginalString.Contains("Theme.", StringComparison.OrdinalIgnoreCase) == true);
        if (previous is not null)
        {
            merged.Remove(previous);
        }
        merged.Add(colors);

#pragma warning disable WPF0001
        System.Windows.Application.Current.ThemeMode = ThemeMode.Light;
#pragma warning restore WPF0001
    }
}
