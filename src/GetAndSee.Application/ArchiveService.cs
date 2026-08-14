using GetAndSee.Core.Journal;
using GetAndSee.Core.Organize;
using GetAndSee.Core.Reorganize;
using GetAndSee.Core.Search;
using GetAndSee.Core.Util;

namespace GetAndSee.Application;

/// <summary>A read-only summary used by both graphical and command-line presentation layers.</summary>
public sealed record ArchiveSnapshot(
    string Root,
    OrganizeScheme? Scheme,
    long TotalFiles,
    long TotalBytes,
    long PhotoCount,
    long VideoCount,
    long OtherCount,
    DateTimeOffset? FirstCapture,
    DateTimeOffset? LastCapture,
    IReadOnlyList<DeviceRecord> Devices,
    RunsSummary Runs,
    IReadOnlyList<RunRecord> RecentRuns);

/// <summary>UI-independent archive inspection, search and reorganization operations.</summary>
public sealed class ArchiveService
{
    /// <summary>Reads aggregate archive information without modifying its journal.</summary>
    public ArchiveSnapshot Inspect(string root)
    {
        using TransferJournal journal = TransferJournal.OpenReadOnly(root);
        IReadOnlyList<ManifestSearchRow> rows = journal.ReadSearchRows();
        long photos = 0, videos = 0, other = 0;
        foreach (ManifestSearchRow row in rows)
        {
            switch (MediaTypeClassifier.Classify(row.RelativePath))
            {
                case MediaType.Photo: photos++; break;
                case MediaType.Video: videos++; break;
                default: other++; break;
            }
        }

        DateTimeOffset? first = rows.Where(static row => row.CapturedAt.HasValue)
            .Select(static row => row.CapturedAt).Min();
        DateTimeOffset? last = rows.Where(static row => row.CapturedAt.HasValue)
            .Select(static row => row.CapturedAt).Max();

        return new ArchiveSnapshot(
            Path.GetFullPath(root), journal.GetOrganizeScheme(), rows.Count,
            rows.Sum(static row => row.SizeBytes), photos, videos, other, first, last,
            journal.ReadDevices(), journal.ReadRunsSummary(), journal.ReadRecentRuns());
    }

    /// <summary>Searches completed archive entries using a read-only journal connection.</summary>
    public IReadOnlyList<MediaSearchHit> Search(string root, MediaSearchCriteria criteria)
    {
        using TransferJournal journal = TransferJournal.OpenReadOnly(root);
        IReadOnlyList<MediaSearchHit> hits = MediaSearch.Find(journal.ReadSearchRows(), criteria);
        // A compromised journal row must never become an Explorer target.
        return hits.Where(hit => IsSafe(root, hit.RelativePath)).ToArray();
    }

    /// <summary>Builds a deterministic, non-mutating reorganization preview.</summary>
    public ReorganizePlan PlanReorganize(string root, OrganizeScheme target)
    {
        using TransferJournal journal = TransferJournal.OpenReadOnly(root);
        return new Reorganizer(journal, new DateFolderOrganizer(), root).Plan(target);
    }

    /// <summary>Executes a locked, resumable archive reorganization.</summary>
    public ReorganizeReport Reorganize(string root, OrganizeScheme target, CancellationToken cancellationToken)
    {
        using ArchiveOperationLock operationLock = ArchiveOperationLock.Acquire(root);
        using TransferJournal journal = TransferJournal.Open(root);
        Reorganizer reorganizer = new(journal, new DateFolderOrganizer(), root);
        return reorganizer.Execute(reorganizer.Plan(target), cancellationToken);
    }

    /// <summary>Safely resolves a journal-relative media path below the archive root.</summary>
    public string ResolveMediaPath(string root, string relativePath) =>
        ArchivePathGuard.ResolveUnderRoot(root, relativePath);

    private static bool IsSafe(string root, string relativePath)
    {
        try
        {
            _ = ArchivePathGuard.ResolveUnderRoot(root, relativePath);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
