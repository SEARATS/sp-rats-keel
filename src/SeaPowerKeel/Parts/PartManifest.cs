using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SeaPowerKeel.Parts;

/// <summary>When Keel starts a part. Later ones may use earlier ones, never the other way round.</summary>
internal enum PartMoment
{
    BeforeMods,     // in Keel's first step: mods use such a part from their first line
    MainMenu,       // once the game's UI is up: touching it earlier kills the game in native code
}

/// <summary>Another part a part uses, by its public classes.</summary>
internal sealed class PartNeed
{
    public string Id;
    public Version Min;         // null = any
}

/// <summary>
/// The manifest next to a part's DLL (<c>MyPart.part.ini</c> for <c>MyPart.dll</c>), written by the contract's KeelPart.targets when the
/// part is built. Reading it runs nothing of the part.
/// </summary>
internal sealed class PartManifest
{
    public const string Ending = ".part.ini";

    public string Dll = "", Id = "", Type = "";
    public Version Version, Contract;
    public PartMoment Start;
    public readonly List<PartNeed> Requires = new();

    /// <summary>Why the part is held or did not start, or null.</summary>
    public string Problem;
    public bool Running;

    /// <summary>Every manifest in Keel's folder, by file name so the order is the same in every start.</summary>
    public static List<PartManifest> In(string folder) =>
        Directory.GetFiles(folder, "*" + Ending).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(Read).ToList();

    private static PartManifest Read(string file)
    {
        string dll = file.Substring(0, file.Length - Ending.Length) + ".dll";
        try
        {
            PartManifest part = Parse(File.ReadAllLines(file), dll);
            if (!File.Exists(dll))
                part.Problem ??= $"{Path.GetFileName(dll)} is not in Keel's folder";
            return part;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PartManifest { Dll = dll, Id = Path.GetFileNameWithoutExtension(dll), Problem = $"its manifest cannot be read: {ex.Message}" };
        }
    }

    internal static PartManifest Parse(IEnumerable<string> lines, string dll)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            int eq = line.IndexOf('=');
            if (eq > 0 && !line.TrimStart().StartsWith(";"))
                values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
        }
        string Of(string key) => values.TryGetValue(key, out string value) ? value : "";
        var part = new PartManifest { Dll = dll, Id = Of("Id"), Type = Of("Type") };
        if (part.Id.Length == 0)
        {
            part.Id = Path.GetFileNameWithoutExtension(dll);
            part.Problem = "its manifest names no Id";
        }
        if (part.Type.Length == 0)
            part.Problem ??= "its manifest names no Type";
        if (!Version.TryParse(Of("Version"), out part.Version))
            part.Problem ??= "its manifest names no Version";
        if (!Version.TryParse(Of("Contract"), out part.Contract))
            part.Problem ??= "its manifest names no Contract";
        part.ReadStart(Of("Start"));
        foreach (string need in Of("Requires").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            part.AddNeed(need.Trim());
        return part;
    }

    private void ReadStart(string text)
    {
        if (text == "main-menu")
            Start = PartMoment.MainMenu;
        else if (text.Length > 0 && text != "before-mods")
            Problem ??= $"its manifest has an unknown Start: {text}";
    }

    // "keel-audio" or "keel-audio >= 1.2".
    private void AddNeed(string text)
    {
        string[] sides = text.Split(new[] { ">=" }, StringSplitOptions.None);
        Version min = null;
        if (sides.Length > 2 || sides[0].Trim().Length == 0 || sides.Length == 2 && !Version.TryParse(sides[1].Trim(), out min))
            Problem ??= $"its manifest has a Requires that cannot be read: {text}";
        else
            Requires.Add(new PartNeed { Id = sides[0].Trim(), Min = min });
    }
}
