using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using UnityEngine;
using ImageSource = Noesis.ImageSource;

namespace SeaPowerKeel.ModManager;

/// <summary>
/// The game's Mods menu behind Keel's page: its list, profiles and commands, found by name. Changes go into the game's own list, so
/// the game's page, its Accept and Keel's Restart work on the same one.
/// </summary>
internal sealed class GameMods : IModsGame, IDisposable
{
    private static readonly Dictionary<string, List<RequiredItem>> required = new();

    private readonly object view, menu;
    private readonly IList list;
    private readonly IDictionary children;          // the Workshop's required items per mod, filled by the game some time after the menu opened
    private readonly Action switchOff;
    private readonly ConfigEntry<bool> steamInfo;
    private readonly GamePictures pictures = new();
    private int childrenSeen;

    public ProfileStart Start { get; }
    public bool SteamInfo => steamInfo.Value;

    /// <summary>The game's list changed: by a click here, a profile, or the game's Sync.</summary>
    public bool Changed;

    /// <summary>Throws when this game build's menu is not the one Keel knows.</summary>
    public GameMods(object view, object menu, ConfigEntry<bool> steamInfo, ProfileStart start, Action switchOff)
    {
        this.view = view;
        this.menu = menu;
        this.steamInfo = steamInfo;
        this.switchOff = switchOff;
        Start = start;
        list = Get(menu, "Directories") as IList ?? throw new MissingMemberException("the game's mod list");
        children = Traverse.Create(menu).Field("_dependencyCache").GetValue() as IDictionary;
        foreach (string command in new[] { "WriteLoadOrderCommand", "SyncDependenciesCommand", "CreateModCommand", "LoadProfileCommand" })
            if (Get(menu, command) is not ICommand)
                throw new MissingMemberException(command);
        if (list is INotifyCollectionChanged news)
            news.CollectionChanged += ListChanged;
    }

    public void Dispose()
    {
        if (list is INotifyCollectionChanged news)
            news.CollectionChanged -= ListChanged;
        pictures.Dispose();
    }

    private void ListChanged(object sender, NotifyCollectionChangedEventArgs e) => Changed = true;

    /// <summary>The game's question to Steam about required items came back.</summary>
    public bool RequiredItemsArrived()
    {
        int now = children?.Count ?? 0;
        bool more = now != childrenSeen;
        childrenSeen = now;
        return more;
    }

    public List<ModEntry> Read() => list.Cast<object>().Where(IsMod).Select(Entry).ToList();

    private static bool IsMod(object item) => Get(item, "IsSettingsMod") is true && Get(item, "IsEnabled") is true;

    private ModEntry Entry(object item)
    {
        string folder = ((DirectoryInfo)Get(item, "DirectoryInfo")).FullName;
        var mod = new ModEntry
        {
            Item = item,
            Folder = folder,
            SteamId = IdOf(Traverse.Create(item).Field("steamId").GetValue()),
            Name = Get(item, "Name") as string ?? Path.GetFileName(folder),
            Description = Get(item, "Description") as string ?? "",
            On = Get(item, "IsChecked") is true,
            OtherGameVersion = Get(item, "HasCompatibilityInfo") is true && AccessTools.Method(item.GetType(), "MatchesVersion")?.Invoke(item, null) is false,
        };
        AddCode(mod);
        AddNeeds(mod, Traverse.Create(item).Field("steamId").GetValue());
        AddOrder(mod);
        return mod;
    }

    private static void AddCode(ModEntry mod)
    {
        if (ModFolders.SamePath(mod.Folder, Path.GetDirectoryName(typeof(Keel).Assembly.Location)))
            mod.Code.Add(new ModCode { Id = Keel.Guid, Name = Keel.Name, Version = Keel.Version, File = KeelNames.LoaderFile, State = PluginState.Running, ConfigFile = ConfigOf(Keel.Guid) });
        foreach (PluginEntry p in Keel.Plugins.Where(p => p.Folder != null && ModFolders.SamePath(p.Folder.Path, mod.Folder)))
            mod.Code.Add(new ModCode
            {
                Id = p.Guid, Name = p.Display, Version = p.Version.ToString(), File = Path.GetFileName(p.Dll), State = p.State,
                Reason = p.Reason.Length > 0 ? p.Reason : p.FirstStartupError ?? p.FirstLaterError ?? "", ConfigFile = ConfigOf(p.Guid),
            });
    }

    private static string ConfigOf(string id)
    {
        string file = Path.Combine(Paths.ConfigPath, id + ".cfg");
        return File.Exists(file) ? file : "";
    }

