using System.Text.Json;
using GetAndSee.Application;

namespace GetAndSee.Gui;

internal static class WorkerHost
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<int> RunAsync()
    {
        string? firstLine = await Console.In.ReadLineAsync().ConfigureAwait(false);
        WorkerRequest? request;
        try
        {
            request = firstLine is null ? null : JsonSerializer.Deserialize<WorkerRequest>(firstLine, JsonOptions);
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"Invalid worker request: {ex.Message}");
            return 2;
        }

        if (request is null || request.ProtocolVersion != 1)
        {
            Console.Error.WriteLine("Unsupported or missing worker protocol version.");
            return 2;
        }

        JsonLineSink sink = new();
        if (request.Operation.Equals("ping", StringComparison.OrdinalIgnoreCase))
        {
            sink.Publish(new MessageTransferEvent(DateTimeOffset.UtcNow, "info", "pong"));
            return 0;
        }

        if (!request.Operation.Equals("copy", StringComparison.OrdinalIgnoreCase) || request.Copy is null)
        {
            Console.Error.WriteLine("Unknown worker operation or missing copy options.");
            return 2;
        }

        if (string.IsNullOrWhiteSpace(request.Copy.Destination) || request.Copy.ReadTimeoutSeconds < 0)
        {
            Console.Error.WriteLine("Worker copy request has invalid options.");
            return 2;
        }

        using CancellationTokenSource cancellation = new();
        // Console.In is a synchronized TextReader and its async methods may block synchronously before
        // returning a Task. Run the listener on the thread pool so waiting for a cancel command never
        // prevents the copy service from starting.
        _ = Task.Run(() => ListenForCancellationAsync(cancellation));
        CopyRunService service;
#if FAKE_DEVICE
        if (GetAndSee.FakeDevice.FakeDeviceGate.IsActive)
        {
            service = new CopyRunService(
                _ => GetAndSee.FakeDevice.FakeDeviceGate.TryCreate()
                    ?? throw new InvalidOperationException("Fake device configuration is missing."),
                requireDriverPreflight: false);
        }
        else
#endif
        {
            service = new CopyRunService();
        }
        CopyRunResult result = await service.RunAsync(request.Copy, sink, cancellation.Token).ConfigureAwait(false);
        return result.ExitCode;
    }

    private static async Task ListenForCancellationAsync(CancellationTokenSource cancellation)
    {
        try
        {
            while (await Console.In.ReadLineAsync().ConfigureAwait(false) is string line)
            {
                WorkerCommand? command = JsonSerializer.Deserialize<WorkerCommand>(line, JsonOptions);
                if (command?.Command.Equals("cancel", StringComparison.OrdinalIgnoreCase) == true)
                {
                    cancellation.Cancel();
                    return;
                }
            }
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"Invalid worker command: {ex.Message}");
        }
    }

    private sealed class JsonLineSink : ITransferEventSink
    {
        private readonly object gate = new();
        public void Publish(TransferEvent transferEvent)
        {
            string json = JsonSerializer.Serialize<TransferEvent>(transferEvent, JsonOptions);
            lock (gate)
            {
                Console.Out.WriteLine(json);
                Console.Out.Flush();
            }
        }
    }
}
