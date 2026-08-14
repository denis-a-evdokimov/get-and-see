using GetAndSee.Core.Errors;
using GetAndSee.Core.Util;
using Shouldly;
using Xunit;

namespace GetAndSee.Tests.Util;

public sealed class ArchivePathGuardTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "get-and-see-path-" + Guid.NewGuid().ToString("N"));

    public ArchivePathGuardTests() => Directory.CreateDirectory(root);

    [Fact]
    public void Resolves_normal_relative_path_below_root() =>
        ArchivePathGuard.ResolveUnderRoot(root, "2026-08/photo.heic")
            .ShouldBe(Path.Combine(root, "2026-08", "photo.heic"));

    [Theory]
    [InlineData("../escape.jpg")]
    [InlineData("C:\\escape.jpg")]
    [InlineData("/escape.jpg")]
    public void Rejects_paths_that_can_escape_archive(string path) =>
        Should.Throw<InvalidDataException>(() => ArchivePathGuard.ResolveUnderRoot(root, path));

    [Fact]
    public void Rejects_second_writer_while_lock_is_held()
    {
        using ArchiveOperationLock first = ArchiveOperationLock.Acquire(root);
        Should.Throw<PreflightException>(() => ArchiveOperationLock.Acquire(root));
    }

    public void Dispose() => Directory.Delete(root, true);
}
