using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.UI;

internal enum NoteKind { Version, Heading, Bullet, Plain }

/// <summary>One line of an author's update notes with its place in them: the report draws headings, bullets and indents again.</summary>
internal sealed class NoteLine : INoteLine
{
    public NoteKind Kind;
    public int Level;               // a bullet under a bullet is 1, and so on
    public string Text = "";
    public int Lead;                // how many characters of Text its opening words take ("Fixed:", a bold start), 0 = none
    public bool MayBeText;          // a heading only by its bold type: with nothing under it, it is a sentence

    public NoteLine(NoteKind kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    /// <summary>Says something itself, unlike a heading or a version.</summary>
    public bool IsContent => Kind is NoteKind.Bullet or NoteKind.Plain;

    NoteLineKind INoteLine.Kind => (NoteLineKind)Kind;        // the same names in the same order (KeelPartsTests)
    int INoteLine.Level => Level;
    string INoteLine.Text => Text;

    public override string ToString() => Text;

    /// <summary>The text cut to about <paramref name="max"/> characters, at a word.</summary>
    public string Short(int max)
    {
        if (Text.Length <= max)
            return Text;
        int space = Text.LastIndexOf(' ', max - 1);
        return Text.Substring(0, space > max / 2 ? space : max - 1).TrimEnd(' ', ',', ';', ':', '-') + "…";
    }
}

/// <summary>
/// Reads notes as authors write them: Markdown in a CHANGELOG, and Markdown or BBCode pasted into Steam's change note box, which
/// shows both raw.
/// </summary>
internal static class NoteReader
{
    private const int MaxLead = 40, MaxLevel = 3, MaxBoldHeading = 60;

    private static readonly Regex Bullet = new(@"^(\[\*\]\s*|([-*+•]|\d+[.)])\s+)");

    public static List<NoteLine> Read(IEnumerable<string> raw)
    {
        var lines = new List<NoteLine>();
        var indents = new Stack<int>();
        foreach (string source in raw)
        {
            string line = source.Replace("\t", "    ").Replace('\u00A0', ' ').TrimEnd();
            string s = line.TrimStart();
            int indent = line.Length - s.Length;
            if (AddHeading(lines, s))
            {
                indents.Clear();
                continue;
            }
            bool bullet = Bullet.IsMatch(s);
            NoteLine last = lines.LastOrDefault();
            string plain = Clean(s);
            if (plain.Length == 0)
                continue;
            // A bullet's text that goes on in the next line of the file.
            if (!bullet && indent > 0 && last is { Kind: NoteKind.Bullet })
            {
                last.Text += " " + plain;
                continue;
            }
            while (indents.Count > 0 && (!bullet || indents.Peek() >= indent))
                indents.Pop();
            var note = new NoteLine(bullet ? NoteKind.Bullet : NoteKind.Plain, plain) { Level = Math.Min(indents.Count, MaxLevel) };
            if (bullet)
                indents.Push(indent);
            if (note.Level == 0)
                note.Lead = LeadOf(s, plain);
            lines.Add(note);
        }
        return WithoutEmptyHeadings(lines);
    }

    /// <summary>A line's text without BBCode, Markdown marks and bullet; empty for a line of only dashes, stars or equals signs.</summary>
    public static string Clean(string line)
    {
        string s = (line ?? "").Trim();
        s = Regex.Replace(s, @"\[url=[^\]]*\](.*?)\[/url\]", "$1", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\[/?(b|i|u|s|strike|h[1-6]|list|olist|quote|code|spoiler|noparse|url|img|table|tr|td|th|hr)(=[^\]]*)?\]", "", RegexOptions.IgnoreCase).Trim();
        s = Bullet.Replace(s, "");
        s = s.Replace("**", "").Replace("__", "").Replace("`", "");
        s = Regex.Replace(s, @"(?<![\w*])\*(\S[^*]*)\*(?![\w*])", "$1");
        s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1").Trim();
        return Regex.IsMatch(s, @"^[-=*_#~.:\s]*$") ? "" : s;
    }

    // "### Fixes", "### Fixes ###", "== Fixes ==", "[h2]Fixes[/h2]", a short line all in bold, or "Fixes:" on its own. Authors also go on in
    // the same line ("### Fixes ### fixed x"): that is the heading and a line under it.
    private static bool AddHeading(List<NoteLine> lines, string s)
    {
        // The closing marks are the opening ones and "#" stands alone, so "### Fixes for C# mods" stays whole.
        Match inline = Regex.Match(s, @"^(?:(?:#(?=\s)|#{2,6}(?!#))\s*(?<head>[^#].*?)\s+#{1,6}(?!#)|={2,}(?!=)\s*(?<head>[^=].*?)\s*={2,}(?!=))\s+(?<rest>.+)$");
        Match marked = Regex.Match(s, @"^(?:(?:#(?=\s)|#{2,6}(?!#))\s*(.*?)(?:\s+#{1,6})?|={2,}(?!=)\s*(.*?)\s*(?:={2,})?)$");
        Match tagged = Regex.Match(s, @"^\[h[1-6]\](.*)\[/h[1-6]\]$", RegexOptions.IgnoreCase);
        Match bold = Regex.Match(s, @"^(?:\*\*|__|\[b\])((?:(?!\*\*|__|\[/b\]).)+)(?:\*\*|__|\[/b\]):?$", RegexOptions.IgnoreCase);
        string text = inline.Success ? inline.Groups["head"].Value
            : marked.Success ? marked.Groups[1].Value + marked.Groups[2].Value
            : tagged.Success ? tagged.Groups[1].Value
            : bold.Success && bold.Groups[1].Length <= MaxBoldHeading ? bold.Groups[1].Value
            : s.EndsWith(":") && s.Length <= MaxLead && !Bullet.IsMatch(s) ? s
            : null;
        if (text == null)
            return false;
        text = Clean(text);
        bool sentence = bold.Success && !text.EndsWith(":");
        text = text.TrimEnd(':').Trim();
        if (text.Length > 0)
            lines.Add(new NoteLine(NoteKind.Heading, text) { MayBeText = sentence });
        string rest = inline.Success ? Clean(inline.Groups["rest"].Value) : "";
        if (rest.Length > 0)
            lines.Add(new NoteLine(NoteKind.Plain, rest));
        return true;
    }

    // The bold start of a line, else a few words before a colon.
    private static int LeadOf(string raw, string plain)
    {
        Match bold = Regex.Match(Bullet.Replace(raw, ""), @"^(?:\*\*|__|\[b\])(.+?)(?:\*\*|__|\[/b\])", RegexOptions.IgnoreCase);
        string lead = bold.Success ? Clean(bold.Groups[1].Value) : "";
        if (lead.Length > 0 && plain.StartsWith(lead, StringComparison.Ordinal))
            return lead.Length;
        int colon = plain.IndexOf(": ", StringComparison.Ordinal);
        return colon > 0 && colon <= MaxLead ? colon + 1 : 0;
    }

    // A bold line with nothing under it was no heading but a sentence ("[b]Restart the game after this update.[/b]"): it stays as text.
    private static List<NoteLine> WithoutEmptyHeadings(List<NoteLine> lines)
    {
        var kept = new List<NoteLine>();
        bool content = false;                   // the line below, looked at from the end
        foreach (NoteLine line in Enumerable.Reverse(lines))
        {
            NoteLine l = !line.IsContent && !content && line.MayBeText ? new NoteLine(NoteKind.Plain, line.Text) : line;
            if (l.IsContent || content)
                kept.Add(l);
            content = l.IsContent;
        }
        kept.Reverse();
        return kept;
    }
}
