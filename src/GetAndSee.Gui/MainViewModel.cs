using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GetAndSee.Application;
using GetAndSee.Core.Organize;
using GetAndSee.Core.Reorganize;
using GetAndSee.Core.Search;

namespace GetAndSee.Gui;

public sealed class MainViewModel : ObservableObject
{
    private readonly SettingsStore settings;
    private readonly ArchiveService archiveService = new();
    private WorkerClient? worker;
    private CancellationTokenSource? transferCancellation;
    private string destination;
    private OrganizeScheme selectedScheme = OrganizeScheme.Month;
    private bool verifyHash;
    private bool dryRun;
    private int readTimeoutSeconds;
    private bool isRunning;
    private bool hasExistingScheme;
    private string statusText;
    private double overallProgress;
    private double currentProgress;
    private string currentFile = "—";
    private string speedText = "—";
    private string countsText = "0 / 0 / 0";
    private ArchiveSnapshot? archive;
    private DateTime? searchFrom;
    private DateTime? searchTo;
    private string searchType = "Any";
    private string searchCamera = string.Empty;
    private string searchMinMb = string.Empty;
    private string searchMaxMb = string.Empty;
    private bool searchHasGps;
    private MediaSearchHit? selectedSearchHit;
    private OrganizeScheme targetScheme = OrganizeScheme.Month;
    private ReorganizePlan? reorganizePlan;
    private string reorganizeSummary = "—";
    private string selectedLanguage;

    public MainViewModel(SettingsStore settings)
    {
        this.settings = settings;
        destination = settings.LastDestination;
        readTimeoutSeconds = settings.ReadTimeoutSeconds;
        selectedLanguage = settings.Language;
        statusText = (string)System.Windows.Application.Current.FindResource("Ready");

        BrowseCommand = new RelayCommand(Browse, () => !IsRunning);
        StartCommand = new AsyncRelayCommand(StartAsync, () => !IsRunning && !string.IsNullOrWhiteSpace(Destination));
        StopCommand = new AsyncRelayCommand(StopAsync, () => IsRunning);
        RefreshArchiveCommand = new AsyncRelayCommand(RefreshArchiveAsync, () => !string.IsNullOrWhiteSpace(Destination));
        SearchCommand = new AsyncRelayCommand(SearchAsync, () => !string.IsNullOrWhiteSpace(Destination));
        OpenSearchFolderCommand = new RelayCommand(OpenSearchFolder, () => SelectedSearchHit is not null);
        PreviewReorganizeCommand = new AsyncRelayCommand(PreviewReorganizeAsync, () => !IsRunning);
        ApplyReorganizeCommand = new AsyncRelayCommand(ApplyReorganizeAsync, () => !IsRunning && ReorganizePlan is not null);
    }

    public IReadOnlyList<OrganizeScheme> Schemes { get; } = Enum.GetValues<OrganizeScheme>();
    public IReadOnlyList<string> SearchTypes { get; } = ["Any", "Photo", "Video", "Screenshot", "Other"];
    public IReadOnlyList<ChoiceOption> LanguageOptions { get; } = [new("tr", "Türkçe"), new("en", "English")];
    public ObservableCollection<string> EventLog { get; } = [];
    public ObservableCollection<MediaSearchHit> SearchResults { get; } = [];
    public ObservableCollection<PlannedMove> PlannedMoves { get; } = [];

