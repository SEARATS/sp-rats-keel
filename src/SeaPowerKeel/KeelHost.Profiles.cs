using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Startup;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel;

// KeelHost's mod profiles: start with the one the player chose for every start, or ask which one while the game loads.
internal sealed partial class KeelHost
{
    private ConfigEntry<string> profileAtStart, defaultProfile;
    private List<(string Name, List<(string Dir, bool On, ulong Id)> Mods)> profiles = [];
    private bool profilePending;        // the question is still to come, or open: no mod starts before the answer
    private bool picking;               // the question is on screen
    private string picked;              // the profile clicked; null = the list as it is
    private bool pickAlways;            // the box "do not ask again"

    private static string KeepListFile => Path.Combine(Paths.BepInExRootPath, KeelNames.KeepListFile);

    private void BindProfileSettings(ConfigFile config)
    {
        profileAtStart = config.Bind("Mod profiles", "AtStart", ModProfiles.Keep, new ConfigDescription(
            "The profiles you save in the game's Mods menu. Keep: the game starts with your mod list as you left it. Ask: Keel asks at every " +
            "start which profile to use. Default: every start uses the profile named below, also when you changed the list in between.",
            new AcceptableValueList<string>(ModProfiles.Keep, ModProfiles.Ask, ModProfiles.Default)));
        defaultProfile = config.Bind("Mod profiles", "DefaultProfile", "", "The profile every start uses when AtStart is Default.");
    }

    /// <summary>The choice "When the game starts" for the Options tab and the Mods menu.</summary>
    private ProfileStart StartChoice(IEnumerable<string> names) => new(names, () => (profileAtStart.Value, defaultProfile.Value), (atStart, profile) =>
    {
        defaultProfile.Value = profile;
        profileAtStart.Value = atStart;
    });

    // In Awake, before the game reads its list: a default profile costs no second load, and mods that start early are the right ones.
    private void PrepareProfile()
    {
        try
        {
            // A restart out of the Mods menu is there to try the list just made: that one start keeps it.
            bool keep = TakeKeepListMark();
            if (profileAtStart.Value == ModProfiles.Keep || !File.Exists(ModFolders.UserSettings))
                return;
            profiles = ModProfiles.Read(File.ReadAllLines(ModFolders.UserSettings));
            if (keep)
                log.LogInfo("Mod profile: this start keeps the mod list, Keel restarted the game for it.");
            else if (profileAtStart.Value == ModProfiles.Default)
                StartWithDefault();
            else if (profiles.Count > 0)
                PrepareQuestion();
        }
        catch (Exception ex)
        {
            log.LogWarning($"Mod profile: the mod list stays as it is: {ex.Message}");
        }
    }

    private static bool TakeKeepListMark()
    {
        if (!File.Exists(KeepListFile))
            return false;
        // An old mark is from a restart that never came.
        bool fresh = DateTime.UtcNow - File.GetLastWriteTimeUtc(KeepListFile) < TimeSpan.FromMinutes(10);
        File.Delete(KeepListFile);
        return fresh;
    }

    private void StartWithDefault()
    {
        // The game asks first whether to disable all mods: what it asks about has to be the list that did not finish.
        if (GameState.LastStartUnfinished())
        {
            log.LogInfo("Mod profile: the last start did not finish, so the mod list stays as it was.");
            return;
        }
        if (profiles.All(p => p.Name != defaultProfile.Value))
        {
            Warn($"The mod profile \"{defaultProfile.Value}\" is not there any more: your mod list stays as it was. Choose another one under Options > Keel.");
            return;
        }
        (List<(string Dir, bool On, ulong Id)> list, bool changed) = WithProfile(defaultProfile.Value);
        if (changed)
        {
            File.WriteAllText(ModFolders.UserSettings, ModListGuard.WithList(File.ReadAllText(ModFolders.UserSettings), list));
            profileSwitched = true;
        }
    }

    private bool profileSwitched;       // Keel changed the list in this start: its copy (ModListKeeper) has to follow

    private void PrepareQuestion()
    {
        string why = ProfileQuestion.Install(AskProfile);
        profilePending = why == null;
        if (why != null)
            Warn($"Keel cannot ask for a mod profile in this game version: {why}");
    }

    // The mod list with this profile loaded, and whether other mods are on than now. Says so in the report.
    private (List<(string Dir, bool On, ulong Id)> list, bool changed) WithProfile(string name)
    {
        List<(string Dir, bool On, ulong Id)> profile = profiles.First(p => p.Name == name).Mods;
        IList<(string Dir, bool On, ulong Id)> now = ModFolders.ReadLoadOrder();
        string localRoot = Application.streamingAssetsPath, workshopRoot = ModFolders.WorkshopRoot;
        bool IsKeel((string Dir, bool On, ulong Id) mod) => ModProfiles.IsLoader(OwnPath, mod, localRoot, workshopRoot);
        List<(string Dir, bool On, ulong Id)> list = ModProfiles.Apply(profile, now, IsKeel);
        List<string> left = ModProfiles.Outside(profile, now).Where(m => m.On && !IsKeel(m)).Select(m => FolderLabel(m.Dir)).ToList();
        string note = ModListText.ProfileNote(name, list.Count(m => m.On), left);
        notes.Add(note);
        log.LogInfo(note);
        return (list, !ModProfiles.SameMods(list, now));
    }

