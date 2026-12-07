using System.Collections.Generic;
using System.Windows;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Services;

public static class AppLocalizationManager
{
    private static bool _isInitialized = false;
    private static ResourceDictionary? _strings;

    public static void Initialize()
    {
        if (_isInitialized) return;
        _isInitialized = true;

        LocalizationService.OnApplyResources = (lang, dict) =>
        {
            ApplyStringsToWpfResources(dict);
        };

        // Apply initial strings
        ApplyStringsToWpfResources(LocalizationService.Instance.GetCurrentStrings());
    }

    /// <summary>
    /// Los textos van en un diccionario propio que se sustituye de una sola vez. Antes se
    /// cambiaba cada texto por separado en Application.Resources y WPF recorría toda la
    /// interfaz cientos de veces al cambiar de idioma (de ahí el tirón).
    /// </summary>
    private static void ApplyStringsToWpfResources(IReadOnlyDictionary<string, string> dict)
    {
        var res = Application.Current?.Resources;
        if (res == null) return;

        var fresh = new ResourceDictionary();
        foreach (var kvp in dict)
            fresh[kvp.Key] = kvp.Value;

        int index = _strings == null ? -1 : res.MergedDictionaries.IndexOf(_strings);
        if (index >= 0)
            res.MergedDictionaries[index] = fresh;
        else
            res.MergedDictionaries.Add(fresh);
        _strings = fresh;
    }
}
