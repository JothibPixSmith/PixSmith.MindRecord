namespace PixSmith.MindRecord.Core.Processing;

public sealed record NewRecording(string Fingerprint, string SourceId, string DisplayName, long SizeBytes);
