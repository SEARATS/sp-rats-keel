using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.Parts;

/// <summary>
/// Keel's parts: DLLs with a manifest next to SeaPowerKeel.dll that plug into the loader through the contract (external/keel-contract).
/// Keel names none of them. One that is held or fails leaves Keel and the other parts running, and the report says why.
/// </summary>
internal static class KeelParts
{
    private static readonly List<Func<string>> reports = new();
    private static readonly List<(string heading, Action<IOptionsRows> rows)> options = new();
    private static readonly List<Action> updates = new();
    private static List<PartManifest> parts = new();

    /// <summary>What the Sort button of a load order warning opens, when a part offered it.</summary>
    internal static (Func<bool> ready, Action open)? Sort;

    /// <summary>The version of the contract Keel was built with. Its assembly version never changes.</summary>
    internal static readonly Version ContractVersion = Version.Parse(
        typeof(IKeelPart).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);

    /// <summary>Same failures and blocked dependencies as the report. A part waiting for the menu has no problem yet.</summary>
    internal static int PartsOff => parts.Count(p => p.Problem != null);

    /// <summary>Reads the manifests in Keel's folder. Nothing of a part runs yet.</summary>
    internal static void Find(string folder)
    {
        parts = PartOrder.Of(PartManifest.In(folder), ContractVersion);
        reports.Clear();
        options.Clear();
        updates.Clear();
        Sort = null;
    }

    /// <summary>Starts the parts of this moment, each after the ones it requires. Every one that does not start goes to <paramref name="warn"/>.</summary>
    /// <returns>Whether this phase had any parts to report, including failures.</returns>
    internal static bool Start(PartMoment moment, ConfigFile config, Action<string> warn, Func<IEnumerable<string>, ProfileStart> startChoice = null)
    {
        bool any = false;
        foreach (PartManifest part in parts.Where(p => p.Start == moment))
        {
            any = true;
            PartNeed failed = part.Requires.Find(n => !parts.Exists(p => p.Running && SameId(p.Id, n.Id)));
            if (failed != null)
                part.Problem ??= $"it needs {failed.Id}, which did not start";
            if (part.Problem == null)
                Start(part, config, startChoice);
            if (part.Problem != null)
                warn($"Keel's part {part.Id} is off: {part.Problem}.");
        }
        return any;
    }

    private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static void Start(PartManifest manifest, ConfigFile config, Func<IEnumerable<string>, ProfileStart> startChoice)
    {
        try
        {
            Type type = Assembly.LoadFrom(manifest.Dll).GetType(manifest.Type, true);
            if (Activator.CreateInstance(type, true) is not IKeelPart part)
                throw new InvalidCastException($"{manifest.Type} is no IKeelPart");
            if (!SameId(part.Id, manifest.Id) || part.Version != manifest.Version)
                throw new InvalidDataException($"the manifest says {manifest.Id} {manifest.Version}, the DLL {part.Id} {part.Version}");
            PartHost.Start(part, config, startChoice);
            manifest.Running = true;
        }
        catch (Exception ex)
        {
            Exception inner = Reflected.Unwrap(ex);
            manifest.Problem = $"{inner.GetType().Name}: {inner.Message}".TrimEnd('.');
        }
    }

    // A report may be requested every frame. Queuing registrations from its own callbacks would grow the list each time.
    private static bool readingReports, buildingOptions;

    internal static void AddReport(Func<string> section)
    {
        if (readingReports)
            throw new InvalidOperationException("Cannot add report sections while building the report.");
        reports.Add(section);
    }

    internal static void AddOptions(string heading, Action<IOptionsRows> rows)
    {
        if (buildingOptions)
            throw new InvalidOperationException("Cannot add Options callbacks while building the page.");
        options.Add((heading, rows));
    }

    internal static void AddUpdate(Action update) => updates.Add(update);

    /// <summary>Every frame.</summary>
    internal static void Update()
    {
        for (int i = updates.Count - 1; i >= 0; i--)
        {
            try
            {
                updates[i]();
            }
            catch (Exception ex)
            {
                Keel.Log.LogError($"A part of Keel failed and is not called every frame any more: {ex}");
                updates.RemoveAt(i);
            }
        }
    }

    /// <summary>The rows parts have for one of Keel's own headings, or with null the ones for the end of the tab.</summary>
    internal static void OptionRows(string heading, IOptionsRows rows)
    {
        if (buildingOptions)
            return;
        buildingOptions = true;
        try
        {
            foreach ((_, Action<IOptionsRows> add) in options.Where(o => o.heading == heading))
            {
                try
                {
                    add(rows);
                }
                catch (Exception ex)
                {
                    Keel.Log.LogWarning("Options page: a part's rows failed: " + ex.Message);
                }
            }
        }
        finally
        {
            buildingOptions = false;
        }
    }

    internal static string ReportText()
    {
        var text = new StringBuilder();
        if (parts.Count > 0)
            text.AppendLine().AppendLine("Keel's parts");
        foreach (PartManifest part in parts)
            text.AppendLine($"    {part.Id} {part.Version}: {part.Problem ?? (part.Running ? "on" : "starts at the main menu")}");
        if (readingReports)
            return text.ToString();
        readingReports = true;
        try
        {
            foreach (Func<string> section in reports)
                text.AppendLine().AppendLine(Read(section));
        }
        finally
        {
            readingReports = false;
        }
        return text.ToString();
    }

    private static string Read(Func<string> section)
    {
        try
        {
            string value = section() ?? throw new InvalidOperationException("the section returned null");
            return value.Trim().Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }
        catch (Exception ex)
        {
            return "A part's report section failed: " + ex.Message;
        }
    }
}
