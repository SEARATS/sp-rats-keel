using System;
using System.IO;
using System.Linq;
using System.Reflection;
using SeaPowerKeel.Audio;
using SeaPowerKeel.Audio.Game;

// --audiocheck <Managed>: looks up every game part Keel Audio hooks or reads in one game build, the way Keel Audio does at
// start, without patching or running anything. Run it after each game update: a FAIL is a sound point or game event mods
// lose on that build until Game/ follows the game.
internal static class AudioCheck
{
    public static int Run(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("usage: --audiocheck <Managed of one game build>");
            return 2;
        }
        string managed = args[0];
        Program.ResolveFrom(managed);
        // In the game these are loaded long before Keel Audio looks; here the lookups by name need them loaded first.
        foreach (string dll in new[] { "UnityEngine.CoreModule.dll", "UnityEngine.AudioModule.dll", "Seapower-Scripts.dll" })
            Assembly.LoadFrom(Path.Combine(managed, dll));
        Console.WriteLine($"Keel Audio level {KeelAudio.Level} against {managed}");

        var catalogue = new Catalogue();
        catalogue.Resolve();
        int failed = 0;
        foreach (Hook h in catalogue.Hooks)
            failed += Line(h.Missing, h.Where);
        foreach (Watcher w in catalogue.Watchers)
            failed += Line(w.Missing(), w.GetType().Name);
        failed += Line(new StateWatcher().Missing(), "StateWatcher");
        failed += Line(PauseSound.Missing(), "PauseSound");
        foreach ((string type, string member) in WeaponHooks.Reads())
            failed += Line(GameTypes.Has(type, member) ? null : "no such field", $"{type}.{member}");

        int points = SoundPoints.All.Count(p => p.Available);
        int events = Enum.GetValues(typeof(GameEventKind)).Length, eventsMissing = KeelAudio.Events.Missing().Count();
        Console.WriteLine($"Sound points: {points} of {SoundPoints.All.Count}; game events: {events - eventsMissing} of {events}");
        foreach (SoundPoint p in SoundPoints.All.Where(p => !p.Available))
            Console.WriteLine($"  FAIL  point {p.Name}: {p.Unavailable}");
        foreach (string e in KeelAudio.Events.Missing())
            Console.WriteLine($"  FAIL  event {e}");
        return failed > 0 ? 1 : 0;
    }

    private static int Line(string missing, string what)
    {
        Console.WriteLine(missing == null ? $"  ok    {what}" : $"  FAIL  {what}: {missing}");
        return missing == null ? 0 : 1;
    }
}