    public string Destination { get => destination; set { if (SetProperty(ref destination, value)) { HasExistingScheme = false; RefreshCommands(); } } }
    public OrganizeScheme SelectedScheme { get => selectedScheme; set => SetProperty(ref selectedScheme, value); }
    public bool VerifyHash { get => verifyHash; set => SetProperty(ref verifyHash, value); }
    public bool DryRun { get => dryRun; set => SetProperty(ref dryRun, value); }
    public int ReadTimeoutSeconds { get => readTimeoutSeconds; set => SetProperty(ref readTimeoutSeconds, Math.Max(0, value)); }
    public bool IsRunning { get => isRunning; private set { if (SetProperty(ref isRunning, value)) { OnPropertyChanged(nameof(CanEditTransferOptions)); RefreshCommands(); } } }
    public bool HasExistingScheme { get => hasExistingScheme; private set { if (SetProperty(ref hasExistingScheme, value)) OnPropertyChanged(nameof(CanEditTransferOptions)); } }
    public bool CanEditTransferOptions => !IsRunning && !HasExistingScheme;
    public string StatusText { get => statusText; private set => SetProperty(ref statusText, value); }
    public double OverallProgress { get => overallProgress; private set => SetProperty(ref overallProgress, value); }
    public double CurrentProgress { get => currentProgress; private set => SetProperty(ref currentProgress, value); }
    public string CurrentFile { get => currentFile; private set => SetProperty(ref currentFile, value); }
    public string SpeedText { get => speedText; private set => SetProperty(ref speedText, value); }
    public string CountsText { get => countsText; private set => SetProperty(ref countsText, value); }
    public ArchiveSnapshot? Archive { get => archive; private set => SetProperty(ref archive, value); }
    public DateTime? SearchFrom { get => searchFrom; set => SetProperty(ref searchFrom, value); }
    public DateTime? SearchTo { get => searchTo; set => SetProperty(ref searchTo, value); }
    public string SearchType { get => searchType; set => SetProperty(ref searchType, value); }
    public string SearchCamera { get => searchCamera; set => SetProperty(ref searchCamera, value); }
    public string SearchMinMb { get => searchMinMb; set => SetProperty(ref searchMinMb, value); }
    public string SearchMaxMb { get => searchMaxMb; set => SetProperty(ref searchMaxMb, value); }
    public bool SearchHasGps { get => searchHasGps; set => SetProperty(ref searchHasGps, value); }
    public MediaSearchHit? SelectedSearchHit { get => selectedSearchHit; set { if (SetProperty(ref selectedSearchHit, value)) OpenSearchFolderCommand.NotifyCanExecuteChanged(); } }
    public OrganizeScheme TargetScheme { get => targetScheme; set { if (SetProperty(ref targetScheme, value)) ReorganizePlan = null; } }
    public ReorganizePlan? ReorganizePlan { get => reorganizePlan; private set { if (SetProperty(ref reorganizePlan, value)) ApplyReorganizeCommand.NotifyCanExecuteChanged(); } }
    public string ReorganizeSummary { get => reorganizeSummary; private set => SetProperty(ref reorganizeSummary, value); }
    public string SelectedLanguage { get => selectedLanguage; set { if (SetProperty(ref selectedLanguage, value)) { settings.Language = value; Localization.Apply(value); if (!IsRunning) StatusText = (string)System.Windows.Application.Current.FindResource("Ready"); SaveSettings(); } } }

    public RelayCommand BrowseCommand { get; }
    public AsyncRelayCommand StartCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand RefreshArchiveCommand { get; }
    public AsyncRelayCommand SearchCommand { get; }
    public RelayCommand OpenSearchFolderCommand { get; }
    public AsyncRelayCommand PreviewReorganizeCommand { get; }
    public AsyncRelayCommand ApplyReorganizeCommand { get; }

    private void Browse()
    {
        Microsoft.Win32.OpenFolderDialog dialog = new() { Title = (string)System.Windows.Application.Current.FindResource("Destination"), Multiselect = false };
        if (Directory.Exists(Destination)) dialog.InitialDirectory = Destination;
        if (dialog.ShowDialog() == true)
        {
            Destination = dialog.FolderName;
            _ = RefreshArchiveAsync();
        }
    }

    private async Task StartAsync()
    {
        IsRunning = true;
        EventLog.Clear();
        StatusText = (string)System.Windows.Application.Current.FindResource("StartingTransfer");
        CancellationTokenSource cancellation = new();
        WorkerClient activeWorker = new();
        transferCancellation = cancellation;
        worker = activeWorker;
        settings.LastDestination = Destination;
        settings.ReadTimeoutSeconds = ReadTimeoutSeconds;
        SaveSettings();
        try
        {
            CopyRunOptions options = new(Destination, DryRun, ReadTimeoutSeconds, VerifyHash, SelectedScheme, !HasExistingScheme);
            int exitCode = await activeWorker.RunCopyAsync(options, ReceiveEvent, cancellation.Token);
            StatusText = exitCode switch
            {
                0 => "Completed",
                3 => "Device disconnected; reconnect and resume.",
                130 => "Stopped; progress is saved.",
                _ => $"Worker exited with code {exitCode}.",
            };
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            EventLog.Add($"ERROR · {ex.Message}");
        }
        finally
        {
            await activeWorker.DisposeAsync();
            if (ReferenceEquals(worker, activeWorker)) worker = null;
            if (ReferenceEquals(transferCancellation, cancellation)) transferCancellation = null;
            cancellation.Dispose();
            IsRunning = false;
            await RefreshArchiveAsync();
        }
    }

