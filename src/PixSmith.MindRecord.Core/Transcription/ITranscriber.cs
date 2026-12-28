using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Transcription;

/// <summary>Turns audio into text: a Whisper-compatible API now, on-phone Whisper later.</summary>
public interface ITranscriber
{
    /// <summary>What this transcriber sends off the phone, or null if it runs on the device.</summary>
    DataEgress? Egress { get; }

    Task<Result<Transcript>> TranscribeAsync(AudioUpload audio, CancellationToken cancellationToken = default);
}
