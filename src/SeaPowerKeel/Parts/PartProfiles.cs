using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.Parts;

/// <summary>The mod profiles, for the parts.</summary>
internal sealed class PartProfiles : IModProfiles
{
    private readonly Func<IEnumerable<string>, ProfileStart> startChoice;

    public PartProfiles(Func<IEnumerable<string>, ProfileStart> startChoice) => this.startChoice = startChoice;

    public IReadOnlyList<IProfileMod> Mods(string profile) =>
        ModProfiles.Read(File.ReadAllLines(ModFolders.UserSettings)).Where(p => p.Name == profile).SelectMany(p => p.Mods)
            .Select(m => new ProfileMod { Folder = m.Dir, On = m.On, WorkshopId = m.Id }).ToList();

    public IStartChoice AtStart(IEnumerable<string> profiles) => startChoice(profiles);

    // The game cannot rename one: its section is written again under the new name, through the game's own handler as its Save and Delete do.
    public void Rename(string profile, string name)
    {
        object settings = ModListKeeper.OpenSettings();
        string from = ModProfiles.Prefix + profile, to = ModProfiles.Prefix + name;
        object Do(string method, Type[] types, params object[] args) => Reflected.Invoke(AccessTools.Method(settings.GetType(), method, types), settings, args);
        var lines = (Dictionary<string, string>)Do("GetSectionKeyValues", new[] { typeof(string) }, from);
        foreach (KeyValuePair<string, string> line in lines.ToList())
            Do("writeValue", new[] { typeof(string), typeof(string), typeof(string) }, to, line.Key, line.Value);
        Do("RemoveSection", new[] { typeof(string) }, from);
        Do("saveFile", new[] { typeof(bool) }, true);
        startChoice(Array.Empty<string>()).Renamed(profile, name);
    }

    private sealed class ProfileMod : IProfileMod
    {
        public string Folder { get; set; }
        public ulong WorkshopId { get; set; }
        public bool On { get; set; }
    }
}
