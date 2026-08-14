using System.Diagnostics;
using GetAndSee.Core.Device;
using GetAndSee.Core.Errors;
using GetAndSee.Core.Journal;
using GetAndSee.Core.Organize;
using GetAndSee.Core.Preflight;
using GetAndSee.Core.Progress;
using GetAndSee.Core.Summary;
using GetAndSee.Core.Transfer;
using GetAndSee.Core.Util;
using Microsoft.Data.Sqlite;

namespace GetAndSee.Application;

/// <summary>Runs the complete copy pipeline while emitting structured events for CLI or GUI adapters.</summary>
public sealed class CopyRunService
{
    private readonly Func<TimeSpan, IPhoneClient> clientFactory;
    private readonly Func<PreflightChecks> preflightFactory;
    private readonly IProcessTerminator processTerminator;
    private readonly bool requireDriverPreflight;

    /// <summary>Creates a production copy service.</summary>
    public CopyRunService(
        Func<TimeSpan, IPhoneClient>? clientFactory = null,
        Func<PreflightChecks>? preflightFactory = null,
        IProcessTerminator? processTerminator = null,
        bool requireDriverPreflight = true)
    {
        this.clientFactory = clientFactory ?? (timeout => new AfcIPhoneClient(timeout));
        this.preflightFactory = preflightFactory ?? (() => new PreflightChecks());
        this.processTerminator = processTerminator ?? new TerminateProcessTerminator();
        this.requireDriverPreflight = requireDriverPreflight;
    }

    /// <summary>Runs one copy or dry-run request and returns its stable CLI-compatible result.</summary>
    public async Task<CopyRunResult> RunAsync(
        CopyRunOptions options,
        ITransferEventSink sink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);

        if (string.IsNullOrWhiteSpace(options.Destination) || options.ReadTimeoutSeconds < 0)
        {
            return Complete(sink, new CopyRunResult(2, 0, 0, 0, 0, 0, TimeSpan.Zero, options.Destination),
                "Destination and read-timeout options are invalid.");
        }

        string destination;
        try
        {
            destination = Path.GetFullPath(options.Destination);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Complete(sink, new CopyRunResult(2, 0, 0, 0, 0, 0, TimeSpan.Zero, options.Destination), ex.Message);
        }

        try
        {
            return await ExecuteAsync(options with { Destination = destination }, sink, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Complete(sink, new CopyRunResult(130, 0, 0, 0, 0, 0, TimeSpan.Zero, destination),
                "Interrupted. Progress is saved — run again to resume.", "warning");
        }
        catch (Exception ex) when (ex is PreflightException or DeviceException or InvalidDataException or
            IOException or UnauthorizedAccessException or SqliteException)
        {
            return Complete(sink, new CopyRunResult(2, 0, 0, 0, 0, 0, TimeSpan.Zero, destination), ex.Message);
        }
    }

