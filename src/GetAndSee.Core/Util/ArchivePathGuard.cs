namespace GetAndSee.Core.Util;

/// <summary>Resolves journal-provided relative paths without allowing them to escape an archive root.</summary>
public static class ArchivePathGuard
{
    /// <summary>Returns an absolute path beneath <paramref name="archiveRoot"/> or throws.</summary>
    public static string ResolveUnderRoot(string archiveRoot, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archiveRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        if (Path.IsPathRooted(relativePath))
        {
            throw new InvalidDataException("Archive path must be relative.");
        }

        string root = Path.GetFullPath(archiveRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string candidate = Path.GetFullPath(Path.Combine(root, relativePath));
        string prefix = root + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Archive path escapes the destination root: {relativePath}");
        }

        return candidate;
    }
}
