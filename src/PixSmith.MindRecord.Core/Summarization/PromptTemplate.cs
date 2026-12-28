using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Summarization;

/// <summary>
/// A user-written prompt. The instructions go to the model as the system message and the
/// transcript as the user message. The instructions may use {{title}} and {{date}}.
/// </summary>
public sealed record PromptTemplate
{
    public const string TitlePlaceholder = "{{title}}";
    public const string DatePlaceholder = "{{date}}";

    private PromptTemplate(Guid id, string name, string instructions, bool includeTranscript)
    {
        Id = id;
        Name = name;
        Instructions = instructions;
        IncludeTranscript = includeTranscript;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Instructions { get; }

    /// <summary>Whether the note gets the full transcript below the model's answer.</summary>
    public bool IncludeTranscript { get; }

    public static Result<PromptTemplate> Create(Guid id, string? name, string? instructions, bool includeTranscript = true)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Permanent(ErrorCodes.InvalidPrompt, "Give the prompt a name.");
        }

        if (string.IsNullOrWhiteSpace(instructions))
        {
            return Error.Permanent(ErrorCodes.InvalidPrompt, "Write what the model should do with the transcript.");
        }

        return new PromptTemplate(id, name.Trim(), instructions.Trim(), includeTranscript);
    }

    public string Render(RecordingInfo recording, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(recording);

        return Instructions
            .Replace(TitlePlaceholder, NoteNaming.TitleFrom(recording.DisplayName), StringComparison.OrdinalIgnoreCase)
            .Replace(DatePlaceholder, recordedAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
    }
}
