using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Processing;

public enum ProcessingStage
{
    Checking,
    Transcribing,
    Summarizing,
    Writing,
}

/// <param name="Egress">Set while this stage is sending data off the phone, so the app can label it.</param>
public sealed record ProcessingProgress(ProcessingStage Stage, DataEgress? Egress);
