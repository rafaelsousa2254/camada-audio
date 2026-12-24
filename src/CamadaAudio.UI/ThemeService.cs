using System.IO;
using System.Windows;

namespace CamadaAudio.UI;

/// <summary>
/// Troca o tema claro/escuro em runtime permutando o dicionário mesclado em
/// <c>Themes/DarkTheme.xaml</c> ↔ <c>Themes/LightTheme.xaml</c>. A escolha fica
/// persistida em <c>%LocalAppData%\CamadaAudio\theme.txt</c>.
/// </summary>
public static class ThemeService
{
    private static readonly string PreferenceFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CamadaAudio", "theme.txt");

    public static bool IsLight { get; private set; }

    public static event EventHandler? Changed;

    /// <summary>Lê a preferência salva e aplica o tema correspondente.</summary>
    public static void Initialize()
    {
        try
        {
            IsLight = File.Exists(PreferenceFile) &&
                      string.Equals(File.ReadAllText(PreferenceFile).Trim(), "light", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            IsLight = false;
        }

        Apply();
    }

    public static void Set(bool light)
    {
        if (IsLight == light) return;
        IsLight = light;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferenceFile)!);
            File.WriteAllText(PreferenceFile, light ? "light" : "dark");
        }
        catch
        {
            // Sem persistência o tema ainda vale para a sessão atual.
        }

        Apply();
    }

    public static void Toggle() => Set(!IsLight);

    private static void Apply()
    {
        if (Application.Current is not { } app) return;

        var dictionaries = app.Resources.MergedDictionaries;
        var current = dictionaries.FirstOrDefault(d =>
            d.Source?.OriginalString.EndsWith("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) == true ||
            d.Source?.OriginalString.EndsWith("LightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var next = new ResourceDictionary
        {
            Source = new Uri($"Themes/{(IsLight ? "Light" : "Dark")}Theme.xaml", UriKind.Relative)
        };

        if (current is null)
        {
            dictionaries.Add(next);
        }
        else
        {
            dictionaries.Insert(dictionaries.IndexOf(current), next);
            dictionaries.Remove(current);
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }
}