    // Runs inside the game's load screen (ProfileQuestion), which goes on when this is through.
    private IEnumerator AskProfile()
    {
        // Every mod is off: the player has just answered the game's own question with Disable All Mods.
        if (GameState.GameModList()?.Any(f => f.Enabled) != false)
        {
            picked = null;
            pickAlways = false;
            scroll = Vector2.zero;
            picking = true;
            log.LogInfo($"Mod profile: Keel asks which one to start with ({profiles.Count} saved).");
            while (picking)
                yield return null;
            log.LogInfo($"Mod profile question: {picked ?? "the list as it is"}{(pickAlways ? ", for every start" : "")}.");
            UsePicked();
        }
        // Not after another frame: when the game starts over, this coroutine ends with the old scene.
        profilePending = false;
    }

    // With other mods than now, the game starts over.
    private void UsePicked()
    {
        try
        {
            if (pickAlways)
            {
                defaultProfile.Value = picked ?? "";
                profileAtStart.Value = picked == null ? ModProfiles.Keep : ModProfiles.Default;
            }
            if (picked == null)
                return;
            (List<(string Dir, bool On, ulong Id)> list, bool changed) = WithProfile(picked);
            if (!changed)
                return;
            ModListKeeper.Write(list);
            if (keepModList.Value)
                ModListKeeper.KeepThisList();
            ProfileQuestion.StartOver();
        }
        catch (Exception ex)
        {
            Warn($"Keel could not load the mod profile: {Checks.Reflected.Unwrap(ex).Message}");
        }
    }

    private HashSet<string> ParkedMods(List<ModFolder> enabled)
    {
        try
        {
            return ModProfiles.Read(File.ReadAllLines(ModFolders.UserSettings)).Count == 0 ? [] : WhatsNew.Parked(ModFolders.FromDisk(), enabled);
        }
        catch (Exception)
        {
            return [];      // no settings file: no profiles
        }
    }

    private const float PickerWidth = 560, PickerRow = 58, PickerRest = 190;

    private void DrawProfileQuestion(float screenW, float screenH)
    {
        window.width = Mathf.Min(PickerWidth, screenW - 40);
        window.height = Mathf.Min(PickerRest + (PickerRow * (profiles.Count + 1)), screenH - 80);
        window.x = (screenW - window.width) / 2f;
        window.y = (screenH - window.height) / 2f;
        windowCentered = false;         // the report shares this rectangle and centres itself again
        EnsureStyles();
        GUI.DrawTexture(new Rect(0, 0, screenW, screenH), shade);
        window = GUI.Window(0x4B454550, window, DrawProfileWindow, GUIContent.none, windowStyle);
    }

    private void DrawProfileWindow(int id)
    {
        if (Event.current.type == EventType.Repaint)
            buttonSpots.Clear();
        DrawCaption(new Rect(window.width - 25, 2, 23, 24), "KEEL  ·  MOD PROFILE", () => Pick(null, false));
        GUILayout.Label("Which mods do you want to start with?", statsStyle);
        scroll = GUILayout.BeginScrollView(scroll);
        IList<(string Dir, bool On, ulong Id)> now = ModFolders.ReadLoadOrder();
        ProfileRow("My mod list as it is", now, null, null);
        foreach ((string name, List<(string Dir, bool On, ulong Id)> mods) in profiles)
            ProfileRow(name, mods, name, now);
        GUILayout.EndScrollView();
        if (Event.current.type == EventType.Repaint)
            newsScrollRect = GUILayoutUtility.GetLastRect();
        GUILayout.Space(6);
        Button($"{(pickAlways ? "[x]" : "[  ]")}  Do not ask again, always start with what I choose now", window.width - 28, () =>
        {
            if (FreshClick())
                pickAlways = !pickAlways;
        });
        GUILayout.Space(6);
        GUILayout.Label("Profiles are saved in the Mods menu. Change this later under Options > Keel.", noteStyle);
    }

    private void ProfileRow(string title, IList<(string Dir, bool On, ulong Id)> mods, string profile, IList<(string Dir, bool On, ulong Id)> now)
    {
        GUILayout.BeginHorizontal(rowStyle);
        GUILayout.BeginVertical();
        GUILayout.Label(title, profileNameStyle ??= new GUIStyle(nameStyle) { richText = false });
        GUILayout.Label($"{mods.Count(m => m.On)} mods on{(now != null && ModProfiles.SameMods(mods, now) ? "  ·  the same as your mod list" : "")}", sourceStyle);
        GUILayout.EndVertical();
        RowButton("Start", 90, () => Pick(profile, pickAlways));
        GUILayout.EndHorizontal();
    }

    private GUIStyle profileNameStyle;      // a name is the player's own text: shown as typed

    private void Pick(string profile, bool always)
    {
        if (!picking)
            return;
        picked = profile;
        pickAlways = always;
        picking = false;
        GUIUtility.hotControl = 0;          // the window goes before the button sees the mouse release (see OnGUI)
    }
}
