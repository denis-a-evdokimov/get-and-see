using System.Diagnostics;
using System.Text.Json;
using GetAndSee.FakeDevice;
using GetAndSee.Tests.TestSupport;
using Shouldly;
using Xunit;

namespace GetAndSee.Tests.E2E;

public sealed class FakeGuiWorkerFixture : IAsyncLifetime
{
    private string? outputDirectory;

    public string ExePath { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        string repoRoot = LocateRepoRoot();
        string projectPath = Path.Combine(repoRoot, "src", "GetAndSee.Gui", "GetAndSee.Gui.csproj");
        outputDirectory = Path.Combine(Path.GetTempPath(), "gas-gui-worker-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDirectory);

        ProcessRunResult build = await ProcessRunner.RunAsync(
            "dotnet",
            ["build", projectPath, "-c", "Release", "-r", "win-x64", "-p:FakeDevice=true", "-o", outputDirectory, "-v", "minimal"],
            repoRoot,
            environment: null,
            TimeSpan.FromMinutes(5),
            TestContext.Current.CancellationToken).ConfigureAwait(false);

        if (build.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Building the fake GUI worker failed (exit {build.ExitCode}).\nstdout:\n{build.StandardOutput}\nstderr:\n{build.StandardError}");
        }

        ExePath = Path.Combine(outputDirectory, "get-and-see-gui.exe");
        File.Exists(ExePath).ShouldBeTrue($"Fake GUI worker not found at '{ExePath}'.");
    }

    public ValueTask DisposeAsync()
    {
        if (outputDirectory is not null)
        {
            try
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup of test build artifacts.
            }
        }

        return ValueTask.CompletedTask;
    }

    private static string LocateRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "get-and-see.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root.");
    }
}

[Trait("Category", "E2E")]
public sealed class GuiWorkerE2ETests : IClassFixture<FakeGuiWorkerFixture>
{
    private readonly FakeGuiWorkerFixture fixture;

    public GuiWorkerE2ETests(FakeGuiWorkerFixture fixture) => this.fixture = fixture;

    [Fact]
    public async Task Copy_emits_an_event_while_command_input_remains_open()
    {
        using TempDirectory destination = new();
        ProcessStartInfo startInfo = new(fixture.ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(fixture.ExePath)!,
        };
        startInfo.ArgumentList.Add("--worker");
        startInfo.Environment[FakeDeviceGate.EnvironmentVariable] = "small";

        using Process worker = new() { StartInfo = startInfo };
        try
        {
            worker.Start();
            string request = JsonSerializer.Serialize(new
            {
                protocolVersion = 1,
                operation = "copy",
                copy = new
                {
                    destination = destination.Path,
                    dryRun = false,
                    readTimeoutSeconds = 30,
                    verifyHash = false,
                    requestedScheme = 0,
                    schemeIsExplicit = false,
                },
            });
            await worker.StandardInput.WriteLineAsync(request);
            await worker.StandardInput.FlushAsync(TestContext.Current.CancellationToken);

            // Keep stdin open: the cancellation listener must not synchronously block the copy service.
            string? firstEvent = await worker.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken)
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            firstEvent.ShouldNotBeNullOrWhiteSpace();
            firstEvent.ShouldContain("\"type\":\"phase\"");

            await worker.StandardInput.WriteLineAsync("{\"command\":\"cancel\"}");
            worker.StandardInput.Close();
            worker.WaitForExit(15_000).ShouldBeTrue("The GUI worker did not stop after cancellation.");

            string errorText = worker.StandardError.ReadToEnd();
            worker.ExitCode.ShouldBeOneOf([0, 130], $"Unexpected worker exit. stderr:\n{errorText}");
        }
        finally
        {
            if (!worker.HasExited)
            {
                worker.Kill(entireProcessTree: true);
                worker.WaitForExit();
            }
        }
    }
}
