using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SeaPowerKeel.UI;

/// <summary>One point of an update: a short title, and what the report shows under it once it is opened.</summary>
internal sealed class NotePoint
{
    private const int MaxTitle = 90, MinLeadTitle = 16;

    public readonly string Title;           // one line, for the closed point
    public readonly string OpenTitle;       // the same, or the whole sentence when Title had to be cut
    public readonly string Rest = "";       // what the author wrote behind the title in the same line
    public readonly List<NoteLine> Details = new();

    public bool HasMore => Title != OpenTitle || Rest.Length > 0 || Details.Count > 0;

    public NotePoint(NoteLine line)
    {
        string text = line.Text;
        int end = text.Length <= MaxTitle ? text.Length : line.Lead >= MinLeadTitle ? line.Lead : FirstSentence(text);
        if (end > 0 && end <= MaxTitle)
        {
            Title = OpenTitle = text.Substring(0, end).TrimEnd(':', '.', ' ');
            Rest = Capital(text.Substring(end).TrimStart(':', ',', ';', '.', '-', ' '));
            return;
        }
        Title = line.Short(MaxTitle);
        OpenTitle = text;
    }

    // The dots of a name such as "R.A.T.S. Rigging" end no sentence.
    private static int FirstSentence(string text)
    {
        Match end = Regex.Match(text, @"(?<=[a-z0-9)]{2})\.(?=\s+[A-Z])");
        return end.Success ? end.Index + 1 : 0;
    }

    // A file or member name keeps its spelling.
    public static string Capital(string s) =>
        s.Length == 0 || Regex.IsMatch(s, @"^\S*[._/\\]\S") ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
}

/// <summary>The points under one heading of an update.</summary>
internal sealed class NoteSection
{
    // Headings of notes that say nothing to a player.
    private static readonly Regex AuthorHeading = new(@"\b(mod authors?|modders?|developers?|devs?|under the hood|internals?|technical)\b", RegexOptions.IgnoreCase);

    // "Changed (internal): ..." among the points for players.
    private static readonly Regex InternalPoint = new(@"^\w+ \(internal\):?\s*", RegexOptions.IgnoreCase);

    public string Version = "";             // on the first section of an update, when there are several
    public string Heading = "";
    public bool ForAuthors;
    public readonly List<NotePoint> Points = new();

    public static List<NoteSection> Split(IEnumerable<NoteLine> lines)
    {
        var sections = new List<NoteSection>();
        var current = new NoteSection();
        var inside = new NoteSection { Heading = "Internal changes", ForAuthors = true };
        NotePoint last = null;
        foreach (NoteLine line in lines)
        {
            if (!line.IsContent)
                last = null;
            if (line.Kind == NoteKind.Version)
                current = new NoteSection { Version = line.Text };
            else if (line.Kind == NoteKind.Heading)
                current = new NoteSection { Version = current.Points.Count == 0 ? current.Version : "", Heading = line.Text, ForAuthors = AuthorHeading.IsMatch(line.Text) };
            else if (line.Level > 0 && last != null)
                last.Details.Add(line);
            else if (InternalPoint.Match(line.Text) is { Success: true } mark && mark.Length < line.Text.Length)
                inside.Points.Add(last = new NotePoint(new NoteLine(line.Kind, NotePoint.Capital(line.Text.Substring(mark.Length)))));
            else
                current.Points.Add(last = new NotePoint(line));
            if (current.Points.Count == 1 && !sections.Contains(current))
                sections.Add(current);
        }
        if (inside.Points.Count > 0)
            sections.Add(inside);
        // An update with nothing but such notes shows them: a folded list alone would look empty.
        if (sections.All(s => s.ForAuthors))
            sections.ForEach(s => s.ForAuthors = false);
        return sections;
    }
}
