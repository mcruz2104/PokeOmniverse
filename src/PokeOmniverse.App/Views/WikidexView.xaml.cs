#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeOmniverse.App.Controls;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class WikidexView : UserControl
{
    private readonly WikidexService _service = WikidexService.Instance;
    private List<WikidexPokemon> _currentList = new();
    private bool _isLoaded = false;

    public WikidexView()
    {
        InitializeComponent();
        Loaded += WikidexView_Loaded;
    }

    private void WikidexView_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded) return;
        _isLoaded = true;

        InitFilters();
        LoadPokemonData();

        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged(AppLanguage lang)
    {
        Dispatcher.Invoke(() =>
        {
            RefreshFilterLabels();
            ApplyFilter();
            LstPokemon.Items.Refresh();
            if (LstPokemon.SelectedItem is WikidexPokemon current)
            {
                DisplayPokemon(current);
            }
        });
    }

    private void InitFilters()
    {
        // Generation filter
        CmbGenFilter.Items.Clear();
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = LocalizationService.Instance.GetString("Loc_WikidexFilterAllGens"), Tag = 0 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 1 (Kanto)", Tag = 1 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 2 (Johto)", Tag = 2 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 3 (Hoenn)", Tag = 3 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 4 (Sinnoh)", Tag = 4 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 5 (Unova)", Tag = 5 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 6 (Kalos)", Tag = 6 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 7 (Alola)", Tag = 7 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 8 (Galar)", Tag = 8 });
        CmbGenFilter.Items.Add(new ComboBoxItem { Content = "Gen 9 (Paldea)", Tag = 9 });
        CmbGenFilter.SelectedIndex = 0;

        // Type filter
        CmbTypeFilter.Items.Clear();
        CmbTypeFilter.Items.Add(new ComboBoxItem { Content = LocalizationService.Instance.GetString("Loc_WikidexFilterAllTypes"), Tag = "" });
        var types = new[]
        {
            "Normal", "Fuego", "Agua", "Planta", "Eléctrico", "Hielo",
            "Lucha", "Veneno", "Tierra", "Volador", "Psíquico", "Bicho",
            "Roca", "Fantasma", "Dragón", "Acero", "Siniestro", "Hada"
        };
        foreach (var t in types)
        {
            CmbTypeFilter.Items.Add(new ComboBoxItem { Content = t, Tag = t });
        }
        CmbTypeFilter.SelectedIndex = 0;
        RefreshFilterLabels();
    }

    /// <summary>Textos de los filtros en el idioma activo (el valor de cada opción no cambia).</summary>
    private void RefreshFilterLabels()
    {
        var L = LocalizationService.Instance;
        if (CmbGenFilter.Items.Count > 0 && CmbGenFilter.Items[0] is ComboBoxItem g) g.Content = L.GetString("Loc_WikidexFilterAllGens");
        if (CmbTypeFilter.Items.Count > 0 && CmbTypeFilter.Items[0] is ComboBoxItem t) t.Content = L.GetString("Loc_WikidexFilterAllTypes");
        bool en = L.CurrentLanguage == AppLanguage.English;
        foreach (var item in CmbTypeFilter.Items)
            if (item is ComboBoxItem c && c.Tag is string es && es.Length > 0)
                c.Content = en ? TypeColors.GetEnglishName(es) : es;
    }

    private void LoadPokemonData()
    {
        _currentList = _service.GetAllPokemon().ToList();
        LstPokemon.ItemsSource = _currentList;
        TxtTotalPokemonCount.Text = $"{_currentList.Count} / 1025 Pokémon";
        TxtFilteredCount.Text = string.Format(LocalizationService.Instance.GetString("Loc_WikidexLoadedCount"), _currentList.Count);

        if (_currentList.Count > 0)
        {
            LstPokemon.SelectedIndex = 0;
        }
    }

    private void ApplyFilter()
    {
        string search = TxtSearchPokemon?.Text ?? "";
        int gen = 0;
        if (CmbGenFilter?.SelectedItem is ComboBoxItem genItem && genItem.Tag is int g)
        {
            gen = g;
        }

        string type = "";
        if (CmbTypeFilter?.SelectedItem is ComboBoxItem typeItem && typeItem.Tag is string t)
        {
            type = t;
        }

        _currentList = _service.Filter(search, gen > 0 ? gen : null, !string.IsNullOrEmpty(type) ? type : null);
        if (LstPokemon != null)
        {
            LstPokemon.ItemsSource = _currentList;
            if (TxtFilteredCount != null)
            {
                TxtFilteredCount.Text = string.Format(LocalizationService.Instance.GetString("Loc_WikidexLoadedCount"), _currentList.Count);
            }

            if (_currentList.Count > 0 && LstPokemon.SelectedItem == null)
            {
                LstPokemon.SelectedIndex = 0;
            }
        }
    }

    private void TxtSearchPokemon_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void CmbFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoaded)
        {
            ApplyFilter();
        }
    }

    private void LstPokemon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstPokemon.SelectedItem is WikidexPokemon poke)
        {
            DisplayPokemon(poke);
        }
    }

    public void SelectPokemon(int speciesId)
    {
        var target = _service.GetPokemon(speciesId);
        if (target != null)
        {
            // Reset filters if target is not in current filtered list
            if (!_currentList.Contains(target))
            {
                TxtSearchPokemon.Text = "";
                CmbGenFilter.SelectedIndex = 0;
                CmbTypeFilter.SelectedIndex = 0;
                ApplyFilter();
            }

            LstPokemon.SelectedItem = target;
            LstPokemon.ScrollIntoView(target);
            DisplayPokemon(target);
        }
    }

    private void DisplayPokemon(WikidexPokemon poke)
    {
        // Header
        TxtFormattedId.Text = poke.FormattedId;
        bool isEs = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish;
        TxtSpeciesName.Text = isEs ? poke.NameEs : poke.NameEn;
        TxtSpeciesAltName.Text = isEs ? $"{poke.NameEn} (Inglés)" : $"{poke.NameEs} (Spanish)";
        TxtGenBadge.Text = poke.GenDisplay;
        TxtHeaderBst.Text = poke.Bst.ToString();

        // Types
        BrdType1.Type = poke.Type1;

        if (poke.HasType2)
        {
            BrdType2.Visibility = Visibility.Visible;
            BrdType2.Type = poke.Type2;
        }
        else
        {
            BrdType2.Visibility = Visibility.Collapsed;
        }

        // Icono pixel (mismo marco que en el resto del programa)
        PokeIcon.SetSpecies(ImgArtwork, poke.Id);

        // Abilities
        AbilitiesItemsControl.ItemsSource = null;
        AbilitiesItemsControl.ItemsSource = poke.Abilities;

        // Role Badge calculation
        string offense = poke.Atk > poke.SpA + 15 ? (isEs ? "Físico" : "Physical") : (poke.SpA > poke.Atk + 15 ? (isEs ? "Especial" : "Special") : (isEs ? "Mixto" : "Mixed"));
        string style = "";
        if (poke.Spe >= 100) style = isEs ? " • Rápido" : " • Fast";
        else if (poke.Hp >= 90 && (poke.Def >= 85 || poke.SpD >= 85)) style = isEs ? " • Defensivo" : " • Defensive";
        else if (poke.Def >= 100 || poke.SpD >= 100) style = isEs ? " • Muralla" : " • Wall";
        else if (poke.Spe <= 50) style = isEs ? " • Lento" : " • Slow";
        TxtRoleBadge.Text = $"{offense}{style}";

        // Base Stats Bars with Wikidex Color coding
        RenderStatsTable(poke);

        // Defensive Type Matchups (solo debilidades, resistencias e inmunidades)
        RenderDefensiveMatchups(poke.DefensiveMatchups);

        // Evolutions
        EvolutionItemsControl.ItemsSource = null;
        EvolutionItemsControl.ItemsSource = poke.Evolutions;

        // Learnset & Search Filter
        _currentLearnset = poke.Learnset;
        TxtSearchMoves.Text = string.Empty;
        FilterLearnset();

        // Scroll back to top
        DetailScrollViewer.ScrollToTop();
    }

    private List<WikidexMoveEntry> _currentLearnset = new();

    private void TxtSearchMoves_TextChanged(object sender, TextChangedEventArgs e)
    {
        FilterLearnset();
    }

    private void FilterLearnset()
    {
        string query = TxtSearchMoves?.Text?.Trim().ToLowerInvariant() ?? "";
        if (string.IsNullOrEmpty(query))
        {
            LearnsetItemsControl.ItemsSource = null;
            LearnsetItemsControl.ItemsSource = _currentLearnset;
            TxtMoveCount.Text = $"{_currentLearnset.Count} {LocalizationService.Pick("movimientos", "moves")}";
            return;
        }

        var filtered = _currentLearnset.Where(m =>
            m.MoveName.ToLowerInvariant().Contains(query) ||
            m.MoveNameEn.ToLowerInvariant().Contains(query) ||
            m.MoveTypeEs.ToLowerInvariant().Contains(query) ||
            m.MoveType.ToLowerInvariant().Contains(query) ||
            m.CategoryEs.ToLowerInvariant().Contains(query)
        ).ToList();

        LearnsetItemsControl.ItemsSource = filtered;
        TxtMoveCount.Text = $"{filtered.Count} / {_currentLearnset.Count} {LocalizationService.Pick("movimientos", "moves")}";
    }

    // ── Tablas al estilo de WikiDex ───────────────────────────────────
    // Filas con fondo alterno y una línea fina entre ellas; la cabecera, más oscura.

    private static Border Cell(Grid grid, int row, int col, UIElement child, bool header = false, bool alt = false, int span = 1, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var cell = new Border
        {
            Child = child,
            Padding = new Thickness(10, 6, 10, 6),
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        cell.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
        if (header) cell.SetResourceReference(Border.BackgroundProperty, "BrushBgDarkest");
        else if (alt) cell.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        if (child is FrameworkElement fe) { fe.HorizontalAlignment = align; fe.VerticalAlignment = VerticalAlignment.Center; }
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, col);
        Grid.SetColumnSpan(cell, span);
        grid.Children.Add(cell);
        return cell;
    }

    private static TextBlock Txt(string text, string size = "FsSmall", bool bold = false, string brush = "BrushTextPrimary", bool italic = false)
    {
        var tb = new TextBlock { Text = text, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, FontStyle = italic ? FontStyles.Italic : FontStyles.Normal, TextWrapping = TextWrapping.NoWrap };
        tb.SetResourceReference(TextBlock.FontSizeProperty, size);
        tb.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return tb;
    }

    private static Border MultiplierPill(string text, string color) => new()
    {
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(6, 2, 6, 2),
        MinWidth = 34,
        Margin = new Thickness(0, 0, 8, 0),
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
        Child = new TextBlock { Text = text, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }
    };

    private static void ResetGrid(Grid grid, params GridLength[] columns)
    {
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Clear();
        foreach (var c in columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c });
    }

    private static int AddRow(Grid grid)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return grid.RowDefinitions.Count - 1;
    }

    /// <summary>Daño recibido: las seis filas siempre (×4, ×2, ×1, ×½, ×¼, ×0) y los 18 tipos cada uno en la suya.</summary>
    private void RenderDefensiveMatchups(WikidexTypeMatchupsGroup def)
    {
        var L = LocalizationService.Instance;
        var grid = PnlDefensiveTiers;
        ResetGrid(grid, GridLength.Auto, new GridLength(1, GridUnitType.Star));

        int r = AddRow(grid);
        Cell(grid, r, 0, Txt(L.GetString("Loc_WikidexDamageTaken"), bold: true), header: true);
        Cell(grid, r, 1, Txt(L.GetString("Loc_WikidexTypes"), bold: true), header: true, align: HorizontalAlignment.Center);

        var tiers = new (string Mult, string Color, string Key, List<WikidexTypeMatchup> Items)[]
        {
            ("×4", "#dc2626", "Loc_WikidexRowX4", def.ExtremeWeakness),
            ("×2", "#ea580c", "Loc_WikidexRowX2", def.Weakness),
            ("×1", "#64748b", "Loc_WikidexRowX1", def.Normal),
            ("×½", "#16a34a", "Loc_WikidexRowHalf", def.Resistance),
            ("×¼", "#047857", "Loc_WikidexRowQuarter", def.ExtremeResistance),
            ("×0", "#4338ca", "Loc_WikidexRowX0", def.Immunity),
        };
        for (int i = 0; i < tiers.Length; i++)
        {
            var t = tiers[i];
            r = AddRow(grid);
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(MultiplierPill(t.Mult, t.Color));
            var name = Txt(L.GetString(t.Key), bold: true);
            name.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(name);
            Cell(grid, r, 0, label, alt: i % 2 == 1);

            UIElement types;
            if (t.Items.Count == 0)
                types = Txt(L.GetString("Loc_WikidexNone"), brush: "BrushTextMuted", italic: true);
            else
            {
                var wrap = new WrapPanel();
                foreach (var item in t.Items)
                    wrap.Children.Add(new TypeBadge { Type = item.TypeName, Margin = new Thickness(2) });
                types = wrap;
            }
            Cell(grid, r, 1, types, alt: i % 2 == 1, align: HorizontalAlignment.Center);
        }
    }

    // Icono pixel y color de cada estadística (como los de WikiDex, en versión pixel).
    private static readonly (string Key, string Icon, string Color)[] StatRows =
    {
        ("Loc_StatHP", "heart", "#6ee08a"),
        ("Loc_StatAtk", "burst", "#f2e46a"),
        ("Loc_StatDef", "shield", "#f0a35c"),
        ("Loc_StatSpA", "rings", "#79d0d6"),
        ("Loc_StatSpD", "shieldrings", "#8c9fe0"),
        ("Loc_StatSpe", "speed", "#c58ee0"),
    };

    /// <summary>Base, barra y valores mínimo/máximo a nivel 50 y 100 (la misma tabla que WikiDex).</summary>
    private void RenderStatsTable(WikidexPokemon poke)
    {
        var L = LocalizationService.Instance;
        var grid = PnlStatsTable;
        var star = new GridLength(1, GridUnitType.Star);
        ResetGrid(grid, GridLength.Auto, GridLength.Auto, star, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto);

        int r = AddRow(grid);
        Cell(grid, r, 0, Txt(L.GetString("Loc_WikidexStatsHeader"), bold: true), header: true, span: 3, align: HorizontalAlignment.Center);
        Cell(grid, r, 3, Txt(L.GetString("Loc_WikidexLevel50"), bold: true), header: true, span: 2, align: HorizontalAlignment.Center);
        Cell(grid, r, 5, Txt(L.GetString("Loc_WikidexLevel100"), bold: true), header: true, span: 2, align: HorizontalAlignment.Center);

        int[] values = { poke.Hp, poke.Atk, poke.Def, poke.SpA, poke.SpD, poke.Spe };
        bool shedinja = poke.Id == 292;
        for (int i = 0; i < StatRows.Length; i++)
        {
            var (key, icon, color) = StatRows[i];
            int b = values[i];
            bool hp = i == 0;
            bool alt = i % 2 == 1;
            r = AddRow(grid);

            var name = new StackPanel { Orientation = Orientation.Horizontal };
            var pix = new PixelIcon { Kind = icon, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            pix.SetResourceReference(PixelIcon.FontSizeProperty, "FsBody");
            pix.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            name.Children.Add(pix);
            var nameTxt = Txt(L.GetString(key), bold: true);
            nameTxt.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(nameTxt);
            Cell(grid, r, 0, name, alt: alt);
            Cell(grid, r, 1, Txt(b.ToString(), "FsBody", bold: true), alt: alt, align: HorizontalAlignment.Right);
            Cell(grid, r, 2, StatBar(b), alt: alt, align: HorizontalAlignment.Stretch);

            Cell(grid, r, 3, Txt(StatAt(b, 50, hp, 0, 0, 0.9, shedinja).ToString()), alt: alt, align: HorizontalAlignment.Right);
            Cell(grid, r, 4, Txt(StatAt(b, 50, hp, 31, 252, 1.1, shedinja).ToString()), alt: alt, align: HorizontalAlignment.Right);
            Cell(grid, r, 5, Txt(StatAt(b, 100, hp, 0, 0, 0.9, shedinja).ToString()), alt: alt, align: HorizontalAlignment.Right);
            Cell(grid, r, 6, Txt(StatAt(b, 100, hp, 31, 252, 1.1, shedinja).ToString()), alt: alt, align: HorizontalAlignment.Right);
        }

        r = AddRow(grid);
        Cell(grid, r, 0, Txt(L.GetString("Loc_StatTotal"), bold: true), header: true, align: HorizontalAlignment.Center);
        Cell(grid, r, 1, Txt(poke.Bst.ToString(), "FsBody", bold: true, brush: "BrushBrandSecondary"), header: true, align: HorizontalAlignment.Right);
        Cell(grid, r, 2, new Border(), header: true);
        for (int c = 3; c <= 6; c++)
            Cell(grid, r, c, Txt(L.GetString(c % 2 == 1 ? "Loc_WikidexMin" : "Loc_WikidexMax"), bold: true, brush: "BrushTextMuted"), header: true, align: HorizontalAlignment.Right);
    }

    /// <summary>Fórmula de los juegos (3.ª gen. en adelante). Shedinja siempre tiene 1 PS.</summary>
    private static int StatAt(int b, int level, bool hp, int iv, int ev, double nature, bool shedinja)
    {
        int core = (2 * b + iv + ev / 4) * level / 100;
        if (hp) return shedinja ? 1 : core + level + 10;
        return (int)Math.Floor((core + 5) * nature);
    }

    /// <summary>Barra de color según el valor (rojo bajo → verde → turquesa alto), como en Showdown/WikiDex.</summary>
    private static FrameworkElement StatBar(int value)
    {
        // Escala sobre 200 (casi ninguna base pasa de ahí); las que lo superan llenan la barra.
        int v = Math.Clamp(value, 1, 200);
        var bar = new Grid { Height = 12, MinWidth = 80, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(v, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200 - v + 0.0001, GridUnitType.Star) });
        var fill = new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(StatColor(value)), BorderThickness = new Thickness(1) };
        fill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0));
        bar.Children.Add(fill);
        return bar;
    }

    private static Color StatColor(int value)
    {
        double hue = Math.Min(value * 180.0 / 255.0, 360.0);
        double s = 0.85, l = 0.5;
        double c = (1 - Math.Abs(2 * l - 1)) * s, hp = hue / 60.0, x = c * (1 - Math.Abs(hp % 2 - 1)), m = l - c / 2;
        (double r, double g, double b) = hp switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private void EvoNodeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int speciesId)
        {
            SelectPokemon(speciesId);
        }
    }
}
