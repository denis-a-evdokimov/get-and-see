using GetAndSee.Application;

namespace GetAndSee.Gui;

public sealed record WorkerRequest(int ProtocolVersion, string Operation, CopyRunOptions? Copy = null);
public sealed record WorkerCommand(string Command);
