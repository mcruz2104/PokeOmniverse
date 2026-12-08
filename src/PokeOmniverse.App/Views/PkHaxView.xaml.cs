using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PKHeX.Core;
using PokeOmniverse.App.Controls;
using PokeOmniverse.App.Services;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public class ComboBoxItemModel<T>
{
    public T Id { get; set; } = default!;
    public string Text { get; set; } = "";
}

public partial class PkHaxView : UserControl
{
    private readonly SaveEditorService _saveEditor = new();
    private string? _currentSavePath;
    private PKM? _currentEditorPkm;
    private bool _isPartySelected = false;
    private int _selectedSlotIndex = 0;
    private int _selectedBoxIndex = 0;
    private bool _isUpdatingUi = false;

    private readonly List<Border> _boxSlotBorders = new();
    private readonly List<Image> _boxSlotImages = new();
    private readonly List<TextBlock> _boxSlotWarnings = new();
    private readonly List<Image> _boxSlotItems = new();

    private readonly List<Border> _partySlotBorders = new();
    private readonly List<Image> _partySlotImages = new();
    private readonly List<TextBlock> _partySlotWarnings = new();
    private readonly List<Image> _partySlotItems = new();
    private readonly List<TextBlock> _partySlotNames = new();
    private readonly List<TextBlock> _partySlotDetails = new();

    // Arrastrar y soltar Pokémon entre ranuras
    private const string SlotDragFormat = "PokeOmniverse.PkmSlot";
    private Point _dragStartPoint;
    private int _dragCandidateSlot = -1;
    private bool _dragCandidateIsParty;
    private List<string> _boxNames = new();
    private readonly Random _rng = new();
    private PKM? _copiedPkm; // Pokémon copiado con el botón Copiar

    public PkHaxView()
    {
        InitializeComponent();
        InitializeBoxGrid();
        InitializePartyGrid();
        PopulateDropdowns();
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        // El icono del editor se reajusta cuando su marco cambia de tamaño (editor ancho o estrecho).
        if (ImgEditorPokemonSprite.Parent is FrameworkElement spriteHost)
            spriteHost.SizeChanged += (_, _) => FitIcon(ImgEditorPokemonSprite);
    }

    // Por debajo de este ancho, el icono y las pestañas del editor van encima del formulario
    // en vez de a su izquierda, para que los campos no se queden sin sitio.
    private const double EditorNarrowWidth = 560;
    private bool? _editorNarrow;

    private void EditorCard_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < EditorNarrowWidth;
        if (_editorNarrow == narrow) return;
        _editorNarrow = narrow;

        Panel from = narrow ? EditorRailTabs : EditorTopTabs;
        Panel to = narrow ? EditorTopTabs : EditorRailTabs;
        var tabs = from.Children.OfType<RadioButton>().ToList();
        from.Children.Clear();
        foreach (var tab in tabs)
        {
            tab.Margin = narrow ? new Thickness(0, 0, 4, 4) : new Thickness(0, 0, 0, 4);
            to.Children.Add(tab);
        }
        EditorRailTabs.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        DockPanel.SetDock(EditorSpriteBox, narrow ? Dock.Left : Dock.Top);
        EditorSpriteBox.Width = EditorSpriteBox.Height = narrow ? 88 : 160;
        EditorSpriteBox.Margin = narrow ? new Thickness(0, 0, 12, 0) : new Thickness(0, 0, 0, 16);