    private async Task StopAsync()
    {
        WorkerClient? activeWorker = worker;
        if (activeWorker is not null)
        {
            await activeWorker.CancelAsync();
        }
        else
        {
            transferCancellation?.Cancel();
        }
    }

    private void ReceiveEvent(TransferEvent transferEvent) => System.Windows.Application.Current.Dispatcher.Invoke(() =>
    {
        switch (transferEvent)
        {
            case PhaseTransferEvent phase:
                StatusText = phase.Message;
                AddLog(phase.Phase.ToUpperInvariant(), phase.Message);
                break;
            case DeviceTransferEvent device:
                AddLog("DEVICE", $"{device.Device.Name ?? "iPhone"} · {device.Device.ProductType ?? "—"}");
                break;
            case ScanTransferEvent scan:
                AddLog("SCAN", $"{scan.Files:N0} files · {FormatBytes(scan.Bytes)}");
                break;
            case ProgressTransferEvent progress:
                ApplyProgress(progress.Snapshot);
                break;
            case FileTransferEvent file:
                AddLog(file.Result.Status.ToString().ToUpperInvariant(), file.Result.RelativeDestPath ?? file.Result.File.Path);
                break;
            case PlannedFileTransferEvent planned:
                AddLog("PLAN", planned.DestinationPath);
                break;
            case MessageTransferEvent message:
                AddLog(message.Level.ToUpperInvariant(), message.Message);
                break;
            case CompletedTransferEvent completed:
                CountsText = $"{completed.Result.Copied:N0} / {completed.Result.Skipped:N0} / {completed.Result.Failed:N0}";
                break;
        }
    });

    private void ApplyProgress(GetAndSee.Core.Progress.ProgressSnapshot snapshot)
    {
        OverallProgress = snapshot.ByteFraction * 100;
        CurrentProgress = snapshot.CurrentFileTotalBytes > 0
            ? Math.Clamp((double)snapshot.CurrentFileCopiedBytes / snapshot.CurrentFileTotalBytes * 100, 0, 100) : 0;
        CurrentFile = string.IsNullOrWhiteSpace(snapshot.CurrentFileName) ? "—" : snapshot.CurrentFileName;
        SpeedText = $"{FormatBytes((long)snapshot.CurrentBytesPerSecond)}/s · avg {FormatBytes((long)snapshot.AverageBytesPerSecond)}/s · ETA {FormatDuration(snapshot.Eta)}";
        CountsText = $"{snapshot.CopiedFiles:N0} / {snapshot.SkippedFiles:N0} / {snapshot.FailedFiles:N0}";
    }

