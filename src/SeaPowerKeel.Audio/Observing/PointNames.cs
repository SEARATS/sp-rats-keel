using System;
using System.Text;

namespace SeaPowerKeel.Audio.Observing;

/// <summary>
/// Sound point names are dotted paths (<c>unit.vessel.engine</c>). A mod names one point, or a prefix that ends at a dot and so
/// covers every point below it (<c>unit</c>, <c>unit.vessel</c>), or <c>*</c> for all of them.
/// </summary>
internal static class PointNames
{
    public const string All = "*";

    /// <summary>True when a sound named <paramref name="name"/> falls under <paramref name="pattern"/>.</summary>
    public static bool Matches(string pattern, string name) =>
        pattern == All || name == pattern
        || (name.Length > pattern.Length && name[pattern.Length] == '.' && name.StartsWith(pattern, StringComparison.Ordinal));

    /// <summary>True when the two names share a branch: one lies under the other.</summary>
    public static bool Related(string a, string b) => Matches(a, b) || Matches(b, a);

    /// <summary>The pattern as Keel compares it (lower case, no spaces around), or null when it cannot name any point.</summary>
    public static string Normalize(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return null;
        string p = pattern.Trim().ToLowerInvariant();
        if (p == All)
            return p;
        foreach (string part in p.Split('.'))
            if (part.Length == 0)
                return null;
        return p;
    }

    /// <summary>
    /// A name segment from a key in the game's data (an effect class, a voice key): lower case, letters, digits and '-' only, so
    /// that a dot or a space in the game's text cannot split or break a name.
    /// </summary>
    public static string Segment(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "unknown";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Trim().ToLowerInvariant())
            sb.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        return sb.ToString();
    }
}
