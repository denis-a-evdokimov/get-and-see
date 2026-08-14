using System.Text.Json;
using GetAndSee.Application;
using GetAndSee.FakeDevice;
using GetAndSee.Tests.TestSupport;
using Shouldly;
using Xunit;

namespace GetAndSee.Tests.Application;

public sealed class CopyRunServiceTests
{
    [Fact]
    public void Transfer_event_json_round_trips_its_type_discriminator()
    {
        TransferEvent original = new PhaseTransferEvent(DateTimeOffset.UtcNow, "scan", "Scanning");
        string json = JsonSerializer.Serialize<TransferEvent>(original, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        TransferEvent? restored = JsonSerializer.Deserialize<TransferEvent>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        restored.ShouldBeOfType<PhaseTransferEvent>().Phase.ShouldBe("scan");
        json.ShouldContain("\"type\":\"phase\"");
    }

    [Fact]
    public async Task Fake_device_run_emits_ordered_events_and_completes_archive()
    {
        using TempDirectory destination = new();
        CollectingSink sink = new();
        CopyRunService service = new(
            _ => FakeDeviceSpecParser.Parse("small").Build(),
            requireDriverPreflight: false);

        CopyRunResult result = await service.RunAsync(
            new CopyRunOptions(destination.Path, VerifyHash: true), sink, TestContext.Current.CancellationToken);

        result.ExitCode.ShouldBe(0);
        result.Copied.ShouldBe(6);
        sink.Events.First().ShouldBeOfType<PhaseTransferEvent>();
        sink.Events.OfType<DeviceTransferEvent>().Count().ShouldBe(1);
        sink.Events.OfType<ScanTransferEvent>().Last().Complete.ShouldBeTrue();
        sink.Events.OfType<FileTransferEvent>().Count().ShouldBe(6);
        sink.Events.Last().ShouldBeOfType<CompletedTransferEvent>();
        File.Exists(Path.Combine(destination.Path, "get-and-see.db")).ShouldBeTrue();
    }

    [Fact]
    public async Task Dry_run_emits_plan_but_writes_no_archive()
    {
        using TempDirectory destination = new();
        CollectingSink sink = new();
        CopyRunService service = new(
            _ => FakeDeviceSpecParser.Parse("small").Build(),
            requireDriverPreflight: false);

        CopyRunResult result = await service.RunAsync(
            new CopyRunOptions(destination.Path, DryRun: true), sink, TestContext.Current.CancellationToken);

        result.ExitCode.ShouldBe(0);
        sink.Events.OfType<PlannedFileTransferEvent>().Count().ShouldBe(6);
        Directory.EnumerateFileSystemEntries(destination.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task Pre_cancelled_run_maps_to_exit_130_and_a_terminal_event()
    {
        using TempDirectory destination = new();
        CollectingSink sink = new();
        CopyRunService service = new(
            _ => FakeDeviceSpecParser.Parse("small").Build(),
            requireDriverPreflight: false);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        CopyRunResult result = await service.RunAsync(new CopyRunOptions(destination.Path), sink, cancellation.Token);

        result.ExitCode.ShouldBe(130);
        sink.Events.Last().ShouldBeOfType<CompletedTransferEvent>().Result.ExitCode.ShouldBe(130);
    }

    [Fact]
    public async Task Invalid_request_maps_to_exit_2_without_starting_a_device()
    {
        CollectingSink sink = new();
        CopyRunService service = new(_ => throw new InvalidOperationException("must not start"));

        CopyRunResult result = await service.RunAsync(
            new CopyRunOptions(" "), sink, TestContext.Current.CancellationToken);

        result.ExitCode.ShouldBe(2);
        sink.Events.Last().ShouldBeOfType<CompletedTransferEvent>().Result.ExitCode.ShouldBe(2);
    }

    private sealed class CollectingSink : ITransferEventSink
    {
        private readonly object gate = new();
        public List<TransferEvent> Events { get; } = [];
        public void Publish(TransferEvent transferEvent)
        {
            lock (gate) Events.Add(transferEvent);
        }
    }
}