    private async Task<CopyRunResult> ExecuteAsync(CopyRunOptions options, ITransferEventSink sink, CancellationToken cancellationToken)
    {
        TimeSpan timeout = options.ReadTimeoutSeconds > 0
            ? TimeSpan.FromSeconds(options.ReadTimeoutSeconds)
            : TimeSpan.Zero;
        PreflightChecks preflight = preflightFactory();

        if (requireDriverPreflight)
        {
            Publish(sink, new PhaseTransferEvent(DateTimeOffset.UtcNow, "preflight", "Checking Apple device service."));
            await preflight.EnsureDriverServiceReachableAsync(cancellationToken).ConfigureAwait(false);
        }

        using IPhoneClient client = clientFactory(timeout);
        Publish(sink, new PhaseTransferEvent(DateTimeOffset.UtcNow, "connecting", "Connecting to iPhone."));
        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        DeviceInfo? device = client.Device;
        if (device is not null)
        {
            Publish(sink, new DeviceTransferEvent(DateTimeOffset.UtcNow, device));
        }

        Publish(sink, new PhaseTransferEvent(DateTimeOffset.UtcNow, "scanning", "Scanning /DCIM/."));
        List<RemoteFile> files = new();
        long totalBytes = 0;
        DcimEnumerator enumerator = new(client);
        await foreach (RemoteFile file in enumerator.EnumerateAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            files.Add(file);
            totalBytes += file.Size;
            if (files.Count % 25 == 0)
            {
                Publish(sink, new ScanTransferEvent(DateTimeOffset.UtcNow, files.Count, totalBytes, false));
            }
        }

        Publish(sink, new ScanTransferEvent(DateTimeOffset.UtcNow, files.Count, totalBytes, true));
        DateFolderOrganizer organizer = new();
        OrganizeScheme? recorded = TryReadRecordedScheme(options.Destination);
        SchemeResolution resolution = OrganizeSchemeResolver.Resolve(
            recorded, options.RequestedScheme, options.SchemeIsExplicit);
        if (resolution.Warning is not null)
        {
            Publish(sink, new MessageTransferEvent(DateTimeOffset.UtcNow, "warning", resolution.Warning));
        }

        if (options.DryRun)
        {
            foreach (RemoteFile file in files)
            {
                string relative = organizer.GetRelativeDestination(file, null, resolution.Effective);
                Publish(sink, new PlannedFileTransferEvent(
                    DateTimeOffset.UtcNow, file.Path, Path.Combine(options.Destination, relative)));
            }

            return Complete(sink, new CopyRunResult(0, files.Count, 0, 0, 0, 0, TimeSpan.Zero, options.Destination));
        }

        preflight.EnsureDestinationWritable(options.Destination);
        preflight.EnsureSufficientFreeSpace(options.Destination, CalculateRemainingBytes(options.Destination, files));

        using ArchiveOperationLock operationLock = ArchiveOperationLock.Acquire(options.Destination);
        using TransferJournal journal = TransferJournal.Open(options.Destination);
        DateTimeOffset runStartedAt = DateTimeOffset.UtcNow;
        if (device is not null)
        {
            journal.UpsertDevice(device.Udid, device.Name, device.ProductType, runStartedAt);
        }

        if (journal.GetReorganizeTarget() is OrganizeScheme reorganizeTarget &&
            reorganizeTarget != journal.GetOrganizeScheme())
        {
            string token = OrganizeSchemes.ToToken(reorganizeTarget);
            throw new PreflightException(
                $"This archive has an unfinished reorganize (→ '{token}'). Finish it before copying.");
        }

        if (resolution.ShouldRecord)
        {
            journal.SetOrganizeScheme(resolution.Effective);
        }

        foreach (RemoteFile file in files)
        {
            journal.EnsurePending(file);
        }

        if (preflight.GetHostPowerStatus() == HostPowerStatus.Battery)
        {
            Publish(sink, new MessageTransferEvent(DateTimeOffset.UtcNow, "warning",
                "Running on battery — connect AC power before a large transfer."));
        }

        TransferProgress progress = new(files.Count, totalBytes);
        using CancellationTokenSource progressStop = new();
        Task progressPump = PumpProgressAsync(progress, sink, progressStop.Token);
        DisconnectEscapeHatch escapeHatch = new(
            options.Destination,
            processTerminator,
            new SinkTextWriter(sink));
        using FileCopier copier = new(
            client, journal, organizer, new ExifMetadataExtractor(), options.Destination, resolution.Effective,
            readTimeout: timeout, onBytesStreamed: progress.RecordBytes, verifyHash: options.VerifyHash,
            onDisconnect: escapeHatch.Activate);
        copier.CleanStaging();

        int copied = 0;
        int skipped = 0;
        int failed = 0;
        long bytesCopied = 0;
        string? stallMessage = null;
        Stopwatch stopwatch = Stopwatch.StartNew();
        Publish(sink, new PhaseTransferEvent(DateTimeOffset.UtcNow, "copying", "Copying files."));
        try
        {
            foreach (RemoteFile file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress.StartFile(DateFolderOrganizer.ExtractFileName(file.Path), file.Size);
                CopyResult result = await copier.CopyAsync(file, cancellationToken).ConfigureAwait(false);
                if (result.Status == CopyStatus.Skipped)
                {
                    progress.RecordSkippedBytes(file.Size);
                }

                progress.CompleteFile(result.Status);
                Publish(sink, new FileTransferEvent(DateTimeOffset.UtcNow, result));
                switch (result.Status)
                {
                    case CopyStatus.Copied:
                        copied++;
                        bytesCopied += result.BytesCopied;
                        break;
                    case CopyStatus.Skipped:
                        skipped++;
                        break;
                    case CopyStatus.Failed:
                        failed++;
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is DeviceStallException or DeviceConnectionLostException)
        {
            stallMessage = ex.Message;
        }
        finally
        {
            progressStop.Cancel();
            try
            {
                await progressPump.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when the final progress frame is requested.
            }

            Publish(sink, new ProgressTransferEvent(DateTimeOffset.UtcNow, progress.Snapshot()));
        }

        stopwatch.Stop();
        if (stallMessage is not null)
        {
            Publish(sink, new MessageTransferEvent(DateTimeOffset.UtcNow, "error", stallMessage));
        }

        int exitCode = stallMessage is not null ? 3 : failed > 0 ? 1 : 0;
        journal.RecordRun(runStartedAt, DateTimeOffset.UtcNow, "copy", copied, skipped, failed, exitCode, device?.Udid);
        new SummaryWriter().Write(
            options.Destination, journal.ReadManifest(), journal.ReadDevices(), journal.ReadRunsSummary(), DateTimeOffset.UtcNow);

        return Complete(sink, new CopyRunResult(
            exitCode, files.Count, copied, skipped, failed, bytesCopied, stopwatch.Elapsed, options.Destination));
    }

    private static async Task PumpProgressAsync(TransferProgress progress, ITransferEventSink sink, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Publish(sink, new ProgressTransferEvent(DateTimeOffset.UtcNow, progress.Snapshot()));
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }
    }

    private static OrganizeScheme? TryReadRecordedScheme(string destination)
    {
        string databasePath = Path.Combine(destination, TransferJournal.DatabaseFileName);
        if (!File.Exists(LongPath.ToExtended(databasePath)))
        {
            return null;
        }

        using TransferJournal journal = TransferJournal.OpenReadOnly(destination);
        OrganizeScheme? recorded = journal.GetOrganizeScheme();
        if (recorded is not null)
        {
            return recorded;
        }

        JournalCounts counts = journal.CountByState();
        return counts.Pending + counts.InProgress + counts.Done + counts.Failed > 0
            ? OrganizeScheme.YearMonth
            : null;
    }

    private static long CalculateRemainingBytes(string destination, IReadOnlyList<RemoteFile> files)
    {
        string databasePath = Path.Combine(destination, TransferJournal.DatabaseFileName);
        if (!File.Exists(LongPath.ToExtended(databasePath)))
        {
            return files.Sum(static file => file.Size);
        }

        using TransferJournal journal = TransferJournal.OpenReadOnly(destination);
        IReadOnlySet<FileIdentity> done = journal.GetDoneIdentities();
        return files.Where(file => !done.Contains(new FileIdentity(file.Path, file.Size))).Sum(static file => file.Size);
    }

    private static CopyRunResult Complete(
        ITransferEventSink sink,
        CopyRunResult result,
        string? message = null,
        string level = "error")
    {
        if (message is not null)
        {
            Publish(sink, new MessageTransferEvent(DateTimeOffset.UtcNow, level, message));
        }

        Publish(sink, new CompletedTransferEvent(DateTimeOffset.UtcNow, result));
        return result;
    }

    private static void Publish(ITransferEventSink sink, TransferEvent transferEvent) => sink.Publish(transferEvent);

    private sealed class SinkTextWriter : TextWriter
    {
        private readonly ITransferEventSink sink;
        public SinkTextWriter(ITransferEventSink sink) => this.sink = sink;
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
        public override void WriteLine(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                sink.Publish(new MessageTransferEvent(DateTimeOffset.UtcNow, "error", value));
            }
        }
    }
}
