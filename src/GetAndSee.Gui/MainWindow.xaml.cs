using System.ComponentModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Threading;

namespace GetAndSee.Gui;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;
    private bool closeApproved;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        DataContext = viewModel;
        SettingsStore settings = SettingsStore.Load();
        Width = Math.Max(MinWidth, settings.WindowWidth);
        Height = Math.Max(MinHeight, settings.WindowHeight);
        if (Enum.TryParse(settings.WindowState, out WindowState savedState) && savedState != WindowState.Minimized)
        {
            WindowState = savedState;
        }
        viewModel.EventLog.CollectionChanged += OnEventLogChanged;
        Closed += OnClosed;
        Loaded += (_, _) => viewModel.RefreshArchiveCommand.Execute(null);
    }

    private void OnEventLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems is null || e.NewItems.Count == 0)
        {
            return;
        }

        object newestEntry = e.NewItems[e.NewItems.Count - 1]!;
        EventLogListBox.Dispatcher.InvokeAsync(
            () => EventLogListBox.ScrollIntoView(newestEntry),
            DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        viewModel.EventLog.CollectionChanged -= OnEventLogChanged;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closeApproved)
        {
            viewModel.SaveWindow(RestoreBounds.Width > 0 ? RestoreBounds.Width : Width, RestoreBounds.Height > 0 ? RestoreBounds.Height : Height, WindowState);
            return;
        }

        e.Cancel = true;
        if (await viewModel.RequestCloseAsync())
        {
            closeApproved = true;
            Close();
        }
    }
}
