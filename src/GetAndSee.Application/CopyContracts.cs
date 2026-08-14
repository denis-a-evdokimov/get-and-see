using System.Text.Json.Serialization;
using GetAndSee.Core.Device;
using GetAndSee.Core.Organize;
using GetAndSee.Core.Progress;
using GetAndSee.Core.Transfer;

namespace GetAndSee.Application;

/// <summary>UI-neutral options for one complete camera-roll copy run.</summary>
public sealed record CopyRunOptions(
    string Destination,
    bool DryRun = false,
    int ReadTimeoutSeconds = 30,
    bool VerifyHash = false,
    OrganizeScheme RequestedScheme = OrganizeScheme.Month,
    bool SchemeIsExplicit = false);

/// <summary>Final outcome of a copy run.</summary>
public sealed record CopyRunResult(
    int ExitCode,
    int Enumerated,
    int Copied,
    int Skipped,
    int Failed,
    long BytesCopied,
    TimeSpan Elapsed,
    string Destination);

/// <summary>Receives structured, presentation-independent transfer events.</summary>
public interface ITransferEventSink
{
    /// <summary>Publishes one ordered event. Implementations must return quickly and be thread-safe.</summary>
    void Publish(TransferEvent transferEvent);
}

/// <summary>Base type for events emitted by <see cref="CopyRunService"/>.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PhaseTransferEvent), "phase")]
[JsonDerivedType(typeof(DeviceTransferEvent), "device")]
[JsonDerivedType(typeof(ScanTransferEvent), "scan")]
[JsonDerivedType(typeof(ProgressTransferEvent), "progress")]
[JsonDerivedType(typeof(FileTransferEvent), "file")]
[JsonDerivedType(typeof(PlannedFileTransferEvent), "planned-file")]
[JsonDerivedType(typeof(MessageTransferEvent), "message")]
[JsonDerivedType(typeof(CompletedTransferEvent), "completed")]
public abstract record TransferEvent(DateTimeOffset TimestampUtc);

/// <summary>A major run phase such as connecting, scanning, copying, or finalizing.</summary>
public sealed record PhaseTransferEvent(DateTimeOffset TimestampUtc, string Phase, string Message) : TransferEvent(TimestampUtc);

/// <summary>Information about the connected device.</summary>
public sealed record DeviceTransferEvent(DateTimeOffset TimestampUtc, DeviceInfo Device) : TransferEvent(TimestampUtc);

/// <summary>Current scan totals.</summary>
public sealed record ScanTransferEvent(DateTimeOffset TimestampUtc, int Files, long Bytes, bool Complete) : TransferEvent(TimestampUtc);

/// <summary>A throttled immutable transfer-progress snapshot.</summary>
public sealed record ProgressTransferEvent(DateTimeOffset TimestampUtc, ProgressSnapshot Snapshot) : TransferEvent(TimestampUtc);

/// <summary>The result of processing one source file.</summary>
public sealed record FileTransferEvent(DateTimeOffset TimestampUtc, CopyResult Result) : TransferEvent(TimestampUtc);

/// <summary>One destination path produced by a dry run.</summary>
public sealed record PlannedFileTransferEvent(DateTimeOffset TimestampUtc, string SourcePath, string DestinationPath) : TransferEvent(TimestampUtc);

/// <summary>A localized-at-the-edge informational, warning, or error message.</summary>
public sealed record MessageTransferEvent(DateTimeOffset TimestampUtc, string Level, string Message) : TransferEvent(TimestampUtc);

/// <summary>The final event for a normally settled worker run.</summary>
public sealed record CompletedTransferEvent(DateTimeOffset TimestampUtc, CopyRunResult Result) : TransferEvent(TimestampUtc);
