using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

/// <summary>One update of a mod in its author's words: a title to click, and what is under it.</summary>
internal sealed class ChangeNote
{
    private const int MaxTitle = 110;

    public string Day = "";             // "22 Nov" or "22 Nov 2025", empty when the author gave none
    public string Version = "";
    public string Title = "";
    public IReadOnlyList<INoteLine> Lines = Array.Empty<INoteLine>();

    /// <summary>The updates of an item's Steam changelog page, newest first.</summary>
    public static List<ChangeNote> FromSteam(IEnumerable<IWorkshopUpdate> updates) =>
        updates.Select(e =>
        {
            var note = new ChangeNote { Day = DayText(e.Time.ToLocalTime()) };
            note.Fill(ModManagerPart.Host.ReadNotes(e.Text.Split('\n')));
            return note;
        }).ToList();

    /// <summary>The released sections of a CHANGELOG ("## 1.2.0 (2026-11-22)"); one named "Unreleased" is not in the player's copy.</summary>
    public static List<ChangeNote> FromChangelog(IEnumerable<string> text)
    {
        var notes = new List<ChangeNote>();
        var body = new List<string>();
        ChangeNote now = null;
        foreach (string line in text.Append("## "))
        {
            if (!line.StartsWith("## "))
            {
                body.Add(line);
                continue;
            }
            if (now != null)
            {
                now.Lines = ModManagerPart.Host.ReadNotes(body);
                notes.Add(now);
            }
            body.Clear();
            string heading = ModManagerPart.Host.CleanNote(line.Substring(3));
            Match version = Regex.Match(heading, @"\d+\.\d+(\.\d+)*"), day = Regex.Match(heading, @"\d{4}-\d{2}-\d{2}");
            now = heading.Length == 0 || heading.IndexOf("unreleased", StringComparison.OrdinalIgnoreCase) >= 0 ? null
                : new ChangeNote { Title = heading, Version = version.Value };
            if (now != null && DateTime.TryParseExact(day.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
            {
                now.Day = DayText(date);
                now.Title = version.Success ? version.Value : heading;
            }
        }
        return notes;
    }

    public static string DayText(DateTime day) =>
        day.ToString(day.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    // The first line is the title; one too long for that stays whole below it.
    private void Fill(IReadOnlyList<INoteLine> lines)
    {
        if (lines.Count == 0)
        {
            Title = "No notes";
            return;
        }
        Title = lines[0].Short(MaxTitle);
        Lines = lines[0].Text.Length > MaxTitle ? lines : lines.Skip(1).ToList();
    }
}
