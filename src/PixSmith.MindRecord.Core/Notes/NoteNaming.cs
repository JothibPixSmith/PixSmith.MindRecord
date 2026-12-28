using System.Globalization;
using System.Text;

namespace PixSmith.MindRecord.Core.Notes;

public static class NoteNaming
{
    private const int MaxTitleLength = 100;
    private const string FallbackTitle = "Recording";

    // Not allowed in names on Android shared storage, Windows or FAT, or awkward in Obsidian
    // links ([, ], #, ^). Vaults often sync to other systems, so be strict everywhere.
    private static readonly char[] Forbidden = ['\\', '/', ':', '*', '?', '"', '<', '>', '|', '[', ']', '#', '^'];

    /// <summary>"Team sync 3.mp3" → "Team sync 3".</summary>
    public static string TitleFrom(string displayName)
    {
        // Not Path.GetFileNameWithoutExtension: a display name is a label, not a path, and that
        // would drop everything before a "/" or "\".
        var name = displayName ?? string.Empty;
        var dot = name.LastIndexOf('.');
        if (dot >= 0)
        {
            name = name[..dot];
        }

        return Clean(name);
    }

    /// <summary>"2026-12-28 0915 Team sync 3.md". The date uses the recording's own offset.</summary>
    public static string FileNameFor(string title, DateTimeOffset recordedAt)
    {
        var date = recordedAt.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        return $"{date} {Clean(title)}.md";
    }

    private static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsControl(ch) || Array.IndexOf(Forbidden, ch) >= 0)
            {
                builder.Append(' ');
            }
            else
            {
                builder.Append(ch);
            }
        }

        var cleaned = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > MaxTitleLength)
        {
            cleaned = cleaned[..MaxTitleLength];
            if (char.IsHighSurrogate(cleaned[^1]))
            {
                cleaned = cleaned[..^1];
            }
        }

        cleaned = cleaned.Trim().TrimStart('.').TrimEnd('.', ' ');
        return cleaned.Length == 0 ? FallbackTitle : cleaned;
    }
}