        Grid.SetRow(EditorRail, narrow ? 0 : 1);
        Grid.SetColumnSpan(EditorRail, narrow ? 3 : 1);
        EditorRail.Margin = narrow ? new Thickness(0, 0, 0, 12) : new Thickness(0);
        Grid.SetColumn(EditorFormScroll, narrow ? 0 : 2);
        Grid.SetColumnSpan(EditorFormScroll, narrow ? 3 : 1);
    }

    private void OnLanguageChanged(AppLanguage lang)
    {
        Dispatcher.Invoke(() =>
        {
            PopulateDropdowns();
            if (_currentEditorPkm != null)
            {
                RefreshEditorDisplay();
            }
            if (_saveEditor.ActiveSave != null)
            {
                RefreshBoxView();
                RefreshPartyView();
            }
        });
    }

    // =========================================================================
    // INITIALIZATION: BOX 6x5 GRID & PARTY 2x3 GRID
    // =========================================================================

    private void InitializeBoxGrid()
    {
        BoxSlotsGrid.Children.Clear();
        _boxSlotBorders.Clear();
        _boxSlotImages.Clear();
        _boxSlotWarnings.Clear();
        _boxSlotItems.Clear();

        for (int i = 0; i < 30; i++)
        {
            int slotIdx = i;
            var border = new Border
            {
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)),
                Cursor = Cursors.Hand,
                Tag = slotIdx
            };
            border.SetResourceReference(Border.BorderBrushProperty, "BrushBoxSlotBorder");

            var grid = new Grid();

            // Icono pixelado de Espada/Escudo a la misma escala que los demás (ver FitIcon).
            var img = NewIconImage();

            // La legalidad solo se enseña en la ficha del editor: en una partida randomizada
            // casi todos salen "ilegales" y el triángulo en cada hueco solo confundía.
            var warn = new TextBlock { Visibility = Visibility.Collapsed };

            // Objeto equipado: su icono en la esquina, que crece con el hueco.
            var item = NewItemImage();

            grid.Children.Add(img);
            grid.Children.Add(item);
            _itemOwner[item] = img; _iconItem[img] = item;
            grid.SizeChanged += (_, _) => FitIcon(img);
            border.Child = grid;

            border.MouseEnter += (s, e) =>
            {
                if (border.Tag is int idx && (idx != _selectedSlotIndex || _isPartySelected))
                    border.SetResourceReference(Border.BackgroundProperty, "BrushBoxSlotHover");
            };
            border.MouseLeave += (s, e) =>
            {
                if (border.Tag is int idx && (idx != _selectedSlotIndex || _isPartySelected))
                    border.Background = new SolidColorBrush(Color.FromArgb(50, 0, 0, 0));
            };
            border.MouseLeftButtonDown += (s, e) =>
            {
                SelectBoxSlot(slotIdx);
                BeginDragCandidate(e, slotIdx, isParty: false);
            };
            border.MouseMove += (s, e) => TryStartSlotDrag(border, e);
            border.AllowDrop = true;
            border.DragOver += Slot_DragOver;
            border.Drop += (s, e) => BoxSlot_Drop(slotIdx, e);

            _boxSlotBorders.Add(border);
            _boxSlotImages.Add(img);
            _boxSlotWarnings.Add(warn);
            _boxSlotItems.Add(item);
            BoxSlotsGrid.Children.Add(border);
        }
    }

    private void InitializePartyGrid()
    {
        PartyGrid.Children.Clear();
        _partySlotBorders.Clear();
        _partySlotImages.Clear();
        _partySlotWarnings.Clear();
        _partySlotItems.Clear();
        _partySlotNames.Clear();
        _partySlotDetails.Clear();

        for (int i = 0; i < 6; i++)
        {
            int slotIdx = i;
            var border = new Border
            {
                Margin = new Thickness(4),
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                Tag = slotIdx
            };
            border.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
            border.SetResourceReference(Border.BackgroundProperty, "BrushCardBgHover");
            border.SetResourceReference(Border.CornerRadiusProperty, "RadiusControl");

            // Tarjeta: a la izquierda (40 %) un cuadrado oscuro con el Pokémon; a la derecha, el texto.
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });

            var spriteContainer = new Grid();
            var square = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            square.SetResourceReference(Border.BackgroundProperty, "BrushBgDarkest");
            square.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
            spriteContainer.SizeChanged += (_, e) =>
            {
                double side = Math.Floor(Math.Min(e.NewSize.Width, e.NewSize.Height));
                square.Width = square.Height = Math.Max(0, side);
            };
            var host = new Grid();
            var img = NewIconImage();
            var item = NewItemImage();

            // La legalidad solo se enseña en la ficha del editor (ver InitializeBoxGrid).
            var warn = new TextBlock { Visibility = Visibility.Collapsed };
            host.Children.Add(img);
            host.Children.Add(item);
            square.Child = host;
            spriteContainer.Children.Add(square);
            _itemOwner[item] = img; _iconItem[img] = item;
            host.SizeChanged += (_, _) => FitIcon(img);
            Grid.SetColumn(spriteContainer, 0);

            // Name and details on Right
            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var nameTxt = new TextBlock
            {
                Text = $"(Ranura {slotIdx + 1})",
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            nameTxt.SetResourceReference(TextBlock.FontSizeProperty, "FsTitle");
            nameTxt.SetResourceReference(TextBlock.FontFamilyProperty, "AppDisplayFont");
            var detailTxt = new TextBlock
            {
                Text = LocalizationService.Pick("Vacío", "Empty"),
                Margin = new Thickness(0, 8, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            };
            detailTxt.SetResourceReference(TextBlock.LineHeightProperty, "FsLine");
            detailTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            textStack.Children.Add(nameTxt);
            textStack.Children.Add(detailTxt);
            Grid.SetColumn(textStack, 1);

            grid.Children.Add(spriteContainer);
            grid.Children.Add(textStack);
            border.Child = grid;

            border.MouseLeftButtonDown += (s, e) =>
            {
                SelectPartySlot(slotIdx);
                BeginDragCandidate(e, slotIdx, isParty: true);
            };
            border.MouseMove += (s, e) => TryStartSlotDrag(border, e);
            border.AllowDrop = true;
            border.DragOver += Slot_DragOver;
            border.Drop += (s, e) => PartySlot_Drop(slotIdx, e);

            _partySlotBorders.Add(border);
            _partySlotImages.Add(img);
            _partySlotItems.Add(item);
            _partySlotWarnings.Add(warn);
            _partySlotNames.Add(nameTxt);
            _partySlotDetails.Add(detailTxt);
            PartyGrid.Children.Add(border);
        }
    }

    // =========================================================================
    // DROPDOWN POPULATION
    // =========================================================================

    private void PopulateDropdowns()
    {
        _isUpdatingUi = true;
        try
        {
            string lang = LocalizationService.Instance.CurrentLanguageCode;
            var strings = GameInfo.GetStrings(lang);

            bool isEn = LocalizationService.Instance.CurrentLanguage == AppLanguage.English;

            // Species (Alphabetical A-Z, None at top)
            string emptySpecies = isEn ? "(Empty / None)" : "(Vacío / None)";
            var speciesItems = strings.Species
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = id == 0 ? emptySpecies : name,
                    DisplayText = id == 0 ? emptySpecies : $"{name} (#{id:D3})"
                })
                .Where(s => s.Id == 0 || !string.IsNullOrWhiteSpace(s.Name))
                .OrderBy(s => s.Id == 0 ? "" : s.Name)
                .ToList();
            PickerSpecies.ItemsSource = speciesItems;
            if (PickerSpecies.SelectedId <= 0) PickerSpecies.SelectedId = 0;

            // Natures (Alphabetical A-Z)
            var natureItems = strings.Natures
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = name,
                    Subtitle = NatureEffect(id, isEn),
                    DisplayText = $"{name} ({NatureEffect(id, isEn)})"
                })
                .Where(n => !string.IsNullOrWhiteSpace(n.Name))
                .OrderBy(n => n.Name)
                .ToList();
            PickerNature.ItemsSource = natureItems;
            if (PickerNature.SelectedId < 0) PickerNature.SelectedId = 0;

            // Abilities (Searchable & alphabetically sorted with None at top)
            string noneLabel = isEn ? "(None)" : "(Ninguna / None)";
            var abilityItems = strings.Ability
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = id == 0 ? noneLabel : name,
                    DisplayText = id == 0 ? noneLabel : $"{name} (#{id:D3})"
                })
                .Where(a => a.Id == 0 || !string.IsNullOrWhiteSpace(a.Name))
                .OrderBy(a => a.Id == 0 ? "" : a.Name)
                .ToList();
            PickerAbility.ItemsSource = abilityItems;
            if (PickerAbility.SelectedId <= 0) PickerAbility.SelectedId = 0;

            // Items (Alphabetical A-Z, None at top)
            string noneItem = isEn ? "(None / No item)" : "(Ningún objeto)";
            var itemItems = strings.Item
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = id == 0 ? noneItem : name,
                    DisplayText = id == 0 ? noneItem : $"{name} (#{id:D3})"
                })
                .Where(i => i.Id == 0 || !string.IsNullOrWhiteSpace(i.Name))
                .OrderBy(i => i.Id == 0 ? "" : i.Name)
                .ToList();
            PickerHeldItem.ItemsSource = itemItems;
            if (PickerHeldItem.SelectedId <= 0) PickerHeldItem.SelectedId = 0;

            // Moves (Alphabetical A-Z, None at top)
            string noneMove = isEn ? "(None)" : "(Ninguno / None)";
            var moveItems = strings.Move
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = id == 0 ? noneMove : name,
                    DisplayText = id == 0 ? noneMove : $"{name} (#{id:D3})"
                })
                .Where(m => m.Id == 0 || !string.IsNullOrWhiteSpace(m.Name))
                .OrderBy(m => m.Id == 0 ? "" : m.Name)
                .ToList();
            var movePickers = new[] { PickerMove1, PickerMove2, PickerMove3, PickerMove4, PickerRelearn1, PickerRelearn2, PickerRelearn3, PickerRelearn4 };
            foreach (var p in movePickers)
            {
                p.ItemsSource = moveItems;
                if (p.SelectedId <= 0) p.SelectedId = 0;
            }

            // Balls (Alphabetical A-Z)
            var ballNames = Enum.GetNames(typeof(Ball));
            var ballItems = ballNames
                .Select((name, id) => new SearchPickerItem
                {
                    Id = id,
                    Name = $"{name} Ball",
                    DisplayText = $"{name} Ball (#{id:D2})"
                })
                .OrderBy(b => b.Name)
                .ToList();
            PickerBall.ItemsSource = ballItems;
            if (PickerBall.SelectedId < 0) PickerBall.SelectedId = 0;

            // Origin Games (Alphabetical A-Z)
            var gameList = Enum.GetValues(typeof(GameVersion)).Cast<GameVersion>();
            var gameItems = gameList
                .Select(v => new SearchPickerItem
                {
                    Id = (int)v,
                    Name = v.ToString(),
                    DisplayText = $"{v} ({(int)v})"
                })
                .OrderBy(g => g.Name)
                .ToList();
            PickerOriginGame.ItemsSource = gameItems;
            if (PickerOriginGame.SelectedId < 0) PickerOriginGame.SelectedId = 0;

            // Forms
            var formList = Enumerable.Range(0, 32)
                .Select(f => new ComboBoxItemModel<int> { Id = f, Text = LocalizationService.Pick($"Forma {f}", $"Form {f}") })
                .ToList();
            CmbForm.ItemsSource = formList;
            CmbForm.SelectedValuePath = "Id";
            CmbForm.DisplayMemberPath = "Text";
            if (CmbForm.SelectedIndex < 0) CmbForm.SelectedIndex = 0;
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    // =========================================================================
    // FILE OPEN / DRAG & DROP / SAVE
    // =========================================================================

    public void LoadSaveFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

        var res = _saveEditor.LoadSave(filePath);
        if (res.Success && _saveEditor.ActiveSave != null)
        {
            _currentSavePath = filePath;
            var sav = _saveEditor.ActiveSave;

            SaveDropZoneBorder.Visibility = Visibility.Collapsed;
            SavePathText.Text = filePath;
            SaveGameBadge.Visibility = Visibility.Visible;
            SaveGameText.Text = $"{sav.Version}: {sav.OT} ({Path.GetFileName(filePath)})";
            BtnSaveDisk.IsEnabled = true;
            BtnExportTeam.IsEnabled = true;

            // Selector de cajas: las mismas cajas que tiene la partida, con sus nombres reales
            _boxNames = _saveEditor.GetBoxNames();
            _selectedBoxIndex = 0;
            _selectedSlotIndex = 0;
            _isPartySelected = false;
            BoxSelectorCombo.Items.Clear();
            foreach (var name in _boxNames)
            {
                BoxSelectorCombo.Items.Add(name);
            }
            if (BoxSelectorCombo.Items.Count > 0) BoxSelectorCombo.SelectedIndex = 0;

            RefreshBoxView();
            RefreshPartyView();

            // Inventario integrado
            InventoryPanel.LoadFrom(_saveEditor);
            InventoryPanel.Visibility = Visibility.Visible;
            TxtInventoryNoSave.Visibility = Visibility.Collapsed;

            // Load first party pokemon or first box pokemon
            var firstPkm = _saveEditor.GetPartySlot(0) ?? _saveEditor.GetBoxSlot(0, 0);
            if (firstPkm != null && firstPkm.Species > 0)
            {
                LoadPokemonIntoEditor(firstPkm, true, 0, 0);
            }

            SystemLogger.Instance.Success("PKHAX", $"Partida cargada: {Path.GetFileName(filePath)} ({sav.Version}, OT: {sav.OT})");
        }
        else
        {
            MessageBox.Show($"No se pudo cargar la partida: {res.Message}", "Formato no válido", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            SaveDropZoneBorder.SetResourceReference(Border.BorderBrushProperty, "BrushBrandSecondary");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void SaveDropZone_DragLeave(object sender, DragEventArgs e)
    {
        SaveDropZoneBorder.SetResourceReference(Border.BorderBrushProperty, "BrushBrandPrimary");
    }

    private void SaveDropZone_Drop(object sender, DragEventArgs e)
    {
        SaveDropZoneBorder.SetResourceReference(Border.BorderBrushProperty, "BrushBrandPrimary");
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                LoadSaveFile(files[0]);
            }
            e.Handled = true;
        }
    }

    private void SaveDropZone_MouseDown(object sender, MouseButtonEventArgs e)
    {
        OpenSaveDialog_Click(sender, e);
    }

    private void TopSaveToolbar_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            TopSaveToolbarCard.SetResourceReference(Border.BorderBrushProperty, "BrushBrandPrimary");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void TopSaveToolbar_DragLeave(object sender, DragEventArgs e)
    {
        TopSaveToolbarCard.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
    }

    private void TopSaveToolbar_Drop(object sender, DragEventArgs e)
    {
        TopSaveToolbarCard.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                LoadSaveFile(files[0]);
            }
            e.Handled = true;
        }
    }

    private void PkHaxView_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void PkHaxView_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                LoadSaveFile(files[0]);
            }
        }
    }

    private void OpenSaveDialog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = LocalizationService.Pick("Seleccionar Partida de Pokémon", "Select Pokémon Save"),
            Filter = "Archivos de Partida (*.sav;*.dsv;*.bin;main)|*.sav;*.dsv;*.bin;main|Todos los archivos (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dlg.ShowDialog() == true)
        {
            LoadSaveFile(dlg.FileName);
        }
    }

    private void SaveDisk_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null || string.IsNullOrEmpty(_currentSavePath))
        {
            MessageBox.Show(
                LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish
                    ? "No hay ninguna partida abierta para guardar."
                    : "No save file currently open to save.",
                "Sin Partida", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string fn = Path.GetFileName(_currentSavePath);
        string confirmTitle = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish
            ? "Confirmar Sobrescritura de Partida"
            : "Confirm Save Overwrite";
        string confirmMsg = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish
            ? $"¿Estás seguro de que deseas guardar los cambios y sobrescribir tu archivo de guardado?\n\n" +
              $"• Archivo: {fn}\n" +
              $"• Ruta completa: {_currentSavePath}\n\n" +
              $"Para tu total seguridad, se creará automáticamente una copia de respaldo (.bak) antes de sobrescribir."
            : $"Are you sure you want to save changes and overwrite your current save file?\n\n" +
              $"• File: {fn}\n" +
              $"• Full path: {_currentSavePath}\n\n" +
              $"For your security, an automatic backup (.bak) will be created prior to overwriting.";

        var confirmRes = MessageBox.Show(confirmMsg, confirmTitle, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirmRes != MessageBoxResult.Yes)
        {
            return; // Cancelled to prevent accidental missclick
        }

        // Automatic safety backup: si falla, NO se sobrescribe la partida sin preguntar.
        bool isSpanish = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish;
        bool backupCreated = true;
        try
        {
            string bak = _currentSavePath + ".bak";
            File.Copy(_currentSavePath, bak, true);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("PKHAX", $"No se pudo crear la copia de seguridad de {_currentSavePath}: {ex.Message}");
            var proceed = MessageBox.Show(
                isSpanish
                    ? $"No se pudo crear la copia de seguridad (.bak):\n{ex.Message}\n\n¿Quieres sobrescribir la partida de todas formas, SIN copia de seguridad?"
                    : $"Could not create the backup (.bak):\n{ex.Message}\n\nOverwrite the save anyway, WITHOUT a backup?",
                isSpanish ? "Copia de seguridad fallida" : "Backup failed",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (proceed != MessageBoxResult.Yes)
                return;
            backupCreated = false;
        }

        var res = _saveEditor.ExportSave(_currentSavePath);
        if (res.Success)
        {
            SystemLogger.Instance.Success("PKHAX", $"Partida guardada con éxito en {_currentSavePath} (Checksums verificados por PKHeX)");
            string successMsg = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish
                ? $"¡Partida guardada con éxito directamente en el disco!\n\n• Archivo: {fn}\n• Sumas de verificación (checksums) recalculadas al 100% por PKHeX.\n• " + (backupCreated ? $"Copia de seguridad creada: {_currentSavePath}.bak" : "Sin copia de seguridad (falló al crearla)")
                : $"Save file successfully written to disk!\n\n• File: {fn}\n• 100% valid checksums recalculated by PKHeX.\n• " + (backupCreated ? $"Backup created: {_currentSavePath}.bak" : "No backup (creation failed)");
            MessageBox.Show(successMsg,
                LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish ? "Guardado Exitoso" : "Save Successful",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show($"Error al guardar partida: {res.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // =========================================================================
    // VISUAL REFRESH: CAJA & EQUIPO WITH SPRITES & LEGALITY
    // =========================================================================

    private void RefreshBoxView()
    {
        if (_saveEditor.ActiveSave == null) return;
        var sav = _saveEditor.ActiveSave;

        for (int s = 0; s < 30; s++)
        {
            var pkm = _saveEditor.GetBoxSlot(_selectedBoxIndex, s);
            var img = _boxSlotImages[s];
            var warn = _boxSlotWarnings[s];
            var item = _boxSlotItems[s];

            if (pkm != null && pkm.Species > 0)
            {
                SetPokemonIcon(img, pkm.Species, pkm.IsShiny);
                img.Visibility = Visibility.Visible;

                SetHeldItemIcon(item, pkm.HeldItem);
            }
            else
            {
                img.Source = null;
                img.Visibility = Visibility.Collapsed;
                warn.Visibility = Visibility.Collapsed;
                item.Visibility = Visibility.Collapsed;
            }
        }

        HighlightSelectedSlot();
    }

    private void RefreshPartyView()
    {
        if (_saveEditor.ActiveSave == null) return;
        var sav = _saveEditor.ActiveSave;

        for (int s = 0; s < 6; s++)
        {
            var pkm = _saveEditor.GetPartySlot(s);
            var img = _partySlotImages[s];
            var warn = _partySlotWarnings[s];
            var nameTxt = _partySlotNames[s];
            var detailTxt = _partySlotDetails[s];

            if (pkm != null && pkm.Species > 0)
            {
                SetPokemonIcon(img, pkm.Species, pkm.IsShiny);
                img.Visibility = Visibility.Visible;
                SetHeldItemIcon(_partySlotItems[s], pkm.HeldItem);

                string spName = SpeciesName.GetSpeciesNameGeneration(pkm.Species, (int)LanguageID.Spanish, (byte)sav.Generation);
                nameTxt.Text = string.IsNullOrEmpty(pkm.Nickname) ? spName : $"{spName} \"{pkm.Nickname}\"";
                nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");

                var strings = GameInfo.GetStrings(LocalizationService.Instance.CurrentLanguageCode);
                string itemName = pkm.HeldItem > 0 && pkm.HeldItem < strings.Item.Count ? strings.Item[pkm.HeldItem] : "Ninguno";
                detailTxt.Text = $"{LocalizationService.Pick("Nv.", "Lv.")} {pkm.CurrentLevel}  ·  {LocalizationService.Pick("PS", "HP")} {pkm.Stat_HPMax}\n{itemName}";
                detailTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            }
            else
            {
                img.Source = null;
                img.Visibility = Visibility.Collapsed;
                warn.Visibility = Visibility.Collapsed;
                _partySlotItems[s].Visibility = Visibility.Collapsed;
                nameTxt.Text = $"({LocalizationService.Pick("Ranura", "Slot")} {s + 1})";
                nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                detailTxt.Text = LocalizationService.Pick("Vacío", "Empty");
                detailTxt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            }
        }

        HighlightSelectedSlot();
    }

    private void HighlightSelectedSlot()
    {
        // Box slots
        for (int i = 0; i < _boxSlotBorders.Count; i++)
        {
            if (!_isPartySelected && i == _selectedSlotIndex)
            {
                _boxSlotBorders[i].SetResourceReference(Border.BorderBrushProperty, "BrushBoxSlotSelected");
                _boxSlotBorders[i].BorderThickness = new Thickness(2);
                _boxSlotBorders[i].SetResourceReference(Border.BackgroundProperty, "BrushBoxSlotHover");
            }
            else
            {
                _boxSlotBorders[i].SetResourceReference(Border.BorderBrushProperty, "BrushBoxSlotBorder");
                _boxSlotBorders[i].BorderThickness = new Thickness(2);
                _boxSlotBorders[i].Background = new SolidColorBrush(Color.FromArgb(50, 0, 0, 0));
            }
        }

        // Party slots
        for (int i = 0; i < _partySlotBorders.Count; i++)
        {
            if (_isPartySelected && i == _selectedSlotIndex)
            {
                _partySlotBorders[i].SetResourceReference(Border.BorderBrushProperty, "BrushBrandPrimary");
                _partySlotBorders[i].BorderThickness = new Thickness(2);
                _partySlotBorders[i].SetResourceReference(Border.BackgroundProperty, "BrushIconBoxBg");
            }
            else
            {
                _partySlotBorders[i].SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
                _partySlotBorders[i].BorderThickness = new Thickness(2);
                _partySlotBorders[i].SetResourceReference(Border.BackgroundProperty, "BrushCardBgHover");
            }
        }
    }

    private void SelectBoxSlot(int slotIdx)
    {
        _selectedSlotIndex = slotIdx;
        _isPartySelected = false;
        TxtSelectedBoxSlotNumber.Text = $"{slotIdx + 1}";

        if (_saveEditor.ActiveSave != null)
        {
            var pkm = _saveEditor.GetBoxSlot(_selectedBoxIndex, slotIdx);
            if (pkm != null && pkm.Species > 0)
            {
                string name = SpeciesName.GetSpeciesNameGeneration(pkm.Species, (int)LanguageID.Spanish, (byte)_saveEditor.ActiveSave.Generation);
                TxtSelectedBoxSlotName.Text = $"{name} ({LocalizationService.Pick("Nv.", "Lv.")} {pkm.CurrentLevel})";
                LoadPokemonIntoEditor(pkm, false, slotIdx, _selectedBoxIndex);
            }
            else
            {
                TxtSelectedBoxSlotName.Text = LocalizationService.Pick("(Vacío)", "(Empty)");
                LoadEmptyIntoEditor(false, slotIdx);
            }
        }
        HighlightSelectedSlot();
    }

    private void SelectPartySlot(int slotIdx)
    {
        _selectedSlotIndex = slotIdx;
        _isPartySelected = true;

        if (_saveEditor.ActiveSave != null)
        {
            var pkm = _saveEditor.GetPartySlot(slotIdx);
            if (pkm != null && pkm.Species > 0)
            {
                LoadPokemonIntoEditor(pkm, true, slotIdx, 0);
            }
            else
            {
                LoadEmptyIntoEditor(true, slotIdx);
            }
        }
        HighlightSelectedSlot();
    }

    /// <summary>
    /// Ranura vacía: el editor muestra un Pokémon en blanco (con los datos del entrenador
    /// de la partida) para poder crear uno nuevo y fijarlo ahí.
    /// </summary>
    private void LoadEmptyIntoEditor(bool isParty, int slot)
    {
        var sav = _saveEditor.ActiveSave;
        if (sav == null) return;

        var blank = sav.BlankPKM;
        try
        {
            blank.OriginalTrainerName = sav.OT;
            blank.OriginalTrainerGender = sav.Gender;
            blank.TID16 = sav.TID16;
            blank.SID16 = sav.SID16;
            blank.Language = sav.Language;
            blank.Version = sav.Version;
            blank.CurrentLevel = 1;
        }
        catch { /* formatos antiguos sin algunos campos */ }

        LoadPokemonIntoEditor(blank, isParty, slot, _selectedBoxIndex);
        BtnCopyPokemon.IsEnabled = false;
        BtnDeletePokemon.IsEnabled = false;
    }

    // =========================================================================
    // ARRASTRAR Y SOLTAR POKÉMON ENTRE RANURAS
    // =========================================================================

    private void BeginDragCandidate(MouseButtonEventArgs e, int slot, bool isParty)
    {
        _dragStartPoint = e.GetPosition(this);
        _dragCandidateSlot = slot;
        _dragCandidateIsParty = isParty;
    }

    private void TryStartSlotDrag(Border source, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidateSlot < 0 || _saveEditor.ActiveSave == null)
            return;

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        int slot = _dragCandidateSlot;
        bool isParty = _dragCandidateIsParty;
        _dragCandidateSlot = -1;

        var pkm = isParty ? _saveEditor.GetPartySlot(slot) : _saveEditor.GetBoxSlot(_selectedBoxIndex, slot);
        if (pkm == null || pkm.Species == 0) return;

        string payload = isParty ? $"P|0|{slot}" : $"B|{_selectedBoxIndex}|{slot}";
        var data = new DataObject(SlotDragFormat, payload);
        source.Opacity = 0.5;
        try
        {
            DragDrop.DoDragDrop(source, data, DragDropEffects.Move);
        }
        finally
        {
            source.Opacity = 1.0;
        }
    }

    private static bool TryReadSlotPayload(DragEventArgs e, out bool isParty, out int box, out int slot)
    {
        isParty = false; box = 0; slot = 0;
        if (!e.Data.GetDataPresent(SlotDragFormat) || e.Data.GetData(SlotDragFormat) is not string payload)
            return false;
        var parts = payload.Split('|');
        if (parts.Length != 3 || !int.TryParse(parts[1], out box) || !int.TryParse(parts[2], out slot))
            return false;
        isParty = parts[0] == "P";
        return true;
    }

    private void Slot_DragOver(object sender, DragEventArgs e)
    {
        // Los archivos (.sav) siguen subiendo hasta el control para abrir la partida.
        if (!e.Data.GetDataPresent(SlotDragFormat)) return;
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void BoxSlot_Drop(int targetSlot, DragEventArgs e)
    {
        if (!TryReadSlotPayload(e, out bool fromParty, out int fromBox, out int fromSlot)) return;
        e.Handled = true;
        if (fromParty) return; // El equipo y las cajas no se ven a la vez: solo se mueve dentro de cada uno.

        if (_saveEditor.SwapBoxSlots(fromBox, fromSlot, _selectedBoxIndex, targetSlot))
        {
            RefreshBoxView();
            SelectBoxSlot(targetSlot);
            BtnSaveDisk.IsEnabled = true;
            SystemLogger.Instance.Info("PKHAX", $"Pokémon movido: {BoxLabel(fromBox)} #{fromSlot + 1} → {BoxLabel(_selectedBoxIndex)} #{targetSlot + 1}");
        }
    }

    private void PartySlot_Drop(int targetSlot, DragEventArgs e)
    {
        if (!TryReadSlotPayload(e, out bool fromParty, out _, out int fromSlot)) return;
        e.Handled = true;
        if (!fromParty) return;

        var sav = _saveEditor.ActiveSave;
        if (sav == null) return;
        // El equipo no admite huecos: soltar en una ranura vacía lo manda al final del equipo.
        int target = Math.Min(targetSlot, sav.PartyCount - 1);
        if (_saveEditor.SwapPartySlots(fromSlot, target))
        {
            RefreshPartyView();
            SelectPartySlot(target);
            SystemLogger.Instance.Info("PKHAX", $"Equipo reordenado: posición {fromSlot + 1} → {target + 1}");
        }
    }

    private void BoxNavButton_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(SlotDragFormat)) return;
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void PrevBox_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(SlotDragFormat)) PrevBox_Click(sender, e);
    }

    private void NextBox_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(SlotDragFormat)) NextBox_Click(sender, e);
    }

    private string BoxLabel(int box) => box >= 0 && box < _boxNames.Count ? _boxNames[box] : $"Caja {box + 1}";

    // =========================================================================
    // EDITOR LOAD & REFRESH (Screenshot #1 Layout)
    // =========================================================================

    public void LoadPokemonIntoEditor(PKM pkm, bool isParty, int slot, int box)
    {
        _currentEditorPkm = pkm.Clone();
        _isPartySelected = isParty;
        _selectedSlotIndex = slot;
        if (!isParty) _selectedBoxIndex = box; // al elegir el equipo no se cambia la caja que se está viendo

        _isUpdatingUi = true;
        try
        {
            RefreshEditorDisplay();

            BtnSetPokemon.IsEnabled = true;
            BtnCopyPokemon.IsEnabled = pkm.Species > 0;
            BtnPastePokemon.IsEnabled = _copiedPkm != null;
            BtnDeletePokemon.IsEnabled = true;
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void RefreshEditorDisplay()
    {
        if (_currentEditorPkm == null) return;
        var pkm = _currentEditorPkm;
        var sav = _saveEditor.ActiveSave;
        int gen = sav?.Generation ?? 6;

        // Large Sprite in Editor Top-Left
        if (pkm.Species > 0) SetPokemonIcon(ImgEditorPokemonSprite, pkm.Species, pkm.IsShiny);
        else { ImgEditorPokemonSprite.Tag = null; ImgEditorPokemonSprite.Source = null; }
        TxtEditorEmptyPlaceholder.Visibility = pkm.Species > 0 ? Visibility.Collapsed : Visibility.Visible;
        TxtEditorShinyStar.Visibility = pkm.IsShiny ? Visibility.Visible : Visibility.Collapsed;

        // Legality Icon in Editor Top-Left
        var (valid, report) = _saveEditor.GetLegality(pkm);
        TxtEditorLegalityIcon.Visibility = pkm.Species > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtEditorLegalityIcon.Kind = valid ? "check" : "warning";
        if (valid)
            TxtEditorLegalityIcon.SetResourceReference(PixelIcon.ForegroundProperty, "BrushEmerald");
        else
            TxtEditorLegalityIcon.Foreground = new SolidColorBrush(Color.FromRgb(255, 60, 60));
        TxtEditorLegalityIcon.ToolTip = valid ? LocalizationService.Pick("Legal según PKHeX Legality Engine", "Legal according to the PKHeX Legality Engine") : report;

        // Tab 1: Inicio
        TxtPid.Text = pkm.PID.ToString("X8");
        PickerSpecies.SelectedId = (int)pkm.Species;
        ChkIsNicknamed.IsChecked = pkm.IsNicknamed;
        TxtNickname.Text = pkm.Nickname;
        TxtExp.Text = pkm.EXP.ToString();
        TxtLevel.Text = pkm.CurrentLevel.ToString();
        PickerNature.SelectedId = (int)pkm.Nature;
        CmbForm.SelectedValue = (int)pkm.Form;
        PickerHeldItem.SelectedId = pkm.HeldItem;
        PickerAbility.SelectedId = pkm.Ability;
        TxtAbilityNum.Text = pkm.AbilityNumber.ToString();
        SelectLanguageInCombo(pkm.Language);

        ChkIsEgg.IsChecked = pkm.IsEgg;
        ChkPokerusInfected.IsChecked = pkm.PokerusDays > 0;
        ChkPokerusCured.IsChecked = pkm.PokerusStrain > 0 && pkm.PokerusDays == 0;

        // Tab 2: Encuentro
        PickerOriginGame.SelectedId = (int)pkm.Version;
        TxtMetLocation.Text = pkm.MetLocation.ToString();
        TxtMetLevel.Text = pkm.MetLevel.ToString();
        TxtMetDate.Text = pkm.MetDate?.ToString("yyyy-MM-dd") ?? DateTime.Now.ToString("yyyy-MM-dd");
        PickerBall.SelectedId = (int)pkm.Ball;
        ChkFateful.IsChecked = pkm.FatefulEncounter;

        // Tab 3: Estadísticas
        TxtIvHp.Text = pkm.IV_HP.ToString();
        TxtIvAtk.Text = pkm.IV_ATK.ToString();
        TxtIvDef.Text = pkm.IV_DEF.ToString();
        TxtIvSpA.Text = pkm.IV_SPA.ToString();
        TxtIvSpD.Text = pkm.IV_SPD.ToString();
        TxtIvSpe.Text = pkm.IV_SPE.ToString();

        TxtEvHp.Text = pkm.EV_HP.ToString();
        TxtEvAtk.Text = pkm.EV_ATK.ToString();
        TxtEvDef.Text = pkm.EV_DEF.ToString();
        TxtEvSpA.Text = pkm.EV_SPA.ToString();
        TxtEvSpD.Text = pkm.EV_SPD.ToString();
        TxtEvSpe.Text = pkm.EV_SPE.ToString();

        if (pkm.PersonalInfo != null)
        {
            TxtBaseHp.Text = pkm.PersonalInfo.HP.ToString();
            TxtBaseAtk.Text = pkm.PersonalInfo.ATK.ToString();
            TxtBaseDef.Text = pkm.PersonalInfo.DEF.ToString();
            TxtBaseSpA.Text = pkm.PersonalInfo.SPA.ToString();
            TxtBaseSpD.Text = pkm.PersonalInfo.SPD.ToString();
            TxtBaseSpe.Text = pkm.PersonalInfo.SPE.ToString();
        }

        RecalculateStats();

        // Tab 4: Movimiento
        PickerMove1.SelectedId = (int)pkm.Move1;
        PickerMove2.SelectedId = (int)pkm.Move2;
        PickerMove3.SelectedId = (int)pkm.Move3;
        PickerMove4.SelectedId = (int)pkm.Move4;

        TxtPp1.Text = pkm.Move1_PP.ToString();
        TxtPp2.Text = pkm.Move2_PP.ToString();
        TxtPp3.Text = pkm.Move3_PP.ToString();
        TxtPp4.Text = pkm.Move4_PP.ToString();

        CmbPpUp1.SelectedIndex = Math.Clamp(pkm.Move1_PPUps, 0, 3);
        CmbPpUp2.SelectedIndex = Math.Clamp(pkm.Move2_PPUps, 0, 3);
        CmbPpUp3.SelectedIndex = Math.Clamp(pkm.Move3_PPUps, 0, 3);
        CmbPpUp4.SelectedIndex = Math.Clamp(pkm.Move4_PPUps, 0, 3);

        PickerRelearn1.SelectedId = (int)pkm.RelearnMove1;
        PickerRelearn2.SelectedId = (int)pkm.RelearnMove2;
        PickerRelearn3.SelectedId = (int)pkm.RelearnMove3;
        PickerRelearn4.SelectedId = (int)pkm.RelearnMove4;

        // Tab 5: Cosmética
        ChkIsShiny.IsChecked = pkm.IsShiny;
        CmbGender.SelectedIndex = Math.Clamp((int)pkm.Gender, 0, 2);
        TxtFriendship.Text = pkm.CurrentFriendship.ToString();

        // Tab 6: EO/Varios
        TxtOtName.Text = pkm.OriginalTrainerName;
        CmbOtGender.SelectedIndex = Math.Clamp((int)pkm.OriginalTrainerGender, 0, 1);
        TxtOtTid.Text = pkm.TID16.ToString("D5");
        TxtOtSid.Text = pkm.SID16.ToString("D5");
        TxtEncryptionConstant.Text = pkm.EncryptionConstant.ToString("X8");
    }

    private void ApplyEditorToPKM()
    {
        if (_currentEditorPkm == null) return;
        var pkm = _currentEditorPkm;

        // PID
        if (uint.TryParse(TxtPid.Text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint pid))
            pkm.PID = pid;

        // Main
        if (PickerSpecies.SelectedId > 0) pkm.Species = (ushort)PickerSpecies.SelectedId;
        pkm.Nickname = TxtNickname.Text ?? "";
        pkm.IsNicknamed = ChkIsNicknamed.IsChecked == true;
        if (byte.TryParse(TxtLevel.Text, out byte lvl)) pkm.CurrentLevel = Math.Clamp(lvl, (byte)1, (byte)100);
        if (uint.TryParse(TxtExp.Text, out uint exp)) pkm.EXP = exp;
        ApplyNature(pkm, (Nature)PickerNature.SelectedId);
        if (CmbForm.SelectedValue is int form) pkm.Form = (byte)form;
        pkm.HeldItem = PickerHeldItem.SelectedId;
        pkm.Ability = PickerAbility.SelectedId;
        pkm.Language = GetSelectedLanguage();
        pkm.IsEgg = ChkIsEgg.IsChecked == true;

        // Met
        pkm.Version = (GameVersion)PickerOriginGame.SelectedId;
        if (ushort.TryParse(TxtMetLocation.Text, out ushort loc)) pkm.MetLocation = loc;
        if (byte.TryParse(TxtMetLevel.Text, out byte mlvl)) pkm.MetLevel = mlvl;
        if (DateOnly.TryParse(TxtMetDate.Text, out DateOnly mdate)) pkm.MetDate = mdate;
        pkm.Ball = (byte)PickerBall.SelectedId;
        pkm.FatefulEncounter = ChkFateful.IsChecked == true;

        // Stats
        if (int.TryParse(TxtIvHp.Text, out int ivHp)) pkm.IV_HP = Math.Clamp(ivHp, 0, 31);
        if (int.TryParse(TxtIvAtk.Text, out int ivAtk)) pkm.IV_ATK = Math.Clamp(ivAtk, 0, 31);
        if (int.TryParse(TxtIvDef.Text, out int ivDef)) pkm.IV_DEF = Math.Clamp(ivDef, 0, 31);
        if (int.TryParse(TxtIvSpA.Text, out int ivSpA)) pkm.IV_SPA = Math.Clamp(ivSpA, 0, 31);
        if (int.TryParse(TxtIvSpD.Text, out int ivSpD)) pkm.IV_SPD = Math.Clamp(ivSpD, 0, 31);
        if (int.TryParse(TxtIvSpe.Text, out int ivSpe)) pkm.IV_SPE = Math.Clamp(ivSpe, 0, 31);

        if (int.TryParse(TxtEvHp.Text, out int evHp)) pkm.EV_HP = Math.Clamp(evHp, 0, 252);
        if (int.TryParse(TxtEvAtk.Text, out int evAtk)) pkm.EV_ATK = Math.Clamp(evAtk, 0, 252);
        if (int.TryParse(TxtEvDef.Text, out int evDef)) pkm.EV_DEF = Math.Clamp(evDef, 0, 252);
        if (int.TryParse(TxtEvSpA.Text, out int evSpA)) pkm.EV_SPA = Math.Clamp(evSpA, 0, 252);
        if (int.TryParse(TxtEvSpD.Text, out int evSpD)) pkm.EV_SPD = Math.Clamp(evSpD, 0, 252);
        if (int.TryParse(TxtEvSpe.Text, out int evSpe)) pkm.EV_SPE = Math.Clamp(evSpe, 0, 252);

        if (pkm.PersonalInfo != null)
        {
            var stats = pkm.GetStats(pkm.PersonalInfo);
            pkm.SetStats(stats);
        }

        // Attacks
        pkm.Move1 = (ushort)PickerMove1.SelectedId;
        pkm.Move2 = (ushort)PickerMove2.SelectedId;
        pkm.Move3 = (ushort)PickerMove3.SelectedId;
        pkm.Move4 = (ushort)PickerMove4.SelectedId;

        if (int.TryParse(TxtPp1.Text, out int pp1)) pkm.Move1_PP = pp1;
        if (int.TryParse(TxtPp2.Text, out int pp2)) pkm.Move2_PP = pp2;
        if (int.TryParse(TxtPp3.Text, out int pp3)) pkm.Move3_PP = pp3;
        if (int.TryParse(TxtPp4.Text, out int pp4)) pkm.Move4_PP = pp4;

        pkm.Move1_PPUps = Math.Clamp(CmbPpUp1.SelectedIndex, 0, 3);
        pkm.Move2_PPUps = Math.Clamp(CmbPpUp2.SelectedIndex, 0, 3);
        pkm.Move3_PPUps = Math.Clamp(CmbPpUp3.SelectedIndex, 0, 3);
        pkm.Move4_PPUps = Math.Clamp(CmbPpUp4.SelectedIndex, 0, 3);

        pkm.RelearnMove1 = (ushort)PickerRelearn1.SelectedId;
        pkm.RelearnMove2 = (ushort)PickerRelearn2.SelectedId;
        pkm.RelearnMove3 = (ushort)PickerRelearn3.SelectedId;
        pkm.RelearnMove4 = (ushort)PickerRelearn4.SelectedId;

        // Cosmetics
        pkm.SetIsShiny(ChkIsShiny.IsChecked == true);
        pkm.Gender = (byte)CmbGender.SelectedIndex;
        if (byte.TryParse(TxtFriendship.Text, out byte f)) pkm.CurrentFriendship = f;

        // OT
        pkm.OriginalTrainerName = TxtOtName.Text ?? "";
        pkm.OriginalTrainerGender = (byte)CmbOtGender.SelectedIndex;
        if (ushort.TryParse(TxtOtTid.Text, out ushort tid)) pkm.TID16 = tid;
        if (ushort.TryParse(TxtOtSid.Text, out ushort sid)) pkm.SID16 = sid;
        if (uint.TryParse(TxtEncryptionConstant.Text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint ec))
            pkm.EncryptionConstant = ec;

        pkm.RefreshChecksum();
    }

    private void RecalculateStats()
    {
        if (_currentEditorPkm == null || _currentEditorPkm.PersonalInfo == null) return;
        try
        {
            byte lvl = byte.TryParse(TxtLevel.Text, out byte l) ? Math.Clamp(l, (byte)1, (byte)100) : (byte)1;
            int ivHp = int.TryParse(TxtIvHp.Text, out int ihp) ? Math.Clamp(ihp, 0, 31) : 0;
            int ivAtk = int.TryParse(TxtIvAtk.Text, out int iatk) ? Math.Clamp(iatk, 0, 31) : 0;
            int ivDef = int.TryParse(TxtIvDef.Text, out int idef) ? Math.Clamp(idef, 0, 31) : 0;
            int ivSpA = int.TryParse(TxtIvSpA.Text, out int ispa) ? Math.Clamp(ispa, 0, 31) : 0;
            int ivSpD = int.TryParse(TxtIvSpD.Text, out int ispd) ? Math.Clamp(ispd, 0, 31) : 0;
            int ivSpe = int.TryParse(TxtIvSpe.Text, out int ispe) ? Math.Clamp(ispe, 0, 31) : 0;

            int evHp = int.TryParse(TxtEvHp.Text, out int ehp) ? Math.Clamp(ehp, 0, 252) : 0;
            int evAtk = int.TryParse(TxtEvAtk.Text, out int eatk) ? Math.Clamp(eatk, 0, 252) : 0;
            int evDef = int.TryParse(TxtEvDef.Text, out int edef) ? Math.Clamp(edef, 0, 252) : 0;
            int evSpA = int.TryParse(TxtEvSpA.Text, out int espa) ? Math.Clamp(espa, 0, 252) : 0;
            int evSpD = int.TryParse(TxtEvSpD.Text, out int espd) ? Math.Clamp(espd, 0, 252) : 0;
            int evSpe = int.TryParse(TxtEvSpe.Text, out int espe) ? Math.Clamp(espe, 0, 252) : 0;

            _currentEditorPkm.CurrentLevel = lvl;
            _currentEditorPkm.IV_HP = ivHp;
            _currentEditorPkm.IV_ATK = ivAtk;
            _currentEditorPkm.IV_DEF = ivDef;
            _currentEditorPkm.IV_SPA = ivSpA;
            _currentEditorPkm.IV_SPD = ivSpD;
            _currentEditorPkm.IV_SPE = ivSpe;

            _currentEditorPkm.EV_HP = evHp;
            _currentEditorPkm.EV_ATK = evAtk;
            _currentEditorPkm.EV_DEF = evDef;
            _currentEditorPkm.EV_SPA = evSpA;
            _currentEditorPkm.EV_SPD = evSpD;
            _currentEditorPkm.EV_SPE = evSpe;

            ApplyNature(_currentEditorPkm, (Nature)PickerNature.SelectedId);

            var stats = _currentEditorPkm.GetStats(_currentEditorPkm.PersonalInfo);
            TxtTotalHp.Text = stats[0].ToString();
            TxtTotalAtk.Text = stats[1].ToString();
            TxtTotalDef.Text = stats[2].ToString();
            TxtTotalSpe.Text = stats[3].ToString();
            TxtTotalSpA.Text = stats[4].ToString();
            TxtTotalSpD.Text = stats[5].ToString();

            int totalEv = evHp + evAtk + evDef + evSpA + evSpD + evSpe;
            TxtTotalEvsDisplay.Text = $"{totalEv} / 510";
            if (totalEv > 510)
                TxtTotalEvsDisplay.Foreground = Brushes.OrangeRed;
            else
                TxtTotalEvsDisplay.SetResourceReference(TextBlock.ForegroundProperty, "BrushEmerald");
        }
        catch { }
    }

    // ── Iconos de Pokémon y de objetos ─────────────────────────────
    // Todos los Pokémon con el MISMO tamaño de píxel, como en el juego: cada píxel del icono ocupa un
    // número entero de píxeles de pantalla (nítido, todos iguales). Los Pokémon usan el marco fijo de 40×30
    // de Showdown, sin recortar, al mayor múltiplo que quepa en el hueco: crece con la ventana.
    // Los objetos, también a píxel entero, van pegados a la esquina inferior derecha del Pokémon.
    private const double ItemFill = 0.3;
    private readonly Dictionary<Image, Size> _iconNativeSize = new();
    private readonly Dictionary<Image, Image> _itemOwner = new();   // objeto → su Pokémon
    private readonly Dictionary<Image, Image> _iconItem = new();    // Pokémon → su objeto

    private static Image NewIconImage()
    {
        var img = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        return img;
    }

    private static Image NewItemImage()
    {
        var img = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        return img;
    }

    /// <summary>
    /// Tamaño (en unidades lógicas) de un icono de <paramref name="native"/> píxeles con <paramref name="pixels"/>
    /// píxeles de pantalla por píxel del icono; si así no cabe en <paramref name="limit"/> (lo que mide el hueco), baja de paso en paso
    /// (y por debajo de 1:1 se reduce lo justo).
    /// </summary>
    private static Size PixelArtSize(Visual v, Size native, double limit, int pixels)
    {
        double dpi = VisualTreeHelper.GetDpi(v).DpiScaleX;
        double fitDevice = Math.Min(limit / native.Width, limit / native.Height) * dpi;
        double device = fitDevice >= 1 ? Math.Min(pixels, Math.Floor(fitDevice + 0.001)) : fitDevice;
        double s = Math.Max(device, 0.01) / dpi;
        return new Size(Math.Max(1, native.Width * s), Math.Max(1, native.Height * s));
    }

    /// <summary>Píxeles de pantalla por píxel de icono que tocan en un cuadrado de <paramref name="box"/>.</summary>
    private static int PixelsFor(Visual v, double box, double typical) =>
        Math.Max(1, (int)Math.Round(box / typical * VisualTreeHelper.GetDpi(v).DpiScaleX));

    private void FitIcon(Image img)
    {
        if (!_iconNativeSize.TryGetValue(img, out var n) || img.Parent is not FrameworkElement host || host.ActualWidth < 4) return;
        // El marco de 40×30 ya trae margen transparente: se amplía al mayor múltiplo entero que quepa en el hueco.
        double dpi = VisualTreeHelper.GetDpi(img).DpiScaleX;
        // (Se mide por la zona útil, 4 px menos por lado de ancho y 1 de alto: el borde del marco es transparente.)
        double fit = Math.Min(host.ActualWidth / (n.Width - 4), host.ActualHeight / (n.Height - 2)) * dpi;
        double device = fit >= 1 ? Math.Floor(fit + 0.001) : fit;
        img.Width = n.Width * device / dpi;
        img.Height = n.Height * device / dpi;
        if (_iconItem.TryGetValue(img, out var item)) FitItem(item);
    }

    private void FitItem(Image item)
    {
        if (!_iconNativeSize.TryGetValue(item, out var n) || item.Parent is not FrameworkElement host || host.ActualWidth < 4) return;
        double box = Math.Min(host.ActualWidth, host.ActualHeight) * ItemFill;
        var size = PixelArtSize(item, n, box, PixelsFor(item, box, 20));
        item.Width = size.Width;
        item.Height = size.Height;

        // Esquina inferior derecha del Pokémon, montando un tercio sobre él (sin salirse del hueco).
        double gapX = 2, gapY = 2;
        if (_itemOwner.TryGetValue(item, out var icon) && icon.Source != null && !double.IsNaN(icon.Width))
        {
            gapX = Math.Max(2, (host.ActualWidth - icon.Width) / 2 - item.Width / 3);
            gapY = Math.Max(2, (host.ActualHeight - icon.Height) / 2 - item.Height / 3);
        }
        item.Margin = new Thickness(0, 0, gapX, gapY);
    }

    /// <summary>Icono de Showdown (marco fijo de 40×30, sin recortar): así todos salen a la misma escala.</summary>
    private async void SetPokemonIcon(Image target, int species, bool shiny)
    {
        var key = (species, shiny);
        target.Tag = key;
        target.Source = null;
        if (species <= 0) return;
        var icon = await PokeIcon.GetAsync(species, shiny);
        if (!Equals(target.Tag, key) || icon == null) return;
        _iconNativeSize[target] = new Size(icon.PixelWidth, icon.PixelHeight);
        target.Source = icon;
        FitIcon(target);
    }

    private void SetHeldItemIcon(Image item, int heldItem)
    {
        if (heldItem <= 0)
        {
            item.Tag = null;
            item.Source = null;
            item.Visibility = Visibility.Collapsed;
            return;
        }
        var strings = GameInfo.GetStrings(LocalizationService.Instance.CurrentLanguageCode);
        item.ToolTip = LocalizationService.Pick("Objeto: ", "Item: ") + (heldItem < strings.Item.Count ? strings.Item[heldItem] : $"#{heldItem}");
        item.Visibility = Visibility.Visible;
        LoadScaledIcon(item, SpriteCacheService.GetItemSpriteUrl(heldItem), FitItem);
    }

    /// <summary>
    /// Carga un icono, le quita el margen transparente y lo ajusta con <paramref name="fit"/>.
    /// Si aún se está descargando, se pone al terminar (si el hueco no ha cambiado entretanto).
    /// </summary>
    private void LoadScaledIcon(Image target, string url, Action<Image> fit)
    {
        target.Tag = url;
        target.Source = null;
        if (string.IsNullOrWhiteSpace(url)) return;
        BitmapImage bmp;
        try
        {
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url, UriKind.RelativeOrAbsolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
        }
        catch { return; }

        void Apply()
        {
            if (!Equals(target.Tag, url)) return;
            var trimmed = TrimTransparent(bmp);
            _iconNativeSize[target] = new Size(trimmed.PixelWidth, trimmed.PixelHeight);
            target.Source = trimmed;
            fit(target);
        }
        if (bmp.IsDownloading) bmp.DownloadCompleted += (_, _) => Apply();
        else Apply();
    }

    private static BitmapSource TrimTransparent(BitmapSource src)
    {
        try
        {
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[y * stride + x * 4 + 3] > 0)
                    {
                        if (x < x0) x0 = x; if (x > x1) x1 = x;
                        if (y < y0) y0 = y; if (y > y1) y1 = y;
                    }
            if (x1 < 0) return src;
            var cropped = new CroppedBitmap(bgra, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
            cropped.Freeze();
            return cropped;
        }
        catch { return src; }
    }

    private static ImageSource? LoadBitmap(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url, UriKind.RelativeOrAbsolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.EndInit();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    // =========================================================================
    // EVENT HANDLERS
    // =========================================================================

    private void PickerSpecies_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        int sp = PickerSpecies.SelectedId;
        if (sp > 0)
        {
            _currentEditorPkm.Species = (ushort)sp;
            if (_currentEditorPkm.PersonalInfo != null)
            {
                TxtBaseHp.Text = _currentEditorPkm.PersonalInfo.HP.ToString();
                TxtBaseAtk.Text = _currentEditorPkm.PersonalInfo.ATK.ToString();
                TxtBaseDef.Text = _currentEditorPkm.PersonalInfo.DEF.ToString();
                TxtBaseSpA.Text = _currentEditorPkm.PersonalInfo.SPA.ToString();
                TxtBaseSpD.Text = _currentEditorPkm.PersonalInfo.SPD.ToString();
                TxtBaseSpe.Text = _currentEditorPkm.PersonalInfo.SPE.ToString();
            }
            RecalculateStats();
            RefreshEditorDisplay();
        }
    }

    private void CmbForm_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        if (CmbForm.SelectedValue is int form)
        {
            _currentEditorPkm.Form = (byte)form;
            RefreshEditorDisplay();
        }
    }

    private void PickerAbility_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.Ability = PickerAbility.SelectedId;
        TxtAbilityNum.Text = _currentEditorPkm.AbilityNumber.ToString();
    }

    private void PickerNature_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        RecalculateStats();
    }

    private void PickerHeldItem_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.HeldItem = PickerHeldItem.SelectedId;
    }

    private void PickerOriginGame_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.Version = (GameVersion)PickerOriginGame.SelectedId;
    }

    private void PickerBall_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.Ball = (byte)PickerBall.SelectedId;
    }

    private void PickerMove_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.Move1 = (ushort)PickerMove1.SelectedId;
        _currentEditorPkm.Move2 = (ushort)PickerMove2.SelectedId;
        _currentEditorPkm.Move3 = (ushort)PickerMove3.SelectedId;
        _currentEditorPkm.Move4 = (ushort)PickerMove4.SelectedId;
    }

    private void PickerRelearn_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        _currentEditorPkm.RelearnMove1 = (ushort)PickerRelearn1.SelectedId;
        _currentEditorPkm.RelearnMove2 = (ushort)PickerRelearn2.SelectedId;
        _currentEditorPkm.RelearnMove3 = (ushort)PickerRelearn3.SelectedId;
        _currentEditorPkm.RelearnMove4 = (ushort)PickerRelearn4.SelectedId;
    }

    private void TxtLevel_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        RecalculateStats();
    }

    private void StatInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        RecalculateStats();
    }

    private void ChkIsShiny_CheckedChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _currentEditorPkm == null) return;
        bool isShiny = ChkIsShiny.IsChecked == true;
        _currentEditorPkm.SetIsShiny(isShiny);
        RefreshEditorDisplay();
    }

    private void GeneratePid_Click(object sender, RoutedEventArgs e)
    {
        uint pid = Util.Rand32();
        TxtPid.Text = pid.ToString("X8");
        if (_currentEditorPkm != null)
        {
            _currentEditorPkm.PID = pid;
            RefreshEditorDisplay();
        }
    }

    private void InvertPid_Click(object sender, RoutedEventArgs e)
    {
        if (uint.TryParse(TxtPid.Text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint pid))
        {
            uint inverted = ~pid;
            TxtPid.Text = inverted.ToString("X8");
            if (_currentEditorPkm != null)
            {
                _currentEditorPkm.PID = inverted;
                RefreshEditorDisplay();
            }
        }
    }

    private void MaxIVs_Click(object sender, RoutedEventArgs e)
    {
        _isUpdatingUi = true;
        try
        {
            TxtIvHp.Text = "31";
            TxtIvAtk.Text = "31";
            TxtIvDef.Text = "31";
            TxtIvSpA.Text = "31";
            TxtIvSpD.Text = "31";
            TxtIvSpe.Text = "31";
        }
        finally
        {
            _isUpdatingUi = false;
        }
        RecalculateStats();
    }

    private void ClearEVs_Click(object sender, RoutedEventArgs e)
    {
        _isUpdatingUi = true;
        try
        {
            TxtEvHp.Text = "0";
            TxtEvAtk.Text = "0";
            TxtEvDef.Text = "0";
            TxtEvSpA.Text = "0";
            TxtEvSpD.Text = "0";
            TxtEvSpe.Text = "0";
        }
        finally
        {
            _isUpdatingUi = false;
        }
        RecalculateStats();
    }

    private void SetPokemon_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditorPkm == null || _saveEditor.ActiveSave == null) return;
        ApplyEditorToPKM();

        bool success;
        if (_isPartySelected)
        {
            success = _saveEditor.SetPartySlot(_selectedSlotIndex, _currentEditorPkm);
            RefreshPartyView();
        }
        else
        {
            success = _saveEditor.SetBoxSlot(_selectedBoxIndex, _selectedSlotIndex, _currentEditorPkm);
            RefreshBoxView();
        }

        if (success)
        {
            SystemLogger.Instance.Success("PKHAX", $"Pokémon fijado con éxito en {(_isPartySelected ? $"Equipo #{_selectedSlotIndex + 1}" : $"Caja {_selectedBoxIndex + 1} Ranura {_selectedSlotIndex + 1}")}");
            MessageBox.Show($"¡Pokémon guardado con éxito en la ranura seleccionada!\n\nDestino: {(_isPartySelected ? $"Equipo #{_selectedSlotIndex + 1}" : $"Caja {_selectedBoxIndex + 1} Ranura {_selectedSlotIndex + 1}")}",
                "Fijado Completado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void CopyPokemon_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditorPkm == null || _currentEditorPkm.Species == 0) return;
        ApplyEditorToPKM();
        _copiedPkm = _currentEditorPkm.Clone();
        BtnPastePokemon.IsEnabled = _saveEditor.ActiveSave != null;

        string name = SpeciesName.GetSpeciesNameGeneration(_copiedPkm.Species, (int)LanguageID.Spanish, (byte)Math.Max((int)_copiedPkm.Format, 1));
        SystemLogger.Instance.Info("PKHAX", $"Pokémon copiado: {name} (Nv. {_copiedPkm.CurrentLevel})");
        StatusFlash($"📄 {name} copiado. Elige un hueco y pulsa Pegar.");
    }

    private void PastePokemon_Click(object sender, RoutedEventArgs e)
    {
        if (_copiedPkm == null || _saveEditor.ActiveSave == null) return;

        var pkm = _saveEditor.PrepareForPaste(_copiedPkm);
        if (pkm == null)
        {
            MessageBox.Show("No se puede pegar este Pokémon en esta partida (es de un formato que no se puede convertir).",
                "Pegar", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var existing = _isPartySelected ? _saveEditor.GetPartySlot(_selectedSlotIndex) : _saveEditor.GetBoxSlot(_selectedBoxIndex, _selectedSlotIndex);
        if (existing != null && existing.Species > 0)
        {
            string oldName = SpeciesName.GetSpeciesNameGeneration(existing.Species, (int)LanguageID.Spanish, (byte)_saveEditor.ActiveSave.Generation);
            var ok = MessageBox.Show($"En este hueco ya está {oldName} (Nv. {existing.CurrentLevel}). ¿Quieres reemplazarlo por el Pokémon copiado?",
                "Pegar", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (ok != MessageBoxResult.Yes) return;
        }

        bool success;
        int slot = _selectedSlotIndex;
        if (_isPartySelected)
        {
            success = _saveEditor.SetPartySlot(slot, pkm);
            slot = Math.Min(slot, Math.Max(0, _saveEditor.ActiveSave.PartyCount - 1)); // el equipo no deja huecos
            RefreshPartyView();
            if (success) SelectPartySlot(slot);
        }
        else
        {
            success = _saveEditor.SetBoxSlot(_selectedBoxIndex, slot, pkm);
            RefreshBoxView();
            if (success) SelectBoxSlot(slot);
        }

        if (success)
        {
            string where = _isPartySelected ? $"Equipo #{slot + 1}" : $"{BoxLabel(_selectedBoxIndex)} · ranura {slot + 1}";
            SystemLogger.Instance.Success("PKHAX", $"Pokémon pegado en {where}");
            StatusFlash($"📋 Pegado en {where}. Pulsa Guardar en Disco para escribirlo en la partida.");
        }
    }

    /// <summary>Muestra un aviso breve en la barra de la caja, sin ventanas emergentes.</summary>
    private void StatusFlash(string message)
    {
        PixelText.SetText(TxtSelectedBoxSlotName, message);
    }

    private void DeletePokemon_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null) return;

        var res = MessageBox.Show("¿Seguro que deseas borrar el Pokémon de esta ranura?", "Confirmar Borrado", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes)
        {
            if (_isPartySelected)
            {
                _saveEditor.ClearPartySlot(_selectedSlotIndex);
                RefreshPartyView();
            }
            else
            {
                _saveEditor.ClearBoxSlot(_selectedBoxIndex, _selectedSlotIndex);
                RefreshBoxView();
            }
            SystemLogger.Instance.Info("PKHAX", $"Ranura vaciada: {(_isPartySelected ? $"Equipo #{_selectedSlotIndex + 1}" : $"Caja {_selectedBoxIndex + 1} Ranura {_selectedSlotIndex + 1}")}");
        }
    }

    private void BoxSelectorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null || BoxSelectorCombo.SelectedIndex < 0) return;
        _selectedBoxIndex = BoxSelectorCombo.SelectedIndex;
        RefreshBoxView();
    }

    private void ReloadBox_Click(object sender, RoutedEventArgs e)
    {
        RefreshBoxView();
    }

    private void PrevBox_Click(object sender, RoutedEventArgs e)
    {
        if (BoxSelectorCombo.SelectedIndex > 0)
            BoxSelectorCombo.SelectedIndex--;
    }

    private void NextBox_Click(object sender, RoutedEventArgs e)
    {
        if (BoxSelectorCombo.SelectedIndex < BoxSelectorCombo.Items.Count - 1)
            BoxSelectorCombo.SelectedIndex++;
    }

    private void SearchPokemon_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null)
        {
            MessageBox.Show("Por favor, abre una partida primero.", "Sin Partida", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var win = new BoxSearchWindow(_saveEditor, _boxNames) { Owner = Window.GetWindow(this) };
        if (win.ShowDialog() != true || win.SelectedResult is not { } hit) return;

        if (hit.IsParty)
        {
            TabSaveEquipo.IsChecked = true;
            SelectPartySlot(hit.Slot);
        }
        else
        {
            TabSaveCaja.IsChecked = true;
            if (BoxSelectorCombo.SelectedIndex != hit.Box)
                BoxSelectorCombo.SelectedIndex = hit.Box; // refresca la caja
            SelectBoxSlot(hit.Slot);
        }
    }

    // =========================================================================
    // NATURALEZA ALEATORIA, IDIOMA Y LIMPIAR MOVIMIENTOS
    // =========================================================================

    /// <summary>
    /// Qué sube y qué baja una naturaleza. En los juegos van de 5 en 5: id / 5 es la que
    /// sube y id % 5 la que baja, en el orden Ataque, Defensa, Velocidad, At. Esp., Def. Esp.
    /// </summary>
    private static string NatureEffect(int id, bool english)
    {
        string[] stats = english
            ? new[] { "Atk", "Def", "Spe", "SpA", "SpD" }
            : new[] { "Atq", "Def", "Vel", "AtE", "DfE" };
        if (id < 0 || id >= 25) return string.Empty;
        int up = id / 5, down = id % 5;
        if (up == down) return english ? "neutral" : "neutra";
        return $"+{stats[up]} -{stats[down]}";
    }

    private void RandomNature_Click(object sender, RoutedEventArgs e)
    {
        int current = PickerNature.SelectedId;
        int nature;
        do { nature = _rng.Next(25); } while (nature == current);
        PickerNature.SelectedId = nature;

        if (_currentEditorPkm != null)
        {
            ApplyNature(_currentEditorPkm, (Nature)nature);
            RecalculateStats();
        }
    }

    /// <summary>
    /// En Gen 3 y 4 la naturaleza sale del PID (PID % 25), así que se busca otro PID que dé
    /// esa naturaleza conservando el byte bajo (sexo y habilidad) y si es variocolor o no.
    /// Desde Gen 5 la naturaleza se guarda aparte y basta con asignarla.
    /// </summary>
    private void ApplyNature(PKM pkm, Nature nature)
    {
        if (pkm.Format > 4)
        {
            pkm.Nature = nature;
            return;
        }
        if (pkm.Species == 0 || pkm.Nature == nature) return;

        uint originalPid = pkm.PID;
        bool wasShiny = pkm.IsShiny;
        for (int attempt = 0; attempt < 2_000_000; attempt++)
        {
            uint candidate = (Util.Rand32() & 0xFFFFFF00u) | (originalPid & 0xFFu);
            if (candidate % 25 != (uint)nature) continue;
            pkm.PID = candidate;
            if (pkm.IsShiny == wasShiny)
            {
                bool wasUpdating = _isUpdatingUi;
                _isUpdatingUi = true;
                TxtPid.Text = candidate.ToString("X8");
                _isUpdatingUi = wasUpdating;
                return;
            }
        }
        pkm.PID = originalPid; // no debería pasar; se deja como estaba
    }

    private void SelectLanguageInCombo(int languageId)
    {
        foreach (var obj in CmbLanguage.Items)
        {
            if (obj is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int id) &&
                (id == languageId || (id == (int)LanguageID.ChineseS && languageId == (int)LanguageID.ChineseT)))
            {
                CmbLanguage.SelectedItem = item;
                return;
            }
        }
        CmbLanguage.SelectedIndex = 0;
    }

    private int GetSelectedLanguage()
    {
        if (CmbLanguage.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int id))
        {
            // Si el Pokémon ya era chino tradicional se respeta.
            if (id == (int)LanguageID.ChineseS && _currentEditorPkm?.Language == (int)LanguageID.ChineseT)
                return (int)LanguageID.ChineseT;
            return id;
        }
        return (int)LanguageID.Spanish;
    }

    private void ClearMoves_Click(object sender, RoutedEventArgs e)
    {
        foreach (var picker in new[] { PickerMove1, PickerMove2, PickerMove3, PickerMove4, PickerRelearn1, PickerRelearn2, PickerRelearn3, PickerRelearn4 })
            picker.SelectedId = 0;
        foreach (var pp in new[] { TxtPp1, TxtPp2, TxtPp3, TxtPp4 })
            pp.Text = "0";
        foreach (var ups in new[] { CmbPpUp1, CmbPpUp2, CmbPpUp3, CmbPpUp4 })
            ups.SelectedIndex = 0;

        if (_currentEditorPkm != null)
        {
            _currentEditorPkm.Move1 = _currentEditorPkm.Move2 = _currentEditorPkm.Move3 = _currentEditorPkm.Move4 = 0;
            _currentEditorPkm.RelearnMove1 = _currentEditorPkm.RelearnMove2 = _currentEditorPkm.RelearnMove3 = _currentEditorPkm.RelearnMove4 = 0;
        }
    }

    // =========================================================================
    // EXPORTAR EQUIPO A POKÉMON SHOWDOWN
    // =========================================================================

    private void ExportTeamShowdown_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null) return;

        string text = _saveEditor.GetPartyShowdownText();
        if (string.IsNullOrWhiteSpace(text))
        {
            MessageBox.Show("El equipo está vacío (los huevos no se exportan).", "Exportar equipo", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"No se pudo copiar al portapapeles:\n{ex.Message}", "Exportar equipo", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int count = text.Split(new[] { Environment.NewLine + Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries).Length;
        SystemLogger.Instance.Success("PKHAX", $"Equipo exportado a Showdown ({count} Pokémon) y copiado al portapapeles");
        MessageBox.Show(
            $"Equipo copiado al portapapeles ({count} Pokémon).\n\nEn Pokémon Showdown: Teambuilder → New Team → Import from text → pega (Ctrl+V) → Save.",
            "Exportar equipo", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // =========================================================================
    // TAB SWITCHING (LEFT VERTICAL TABS & RIGHT HORIZONTAL TABS)
    // =========================================================================

    private void EditorTab_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelEditorInicio == null || PanelEditorEncuentro == null || PanelEditorEstadisticas == null || PanelEditorMovimiento == null || PanelEditorCosmetica == null || PanelEditorEoVarios == null)
            return;

        PanelEditorInicio.Visibility = TabEditorInicio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEditorEncuentro.Visibility = TabEditorEncuentro.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEditorEstadisticas.Visibility = TabEditorEstadisticas.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEditorMovimiento.Visibility = TabEditorMovimiento.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEditorCosmetica.Visibility = TabEditorInicio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEditorEoVarios.Visibility = TabEditorEncuentro.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveTab_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelSaveCaja == null || PanelSaveEquipo == null || PanelSaveInventario == null)
            return;

        PanelSaveCaja.Visibility = TabSaveCaja.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSaveEquipo.Visibility = TabSaveEquipo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSaveInventario.Visibility = TabSaveInventario.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenEggLocke_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor.ActiveSave == null)
        {
            MessageBox.Show("Por favor, abre una partida primero antes de generar huevos.", "Sin Partida", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var eggWin = new EggLockeWindow(_saveEditor, _selectedBoxIndex)
        {
            Owner = Window.GetWindow(this)
        };

        if (eggWin.ShowDialog() == true)
        {
            RefreshBoxView();
            if (BtnSaveDisk != null) BtnSaveDisk.IsEnabled = true;
        }
    }

}
