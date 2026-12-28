using System.Globalization;
using System.Text;

namespace PixSmith.MindRecord.Core.Notes;

/// <summary>Builds the Markdown note: YAML front matter (read by Obsidian), the answer, then optionally the transcript.</summary>
public static class MarkdownNote
{
    public const string Tag = "mindrecord";

    public static NoteFile Create(NoteContent content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var markdown = new StringBuilder();
        markdown.Append("---\n");
        markdown.Append("title: ").Append(YamlString(content.Title)).Append('\n');
        markdown.Append("recorded: ").Append(IsoDate(content.RecordedAt)).Append('\n');
        markdown.Append("processed: ").Append(IsoDate(content.ProcessedAt)).Append('\n');
        markdown.Append("source: ").Append(YamlString(content.SourceFileName)).Append('\n');
        markdown.Append("prompt: ").Append(YamlString(content.PromptName)).Append('\n');
        markdown.Append("tags: [").Append(Tag).Append("]\n");
        markdown.Append("---\n\n");
        markdown.Append(Normalise(content.Summary)).Append('\n');

        if (content.Transcript is not null)
        {
            markdown.Append("\n## Transcript\n\n");
            markdown.Append(Normalise(content.Transcript)).Append('\n');
        }

        return new NoteFile(NoteNaming.FileNameFor(content.Title, content.RecordedAt), markdown.ToString());
    }

    private static string IsoDate(DateTimeOffset value)
    {
        return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    /// <summary>A double-quoted YAML scalar on one line, so no title can break the front matter.</summary>
    private static string YamlString(string value)
    {
        var builder = new StringBuilder("\"");
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                case '\r':
                case '\t':
                    builder.Append(' ');
                    break;
                default:
                    if (!char.IsControl(ch))
                    {
                        builder.Append(ch);
                    }

                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    private static string Normalise(string text)
    {
        return text.ReplaceLineEndings("\n").Trim();
    }
}
