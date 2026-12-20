namespace SpaceOpera.Ui;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

/// <summary>
/// Options d'affichage (n° 1395, 1396, 1424 ; planche 2 d'ART) : clair ou sombre, palette contrastée, lecture
/// confortable. Elles valent pour toute l'application et se règlent depuis la barre d'options. La bascule plateau ou
/// carte (n° 1419, 1420) n'a pas de sens sur la carte tactique, qui reste à plat : elle viendra avec les écrans de gestion.
/// </summary>
public static class DisplayOptions
{
    /// <summary>Fond clair (faux-blanc) au lieu du fond sombre (faux-noir) par défaut des capteurs (n° 389).</summary>
    public static bool Light { get; private set; }
    /// <summary>Palette contrastée : les teintes d'Okabe et Ito remplacent celles du pool (n° 1424).</summary>
    public static bool Contrast { get; private set; }
    /// <summary>Lecture confortable : sans empattement, ni italique ni capitales, interligne 1,5, corps relevé (n° 1424).</summary>
    public static bool Comfortable { get; private set; }

    public static event Action? Changed;

    /// <summary>Lit et retire des arguments les options du rendu sans écran : --clair, --contraste, --confortable.</summary>
    public static string[] Parse(string[] args)
    {
        Set(args.Contains("--clair"), args.Contains("--contraste"), args.Contains("--confortable"));
        return [.. args.Where(a => a is not ("--clair" or "--contraste" or "--confortable"))];
    }

    public static void Set(bool light, bool contrast, bool comfortable)
    {
        Light = light;
        Contrast = contrast;
        Comfortable = comfortable;
        if (Application.Current is { } app) app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        Changed?.Invoke();
    }

    /// <summary>Corps du texte courant ; relevé en lecture confortable.</summary>
    public static double TextSize(double standard) => Comfortable ? standard + 2 : standard;

    /// <summary>Police des textes longs (fiche, journal) : chasse fixe en standard, sans empattement en lecture confortable.</summary>
    public static FontFamily TextFont => Comfortable ? FontFamily.Default : new FontFamily("monospace");

    /// <summary>Barre d'options (planche 2) : bascule clair ou sombre, puis les deux cases à cocher.</summary>
    public static Control Bar()
    {
        var light = new RadioButton { Content = "Clair", GroupName = "theme", IsChecked = Light };
        var dark = new RadioButton { Content = "Sombre", GroupName = "theme", IsChecked = !Light };
        var contrast = new CheckBox { Content = "Palette contrastée", IsChecked = Contrast };
        var comfortable = new CheckBox { Content = "Lecture confortable", IsChecked = Comfortable };
        void Apply() => Set(light.IsChecked == true, contrast.IsChecked == true, comfortable.IsChecked == true);
        light.IsCheckedChanged += (_, _) => Apply();
        contrast.IsCheckedChanged += (_, _) => Apply();
        comfortable.IsCheckedChanged += (_, _) => Apply();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.AddRange([light, dark, contrast, comfortable]);
        return bar;
    }
}