    // From the Workshop page's required items, the mod's own _info.ini and its code: a local copy or an offline start knows only the last two.
    private void AddNeeds(ModEntry mod, object steamId)
    {
        if (!required.TryGetValue(mod.Folder, out List<RequiredItem> named))
            required[mod.Folder] = named = RequiredItems.OfFolder(mod.Folder);
        foreach (RequiredItem item in named)
            Add(mod, new Need { WorkshopId = item.WorkshopId, PluginId = item.PluginId, Name = item.Name });
        if (mod.SteamId != 0 && children != null && children.Contains(steamId) && children[steamId] is IEnumerable ids)
            foreach (object id in ids)
                Add(mod, new Need { WorkshopId = IdOf(id) });
        IEnumerable<Dependency> hard = Keel.Plugins.Where(p => mod.Code.Exists(c => c.Id == p.Guid)).SelectMany(p => p.Dependencies).Where(d => d.Hard);
        foreach (Dependency d in hard)
        {
            if (Keel.Plugins.FirstOrDefault(p => p.Guid == d.Guid && p.Folder != null) is { } other && !ModFolders.SamePath(other.Folder.Path, mod.Folder))
                Add(mod, new Need { WorkshopId = other.Folder.SteamId, PluginId = d.Guid, Name = other.Display });
            if (mod.Needs.Find(n => n.PluginId == d.Guid) is { } need && d.Min != null && (need.Min == null || need.Min < d.Min))
                (need.Min, need.Range) = (d.Min, d.Range.Trim());
        }
    }

    // The same rules as Keel's load order warning (Planner.Prerequisites): both speak of the same list.
    private static void AddOrder(ModEntry mod)
    {
        foreach (PluginEntry p in Keel.Plugins.Where(p => mod.Code.Exists(c => c.Id == p.Guid)))
        {
            foreach (Dependency d in p.Dependencies)
                mod.LoadsAfter.Add(Keel.Plugins.FirstOrDefault(o => o.Guid == d.Guid || o.AlsoKnownAs.Contains(d.Guid))?.Guid ?? d.Guid);
            foreach (PluginEntry first in Keel.Plugins.Where(o => o.LoadBefore.Exists(id => id == p.Guid || p.AlsoKnownAs.Contains(id))))
                mod.LoadsAfter.Add(first.Guid);
        }
    }

    private static void Add(ModEntry mod, Need need)
    {
        // A local copy of Keel has no Workshop id, and another name than its Workshop page.
        if (need.WorkshopId == KeelNames.KeelWorkshopId)
            need.PluginId = Keel.Guid;
        bool known = mod.Needs.Exists(n => n.WorkshopId != 0 && n.WorkshopId == need.WorkshopId || n.PluginId.Length > 0 && n.PluginId == need.PluginId);
        if (!known && !KeelNames.OtherLoaders.Contains(need.WorkshopId) && (need.WorkshopId == 0 || need.WorkshopId != mod.SteamId))
            mod.Needs.Add(need);
    }

    public void SetOn(ModEntry mod, bool on) => mod.Item.GetType().GetProperty("IsChecked")?.SetValue(mod.Item, on);

    // The player's own folder stays first and the game's last: only the places the mods had are filled again.
    public void SetOrder(IList<ModEntry> mods)
    {
        List<int> places = Enumerable.Range(0, list.Count).Where(i => IsMod(list[i])).ToList();
        for (int i = 0; i < places.Count && i < mods.Count; i++)
        {
            if (ReferenceEquals(list[places[i]], mods[i].Item))
                continue;
            list.Remove(mods[i].Item);
            list.Insert(places[i], mods[i].Item);
        }
    }

    public List<string> Profiles => (Get(menu, "ProfileNames") as IEnumerable<string> ?? Array.Empty<string>()).ToList();
    public string Profile => Get(menu, "ProfileName") as string ?? "";

    public void LoadProfile(string name) => Command("LoadProfileCommand", name);

    public void SaveProfile(string name)
    {
        menu.GetType().GetProperty("ProfileName")?.SetValue(menu, name);
        Command("SaveProfileCommand", null);
    }

    public void DeleteProfile(string name) => Command("DeleteProfileCommand", name);

    // The game cannot rename one: its section is written again under the new name, through the game's own handler as its Save and Delete do.
    public string RenameProfile(string old, string name)
    {
        try
        {
            Rename(old, name);
            return null;
        }
        catch (Exception ex)
        {
            Exception inner = Reflected.Unwrap(ex);
            Keel.Log.LogWarning($"Mods menu: the profile \"{old}\" was not renamed: {inner}");
            return inner.Message;
        }
    }

