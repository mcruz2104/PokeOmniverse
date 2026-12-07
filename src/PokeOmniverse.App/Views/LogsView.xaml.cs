using System.Windows;
using System.Windows.Controls;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class LogsView : UserControl
{
    public LogsView()
    {
        InitializeComponent();
        Loaded += LogsView_Loaded;
    }

    private void LogsView_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshLogs();
    }

    public void RefreshLogs()
    {
        var logs = SystemLogger.Instance.GetRecentLogs();
        LogsListBox.ItemsSource = logs;
        if (logs.Count > 0)
        {
            LogsListBox.ScrollIntoView(logs[^1]);
        }
    }

    private void RefreshLogs_Click(object sender, RoutedEventArgs e)
    {
        RefreshLogs();
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        LogsListBox.ItemsSource = null;
    }
}
