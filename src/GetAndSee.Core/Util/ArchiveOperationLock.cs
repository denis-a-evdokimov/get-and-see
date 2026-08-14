using GetAndSee.Core.Errors;

namespace GetAndSee.Core.Util;

/// <summary>Prevents two processes from mutating the same archive concurrently.</summary>
public sealed class ArchiveOperationLock : IDisposable
{
    private const string LockFileName = ".get-and-see.lock";
    private readonly FileStream stream;

    private ArchiveOperationLock(FileStream stream) => this.stream = stream;

    /// <summary>Acquires the archive's exclusive writer lock until the returned instance is disposed.</summary>
    public static ArchiveOperationLock Acquire(string archiveRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archiveRoot);
        string root = Path.GetFullPath(archiveRoot);
        string lockPath = LongPath.ToExtended(Path.Combine(root, LockFileName));
        try
        {
            Directory.CreateDirectory(LongPath.ToExtended(root));
            FileStream stream = new(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            stream.SetLength(0);
            using StreamWriter writer = new(stream, System.Text.Encoding.UTF8, bufferSize: 256, leaveOpen: true);
            writer.Write($"pid={Environment.ProcessId}; started={DateTimeOffset.UtcNow:O}");
            writer.Flush();
            stream.Flush(flushToDisk: true);
            return new ArchiveOperationLock(stream);
        }
        catch (IOException ex)
        {
            throw new PreflightException(
                $"Another get-and-see operation is already writing to \"{archiveRoot}\" ({ex.Message}).");
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PreflightException($"Could not lock destination \"{archiveRoot}\": {ex.Message}");
        }
    }

    /// <inheritdoc />
    public void Dispose() => stream.Dispose();
}
