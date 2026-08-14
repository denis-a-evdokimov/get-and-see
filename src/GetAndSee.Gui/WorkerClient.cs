using System.Diagnostics;
using System.Text.Json;
using GetAndSee.Application;

namespace GetAndSee.Gui;

internal sealed class WorkerClient : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim cancellationGate = new(1, 1);
    private Process? process;
    private bool disposed;

    public async Task<int> RunCopyAsync(CopyRunOptions options, Action<TransferEvent> onEvent, CancellationToken cancellationToken)
    {
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Application executable path is unavailable.");
        ProcessStartInfo start = new(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("--worker");
        process = Process.Start(start) ?? throw new InvalidOperationException("The transfer worker could not be started.");
        // Do not cancel stderr draining when the user presses Stop: doing so races the worker's clean
        // exit and used to surface TaskCanceledException on the WPF command dispatcher.
        Task<string> diagnosticTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        // Send a complete JSONL request in one flushed pipe write.
        string request = JsonSerializer.Serialize(new WorkerRequest(1, "copy", options), JsonOptions);
        string payload = string.Concat(request, "\n");
        await process.StandardInput.WriteAsync(payload.AsMemory(), cancellationToken).ConfigureAwait(false);
        await process.StandardInput.FlushAsync(CancellationToken.None).ConfigureAwait(false);

        using CancellationTokenRegistration registration = cancellationToken.Register(() => _ = CancelAsync());
        while (await process.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is string line)
        {
            try
            {
                TransferEvent? transferEvent = JsonSerializer.Deserialize<TransferEvent>(line, JsonOptions);
                if (transferEvent is not null)
                {
                    onEvent(transferEvent);
                }
            }
            catch (JsonException ex)
            {
                onEvent(new MessageTransferEvent(DateTimeOffset.UtcNow, "warning", $"Worker protocol: {ex.Message}"));
            }
        }

        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        string diagnostics = await diagnosticTask.ConfigureAwait(false);
        if (process.ExitCode != 0 && !string.IsNullOrWhiteSpace(diagnostics))
        {
            onEvent(new MessageTransferEvent(DateTimeOffset.UtcNow, "error", diagnostics.Trim()));
        }
        return process.ExitCode;
    }

    public async Task CancelAsync()
    {
        await cancellationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            Process? active = process;
            if (active is null || HasExited(active))
            {
                return;
            }

            try
            {
                await active.StandardInput.WriteLineAsync(
                    JsonSerializer.Serialize(new WorkerCommand("cancel"), JsonOptions)).ConfigureAwait(false);
                await active.StandardInput.FlushAsync().ConfigureAwait(false);
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
                await active.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException or ObjectDisposedException)
            {
                TryKill(active);
            }
        }
        finally
        {
            cancellationGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        await CancelAsync().ConfigureAwait(false);
        disposed = true;
        process?.Dispose();
        process = null;
        cancellationGate.Dispose();
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The process settled between the state check and Kill; cancellation is already complete.
        }
    }
}
