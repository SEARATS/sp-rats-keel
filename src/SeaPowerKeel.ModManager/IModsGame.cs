using System;
using System.Collections.Generic;
using Noesis;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.ModManager;

/// <summary>What the game's Mods menu can do itself: Keel's page only offers it, so dialogs, saving and downloads stay the game's.</summary>
internal enum GameAction { Back, Accept, Sync, CreateMod, ModdingTools }

/// <summary>What Keel's Mods menu needs from the running game. A second one with made-up mods draws the page without the game.</summary>
internal interface IModsGame
{
    /// <summary>The mods in the order of the game's list.</summary>
    List<ModEntry> Read();
    void SetOn(ModEntry mod, bool on);
    void SetOrder(IList<ModEntry> mods);

    List<string> Profiles { get; }
    string Profile { get; }
    void LoadProfile(string name);
    void SaveProfile(string name);
    void DeleteProfile(string name);
    /// <summary>Null when done, else why not.</summary>
    string RenameProfile(string old, string name);
    /// <summary>The mods saved in a profile, in its order; installed or not.</summary>
    List<(string Dir, bool On, ulong Id)> ProfileMods(string name);
    ProfileStart Start { get; }

    void Do(GameAction action);
    /// <summary>Is Steam there for the game's Sync?</summary>
    bool SyncReady { get; }
    /// <summary>Subscribes to a needed mod and downloads it (<see cref="Discovery.ItemGet"/> says how far it is); then it is on in the list.</summary>
    void Get(Issue issue);
    /// <summary>Opens a folder, a file or a web page.</summary>
    void Open(string target);
    /// <summary>Switches Keel's page off, here and from now on.</summary>
    void UseGameMenu();

    /// <summary>May Keel ask Steam about the mods?</summary>
    bool SteamInfo { get; }
    /// <summary>Gives the picture (a file or an address) to <paramref name="show"/> once it is there; never when it cannot be read.</summary>
    void Picture(string source, int width, int height, Action<ImageSource> show);
}