    private async Task RefreshArchiveAsync()
    {
        if (!File.Exists(Path.Combine(Destination, "get-and-see.db")))
        {
            Archive = null;
            HasExistingScheme = false;
            return;
        }

        try
        {
            ArchiveSnapshot snapshot = await Task.Run(() => archiveService.Inspect(Destination));
            Archive = snapshot;
            if (snapshot.Scheme is OrganizeScheme scheme)
            {
                SelectedScheme = scheme;
                TargetScheme = scheme;
                HasExistingScheme = true;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = ex.Message;
        }
    }

    private async Task SearchAsync()
    {
        try
        {
            MediaType? type = SearchType == "Any" ? null : Enum.Parse<MediaType>(SearchType);
            MediaSearchCriteria criteria = new(
                SearchFrom is DateTime from ? new DateTimeOffset(from) : null,
                SearchTo is DateTime to ? new DateTimeOffset(to) : null,
                type, string.IsNullOrWhiteSpace(SearchCamera) ? null : SearchCamera,
                ParseMegabytes(SearchMinMb), ParseMegabytes(SearchMaxMb), SearchHasGps);
            IReadOnlyList<MediaSearchHit> results = await Task.Run(() => archiveService.Search(Destination, criteria));
            SearchResults.Clear();
            foreach (MediaSearchHit hit in results) SearchResults.Add(hit);
            StatusText = $"{results.Count:N0} result(s)";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = ex.Message;
        }
    }

    private void OpenSearchFolder()
    {
        if (SelectedSearchHit is null) return;
        try
        {
            string path = archiveService.ResolveMediaPath(Destination, SelectedSearchHit.RelativePath);
            ProcessStartInfo info = new("explorer.exe") { UseShellExecute = false };
            info.ArgumentList.Add("/select,");
            info.ArgumentList.Add(path);
            Process.Start(info);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            StatusText = ex.Message;
        }
    }

    private async Task PreviewReorganizeAsync()
    {
        try
        {
            ReorganizePlan plan = await Task.Run(() => archiveService.PlanReorganize(Destination, TargetScheme));
            ReorganizePlan = plan;
            PlannedMoves.Clear();
            foreach (PlannedMove move in plan.Moves) PlannedMoves.Add(move);
            ReorganizeSummary = $"{plan.Moves.Count:N0} move(s) · {plan.CollisionsResuffixed:N0} collision(s) · {plan.AlreadyPlaced:N0} already placed";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = ex.Message;
        }
    }

    private async Task ApplyReorganizeAsync()
    {
        if (ReorganizePlan is null) return;
        string prompt = $"Move {ReorganizePlan.Moves.Count:N0} file(s) to the {TargetScheme} layout? This operation is resumable.";
        if (MessageBox.Show(prompt, "get-and-see", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        IsRunning = true;
        transferCancellation = new CancellationTokenSource();
        try
        {
            ReorganizeReport report = await Task.Run(() => archiveService.Reorganize(Destination, TargetScheme, transferCancellation.Token));
            ReorganizeSummary = $"{report.Moved:N0} moved · {report.Failed:N0} failed";
            ReorganizePlan = null;
            await RefreshArchiveAsync();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Stopped; reorganization can be resumed.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or GetAndSee.Core.Errors.PreflightException)
        {
            StatusText = ex.Message;
        }
        finally
        {
            transferCancellation.Dispose();
            transferCancellation = null;
            IsRunning = false;
        }
    }

    public async Task<bool> RequestCloseAsync()
    {
        if (!IsRunning) return true;
        MessageBoxResult answer = MessageBox.Show("Stop the active operation and exit?", "get-and-see", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.OK) return false;
        await StopAsync();
        return true;
    }

    public void SaveWindow(double width, double height, WindowState state)
    {
        settings.WindowWidth = width;
        settings.WindowHeight = height;
        settings.WindowState = state.ToString();
        SaveSettings();
    }

    private void AddLog(string level, string message)
    {
        EventLog.Add($"{DateTime.Now:HH:mm:ss} · {level} · {message}");
        while (EventLog.Count > 2_000) EventLog.RemoveAt(0);
    }

    private void RefreshCommands()
    {
        BrowseCommand.NotifyCanExecuteChanged(); StartCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
        RefreshArchiveCommand.NotifyCanExecuteChanged(); SearchCommand.NotifyCanExecuteChanged();
        PreviewReorganizeCommand.NotifyCanExecuteChanged(); ApplyReorganizeCommand.NotifyCanExecuteChanged();
    }

    private void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText = ex.Message; }
    }

    private static long? ParseMegabytes(string value) => string.IsNullOrWhiteSpace(value) ? null : checked((long)(double.Parse(value, CultureInfo.CurrentCulture) * 1024 * 1024));
    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 40 => $"{bytes / (double)(1L << 40):0.0} TB",
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.0} KB",
        _ => $"{bytes} B",
    };
    private static string FormatDuration(TimeSpan? duration) => duration is null ? "—" : duration.Value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
}

public sealed record ChoiceOption(string Value, string Display);
