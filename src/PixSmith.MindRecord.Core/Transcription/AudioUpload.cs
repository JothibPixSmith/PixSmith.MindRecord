namespace PixSmith.MindRecord.Core.Transcription;

/// <summary>The audio to transcribe. The caller owns and disposes the stream.</summary>
public sealed record AudioUpload(Stream Content, long SizeBytes);
