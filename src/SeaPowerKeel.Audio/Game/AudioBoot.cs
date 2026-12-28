using System.Linq;
using System.Text;
using SeaPowerKeel.Audio.Observing;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>Keel calls <see cref="Start"/> before any mod (Parts.Start): Keel Audio's object, its hooks, its report and options.</summary>
internal static class AudioBoot
{
    internal static void Start()
    {
        var catalogue = new Catalogue();
        catalogue.Resolve();
        var go = new GameObject("Keel Audio");
        Object.DontDestroyOnLoad(go);
        AudioHost host = go.AddComponent<AudioHost>();
        host.Begin(catalogue);

        KeelAudio.Sounds.Wanted = pattern =>
        {
            catalogue.Need(pattern);
            AudioHost.Registry.Recheck();    // loops tagged before are watched now
        };
        SoundRules.Changed = AudioHost.Registry.Recheck;
        SoundRules.Wire(catalogue.Need);
        AudioExtras.Start(KeelAudio.Buses.Config, catalogue);
        KeelAudio.Events.Handlers.Wanted = catalogue.Need;
        KeelAudio.Buses.Handlers.Wanted = _ => catalogue.Need(ScreenHooks.Buses);
        foreach (string pattern in KeelAudio.Sounds.Patterns.Concat(KeelAudio.Events.Handlers.Patterns).Concat(SoundRules.Patterns))
            catalogue.Need(pattern);
        if (KeelAudio.Buses.Handlers.Count > 0)
            catalogue.Need(ScreenHooks.Buses);

        Parts.ReportSections.Add(() => Report(host));
        Parts.OptionsSections.Add(Options);
        Keel.Log.LogInfo($"Audio: Keel Audio level {KeelAudio.Level} ready: {Available()} on this game build.");
    }

    private static string Available()
    {
        int points = SoundPoints.All.Count(p => p.Available), events = System.Enum.GetValues(typeof(GameEventKind)).Length;
        int missing = KeelAudio.Events.Missing().Count();
        return $"{points} of {SoundPoints.All.Count} sound points, {events - missing} of {events} game events";
    }

    private static string Report(AudioHost host)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Keel Audio level {KeelAudio.Level}: {Available()}");
        foreach (SoundPoint p in SoundPoints.All.Where(p => !p.Available))
            sb.AppendLine($"    point {p.Name}: {p.Unavailable}");
        foreach (string e in KeelAudio.Events.Missing())
            sb.AppendLine("    event " + e);
        string mixer = GameMixer.Missing();
        if (mixer != null)
            sb.AppendLine("    warning: " + mixer + " (game buses and volumes are not available)");
        if (host.StateMissing != null)
            sb.AppendLine("    warning: " + host.StateMissing + " (the game's state is not read)");
        Section(sb, "observes", KeelAudio.Sounds.Describe());
        Section(sb, "rules", SoundRules.Describe());
        Section(sb, "speech", KeelAudio.Speech.Describe());
        Section(sb, "extras", AudioExtras.Describe());
        Section(sb, "game events", KeelAudio.Events.Describe());
        Section(sb, "state", KeelAudio.State.Describe());
        Section(sb, "buses", KeelAudio.Buses.Describe());
        Section(sb, "game parts", host.Catalogue.Describe().Where(d => !d.StartsWith("missing")));
        Section(sb, "failed", host.Failures());
        sb.AppendLine($"    clips: {KeelAudio.Clips.Describe()}");
        sb.AppendLine($"    playing: {host.Player.Busy} of {host.Player.Made} sources" + (host.Player.Busy > 0 ? " (" + string.Join(", ", host.Player.Owners()) + ")" : ""));
        sb.Append($"    watched game sources: {AudioHost.Registry.Count}");
        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string name, System.Collections.Generic.IEnumerable<string> lines)
    {
        foreach (string line in lines)
            sb.AppendLine($"    {name}: {line}");
    }

    // One slider per bus a mod added (the game's own sliders stay on the game's audio tab), then Keel's sound extras.
    private static void Options(OptionsRows rows)
    {
        if (KeelAudio.Buses.All.Any())
            rows.Header("Mod volumes");
        foreach (SoundBus bus in KeelAudio.Buses.All)
            rows.Slider(bus.Name, $"Volume of {bus.Name}, on top of the game's {bus.Parent} slider.", bus.Entry, 0f, 1f, 0.05f, v => $"{v * 100f:0} %");
        AudioExtras.Options(rows);
    }
}
