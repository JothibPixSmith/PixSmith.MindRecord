namespace PixSmith.MindRecord.Core.Services;

/// <summary>
/// A user-supplied API key. It never prints itself, so it can't leak into a log, an exception
/// message or a record's ToString. The app loads it from SecureStorage; Core never stores it.
/// </summary>
public sealed class ApiKey
{
    private readonly string _value;

    private ApiKey(string value)
    {
        _value = value;
    }

    /// <summary>Returns null for a blank key: many home servers need no key at all.</summary>
    public static ApiKey? FromString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return new ApiKey(value.Trim());
    }

    internal string Reveal()
    {
        return _value;
    }

    public override string ToString()
    {
        return "***";
    }
}
