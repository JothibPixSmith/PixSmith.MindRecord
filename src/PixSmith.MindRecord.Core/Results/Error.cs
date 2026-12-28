namespace PixSmith.MindRecord.Core.Results;

/// <summary>
/// An expected failure. <see cref="IsTransient"/> says whether trying again later might work
/// (network down, server busy) or not (bad API key, not an MP3).
/// </summary>
public sealed record Error(string Code, string Message, bool IsTransient = false)
{
    public static Error Permanent(string code, string message)
    {
        return new Error(code, message, IsTransient: false);
    }

    public static Error Transient(string code, string message)
    {
        return new Error(code, message, IsTransient: true);
    }
}
