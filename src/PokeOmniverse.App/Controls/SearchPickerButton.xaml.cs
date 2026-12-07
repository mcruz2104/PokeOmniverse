using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PokeOmniverse.App.Controls;

public partial class SearchPickerButton : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(IEnumerable),
            typeof(SearchPickerButton),
            new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty SelectedIdProperty =
        DependencyProperty.Register(
            nameof(SelectedId),
            typeof(int),
            typeof(SearchPickerButton),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedIdChanged));

    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(
            nameof(SelectedItem),
            typeof(SearchPickerItem),
            typeof(SearchPickerButton),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PlaceholderProperty =
        DependencyProperty.Register(
            nameof(Placeholder),
            typeof(string),
            typeof(SearchPickerButton),
            new PropertyMetadata("(Ninguno)", OnPlaceholderChanged));

    public static readonly RoutedEvent SelectionChangedEvent =
        EventManager.RegisterRoutedEvent(
            nameof(SelectionChanged),
            RoutingStrategy.Bubble,
            typeof(RoutedEventHandler),
            typeof(SearchPickerButton));

    public event RoutedEventHandler SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public int SelectedId
    {
        get => (int)GetValue(SelectedIdProperty);
        set => SetValue(SelectedIdProperty, value);
    }

    public SearchPickerItem? SelectedItem
    {
        get => (SearchPickerItem?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    private List<SearchPickerItem> _rawItems = new();
    private bool _isInternalSelection = false;

    public SearchPickerButton()
    {
        InitializeComponent();
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SearchPickerButton picker)
        {
            picker.RefreshItems();
        }
    }

    private static void OnSelectedIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SearchPickerButton picker)
        {
            picker.SyncSelectedFromId((int)e.NewValue);
        }
    }

    private static void OnPlaceholderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SearchPickerButton picker)
        {
            picker.UpdateTriggerText();
        }
    }

    private void RefreshItems()
    {
        _rawItems.Clear();
        if (ItemsSource != null)
        {
            foreach (var obj in ItemsSource)
            {
                if (obj is SearchPickerItem item)
                {
                    _rawItems.Add(item);
                }
                else if (obj != null)
                {
                    // Duck typing for objects having Id, Name, DisplayText
                    int id = 0;
                    string name = obj.ToString() ?? "";
                    string display = name;

                    var idProp = obj.GetType().GetProperty("Id");
                    if (idProp != null && idProp.GetValue(obj) is int iVal) id = iVal;

                    var nameProp = obj.GetType().GetProperty("Name");
                    if (nameProp != null && nameProp.GetValue(obj) is string nVal) name = nVal;

                    var dispProp = obj.GetType().GetProperty("DisplayText");
                    if (dispProp != null && dispProp.GetValue(obj) is string dVal) display = dVal;

                    _rawItems.Add(new SearchPickerItem { Id = id, Name = name, DisplayText = display });
                }
            }
        }

        SyncSelectedFromId(SelectedId);
    }

    private void SyncSelectedFromId(int id)
    {
        var match = _rawItems.FirstOrDefault(i => i.Id == id);
        SelectedItem = match;
        UpdateTriggerText();
    }

    private void UpdateTriggerText()
    {
        BtnTrigger.ApplyTemplate();
        var textBlock = (TextBlock?)BtnTrigger.Template?.FindName("TxtSelected", BtnTrigger);
        string text = SelectedItem != null
            ? (!string.IsNullOrEmpty(SelectedItem.DisplayText) ? SelectedItem.DisplayText : SelectedItem.Name)
            : Placeholder;

        if (textBlock != null)
        {
            textBlock.Text = text;
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        UpdateTriggerText();
    }

    private void PickerPopup_Opened(object sender, EventArgs e)
    {
        _isInternalSelection = true;
        TxtSearch.Text = string.Empty;
        LstItems.ItemsSource = _rawItems;
        _isInternalSelection = false;

        if (SelectedItem != null)
        {
            LstItems.SelectedItem = _rawItems.FirstOrDefault(i => i.Id == SelectedItem.Id);
            if (LstItems.SelectedItem != null)
            {
                LstItems.ScrollIntoView(LstItems.SelectedItem);
            }
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            TxtSearch.Focus();
            TxtSearch.SelectAll();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void PickerPopup_Closed(object sender, EventArgs e)
    {
        BtnTrigger.IsChecked = false;
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = TxtSearch.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            _isInternalSelection = true;
            LstItems.ItemsSource = _rawItems;
            _isInternalSelection = false;
            return;
        }

        var filtered = _rawItems.Where(item =>
            item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.Id.ToString().Contains(query) ||
            item.DisplayText.Contains(query, StringComparison.OrdinalIgnoreCase)
        ).ToList();

        _isInternalSelection = true;
        LstItems.ItemsSource = filtered;
        if (filtered.Count > 0)
        {
            LstItems.SelectedIndex = 0;
        }
        _isInternalSelection = false;
    }

    private void TxtSearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            LstItems.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (LstItems.SelectedItem is SearchPickerItem item)
            {
                CommitSelection(item);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            BtnTrigger.IsChecked = false;
            e.Handled = true;
        }
    }

    private void LstItems_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (LstItems.SelectedItem is SearchPickerItem item)
            {
                CommitSelection(item);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            BtnTrigger.IsChecked = false;
            e.Handled = true;
        }
    }

    private void LstItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        e.Handled = true;
    }

    private void LstItems_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var dep = (DependencyObject)e.OriginalSource;
        while (dep != null && !(dep is ListBoxItem))
        {
            dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
        }
        if (dep is ListBoxItem item && item.DataContext is SearchPickerItem pickerItem)
        {
            CommitSelection(pickerItem);
            e.Handled = true;
        }
    }

    private void CommitSelection(SearchPickerItem item)
    {
        SelectedId = item.Id;
        SelectedItem = item;
        UpdateTriggerText();
        BtnTrigger.IsChecked = false;
        RaiseEvent(new RoutedEventArgs(SelectionChangedEvent));
    }
}



