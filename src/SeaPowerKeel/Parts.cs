using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SeaPowerKeel.UI;

namespace SeaPowerKeel;

/// <summary>
/// Keel's parts: DLLs next to SeaPowerKeel.dll that plug into the loader: Keel Audio (docs/audio.md) starts before any mod, the
/// mod manager once the game's UI is up. One that is missing or fails leaves Keel and the other parts running, and the report says so. A part adds its own
/// section to the report and its own rows to Keel's Options tab.
/// </summary>
internal static class Parts
{
    internal static readonly List<Func<string>> ReportSections = new();
    internal static readonly List<Action<OptionsRows>> OptionsSections = new();

    /// <summary>
    /// Loads a part and calls its start method. Found by name: Keel holds no reference to its parts, so a part can be left out of a
    /// test copy. Returns null when it started, else why not (for the report's notes).
    /// </summary>
    internal static string Start(string file, string type, string method)
    {
        string path = Path.Combine(Path.GetDirectoryName(typeof(Keel).Assembly.Location) ?? "", file);
        if (!File.Exists(path))
            return $"{file} is not in Keel's folder: its part of Keel is off.";
        try
        {
            MethodInfo start = Assembly.LoadFrom(path).GetType(type, true)
                .GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(type, method);
            start.Invoke(null, null);
            return null;
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException { InnerException: not null } t ? t.InnerException : ex;
            return $"{file} did not start: {inner.GetType().Name}: {inner.Message}";
        }
    }

    internal static string ReportText()
    {
        var text = new System.Text.StringBuilder();
        foreach (Func<string> section in ReportSections)
        {
            try
            {
                text.Append(Environment.NewLine).Append(section().Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
            }
            catch (Exception ex)
            {
                text.Append(Environment.NewLine).Append("A part's report section failed: " + ex.Message);
            }
        }
        return text.ToString();
    }
}