    private void Rename(string old, string name)
    {
        object settings = ModListKeeper.OpenSettings();
        Type type = settings.GetType();
        string from = ModProfiles.Prefix + old, to = ModProfiles.Prefix + name;
        MethodInfo write = AccessTools.Method(type, "writeValue", new[] { typeof(string), typeof(string), typeof(string) });
        var lines = (Dictionary<string, string>)AccessTools.Method(type, "GetSectionKeyValues", new[] { typeof(string) }).Invoke(settings, new object[] { from });
        foreach (KeyValuePair<string, string> line in lines.ToList())
            write.Invoke(settings, new object[] { to, line.Key, line.Value });
        AccessTools.Method(type, "RemoveSection", new[] { typeof(string) }).Invoke(settings, new object[] { from });
        AccessTools.Method(type, "saveFile", new[] { typeof(bool) }).Invoke(settings, new object[] { true });
        AccessTools.Method(menu.GetType(), "RefreshProfileNames").Invoke(menu, null);
        menu.GetType().GetProperty("ProfileName")?.SetValue(menu, name);
        Start.Renamed(old, name);
    }

    public List<(string Dir, bool On, ulong Id)> ProfileMods(string name) =>
        ModProfiles.Read(File.ReadAllLines(ModFolders.UserSettings)).Where(p => p.Name == name).Select(p => p.Mods).FirstOrDefault() ?? new();

    public void Do(GameAction action)
    {
        switch (action)
        {
            case GameAction.Back: Handler("ButtonBack_Click"); break;
            case GameAction.ModdingTools: Handler("ButtonModdingTools_Click"); break;
            case GameAction.CreateMod: Command("CreateModCommand", null); break;
            case GameAction.Sync: Command("SyncDependenciesCommand", null); break;
            case GameAction.Accept: Command("WriteLoadOrderCommand", null); break;
        }
    }

    public void Get(Issue issue) => SteamItems.Get(issue.Need.WorkshopId, issue.Name,
        issue.Other == null ? null : Keel.Plugins.FirstOrDefault(p => p.Guid == issue.Need.PluginId && p.Folder != null && ModFolders.SamePath(p.Folder.Path, issue.Other.Folder)));

    /// <summary>Items that arrived since the last look go into the list, switched on, right above the first mod that needs them.</summary>
    public void PlaceArrived()
    {
        foreach (ItemGet get in ItemGet.Arrived())
        {
            get.Placed = true;
            object item = list.Cast<object>().FirstOrDefault(i => IdOf(Traverse.Create(i).Field("steamId").GetValue()) == get.Id)
                ?? (SteamItems.FolderOf(get.Id) is { } same ? list.Cast<object>().Where(IsMod).FirstOrDefault(i => ModFolders.SamePath(((DirectoryInfo)Get(i, "DirectoryInfo")).FullName, same)) : null);
            if (item == null && SteamItems.FolderOf(get.Id) is { } folder)
            {
                ModEntry first = Read().FirstOrDefault(m => m.On && m.Needs.Exists(n => n.WorkshopId == get.Id));
                int place = list.IndexOf(first?.Item ?? list.Cast<object>().FirstOrDefault(IsMod));
                ConstructorInfo made = AccessTools.TypeByName("SeaPower.SearchDirectory").GetConstructors().First(c => c.GetParameters().Length == 4);
                object id = Activator.CreateInstance(made.GetParameters()[3].ParameterType, get.Id);
                item = made.Invoke(new[] { new DirectoryInfo(folder), true, true, id });
                list.Insert(Math.Max(place, 0), item);
            }
            item?.GetType().GetProperty("IsChecked")?.SetValue(item, true);
        }
    }

    public bool SyncReady => Get(menu, "SyncEnabled") is true;

    public void Open(string target) => Application.OpenURL(target);

    public void UseGameMenu() => switchOff();

    public void Picture(string source, int width, int height, Action<ImageSource> show) => pictures.Get(source, width, height, show);

    private void Command(string name, object parameter) => (Get(menu, name) as ICommand)?.Execute(parameter);

    private void Handler(string name) => Reflected.Invoke(AccessTools.Method(view.GetType(), name), view, new object[] { null, null });

    private static object Get(object from, string property) =>
        from.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(from);

    private static ulong IdOf(object steamId) => steamId?.GetType().GetField("m_PublishedFileId")?.GetValue(steamId) is ulong id ? id : 0;
}
