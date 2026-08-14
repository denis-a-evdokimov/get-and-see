using System.Windows;

namespace GetAndSee.Gui;

internal static class Localization
{
    public static void Apply(string language)
    {
        string supported = language.Equals("tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
        ResourceDictionary dictionary = new()
        {
            Source = new Uri($"Resources/Strings.{supported}.xaml", UriKind.Relative),
        };
        var merged = System.Windows.Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? old = merged.FirstOrDefault(static item =>
            item.Source?.OriginalString.Contains("Strings.", StringComparison.OrdinalIgnoreCase) == true);
        if (old is not null)
        {
            merged.Remove(old);
        }
        merged.Insert(0, dictionary);
    }
}
