using System;
using System.IO;
using System.Linq;

namespace SeaPowerKeel.UI;

/// <summary>
/// The font of the windows Keel draws outside the game. Proton has no Segoe UI and puts Times New Roman in its place, so Keel takes the
/// first of its fonts whose file is there. Shared source: also compiled into KeelSetup and KeelWatcher.
/// </summary>
internal static class KeelFont
{
    private static readonly (string File, string Face)[] Faces = { ("segoeui.ttf", "Segoe UI"), ("tahoma.ttf", "Tahoma"), ("arial.ttf", "Arial") };

    public static readonly string Face = Pick(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts"));

    public static string Heading => Face == Faces[0].Face ? "Segoe UI Semibold" : Face;

    /// <summary>None of them there: the first, and Windows finds something for it.</summary>
    internal static string Pick(string fonts) => Faces.FirstOrDefault(f => File.Exists(Path.Combine(fonts, f.File))).Face ?? Faces[0].Face;
}
