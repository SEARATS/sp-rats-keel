using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using SeaPowerKeel.Audio.Observing;
using SeaPowerKeel.Contract;
using UnityEngine;
using UnityEngine.Networking;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Keel extras a player switches on in Keel's Options tab: fixes for the game's sound quirks that stay off until asked for
/// (the game's quirks stay the game's by default, docs/keel-audio.md).
/// - Music from mod folders: the game reads music only from its own folders; with this on, the tracks in a mod's
///   <c>keel-music/&lt;group&gt;/</c> folder join the game's own (group: nato, wp, night, victory, defeat, strategicmap, mainmenu).
/// - Sonar slider: the game ties sonar, noisemakers and whales (its NoLowPass group) to the Environment slider; with this on
///   they get a slider of their own.
/// - Everything goes quiet in pause: PauseSound.
/// </summary>
internal static class AudioExtras
{
    private const string Section = "Extras";
    private const string MusicFolder = "keel-music";
    private const string SonarParameter = "SfxNoLowPassVolume", EnvironmentParameter = "EnvironmentVolume";

    private static readonly Dictionary<string, List<AudioClip>> tracks = new(StringComparer.OrdinalIgnoreCase);
    private static ConfigEntry<bool> modMusic, ownSonar, quietPause;
    private static ConfigEntry<float> sonar;
    private static IDisposable musicRule;
    private static bool scanned;
    private static int loading;                     // tracks still streaming in
    private static AudioClip decidedFor, decided;   // the game track last decided and the pick for it

    public static void Start(ConfigFile config, Catalogue catalogue)
    {
        modMusic = config.Bind(Section, "MusicFromModFolders", false,
            "Tracks in a mod's keel-music/<group>/ folder (nato, wp, night, victory, defeat, strategicmap, mainmenu) play among the game's own.");
        ownSonar = config.Bind(Section, "OwnSonarSlider", false,
            "Sonar, noisemakers and whales get their own volume instead of following the game's Environment slider.");
        sonar = config.Bind(Section, "SonarVolume", 1f, new ConfigDescription("Volume of sonar, noisemakers and whales with OwnSonarSlider on.",
            new AcceptableValueRange<float>(0f, 1f)));
        quietPause = config.Bind(Section, "QuietInPause", false,
            "While the game is paused no sound plays, and each goes on where it stopped: also the voice lines, radio calls and mod sounds that the game's own option Mute Sound When Paused leaves playing.");
        modMusic.SettingChanged += (s, e) => Music();
        ownSonar.SettingChanged += (s, e) => Sonar(catalogue);
        sonar.SettingChanged += (s, e) => Sonar(catalogue);
        Music();
        Sonar(catalogue);
    }

    public static void Options(IOptionsRows rows)
    {
        rows.Header("Sound extras");
        Check(rows, "Everything goes quiet in pause", quietPause,
            "While the game is paused no sound plays, voices and radio calls too; each goes on where it stopped. (The game's own Mute Sound When Paused leaves those playing.)");
        Check(rows, "Music from mod folders", modMusic,
            "Tracks in a mod's keel-music/<group>/ folder play among the game's own (the game itself reads music only from its own folders).");
        Check(rows, "Own slider for sonar and sea life", ownSonar,
            "The game ties sonar, noisemakers and whales to its Environment slider; on: they follow the slider below instead.");
        rows.Slider("Sonar and sea life", sonar.Value, 0f, 1f, 0.05f, v => sonar.Value = v, v => $"{v * 100f:0} %", "Their volume while the box above is on.");
    }

    private static void Check(IOptionsRows rows, string label, ConfigEntry<bool> entry, string tip) => rows.Check(label, entry.Value, on => entry.Value = on, tip);

    /// <summary>The player wants no sound while the game is paused, and this build can do it.</summary>
    public static bool QuietInPause => quietPause != null && quietPause.Value && PauseMissing == null;

    private static string pauseMissing;
    private static bool pauseLooked;

    private static string PauseMissing
    {
        get
        {
            if (!pauseLooked)
                pauseMissing = PauseSound.Missing();
            pauseLooked = true;
            return pauseMissing;
        }
    }

    /// <summary>The game applied its volumes (Options): its Environment value went onto the sonar group again.</summary>
    public static void VolumesApplied()
    {
        if (ownSonar != null && ownSonar.Value)
            SetSonar();
    }

    private static void Sonar(Catalogue catalogue)
    {
        if (ownSonar.Value)
        {
            catalogue.Need(ScreenHooks.Buses);     // the Options hook, to put the value back after the game's Apply
            SetSonar();
            return;
        }
        if (GameMixer.Mixer != null && GameMixer.Mixer.GetFloat(EnvironmentParameter, out float env))
            GameMixer.Mixer.SetFloat(SonarParameter, env);     // back to the game's way
    }

    private static void SetSonar() => GameMixer.Mixer?.SetFloat(SonarParameter, Mathf.Log10(Mathf.Clamp(sonar.Value, 0.0001f, 10f)) * 20f);

    private static void Music()
    {
        musicRule?.Dispose();
        musicRule = null;
        if (!modMusic.Value)
            return;
        if (!scanned && AudioHost.Current != null)
        {
            scanned = true;
            foreach ((string group, string file) in MusicFiles())
            {
                loading++;
                AudioHost.Current.StartCoroutine(Stream(group, file));
            }
        }
        musicRule = SoundRules.Replace.Add(SoundPoints.Music, Choose, "Keel extras (music from mod folders)");
    }

    // The game's track or one of the mods' tracks of its group, each as likely: null keeps the game's. A track playing on is
    // asked again when any mod's rules change: the same answer then, or the music would jump mid-song.
    private static AudioClip Choose(SoundEvent sound)
    {
        if (sound.Clip != null && sound.Clip == decidedFor)
            return decided;
        string group = sound.Key?.Split('/')[0];
        if (group == null || !tracks.TryGetValue(group, out List<AudioClip> own) || own.Count == 0)
            return null;
        int pick = UnityEngine.Random.Range(0, own.Count + 1);
        decidedFor = sound.Clip;
        decided = pick < own.Count ? own[pick] : null;
        if (decided != null)
            AudioPart.Host.Log.Info($"Audio: Keel extras play the mod track '{decided.name}' for {sound.Key}.");
        return decided;
    }

    private static IEnumerable<(string group, string file)> MusicFiles()
    {
        foreach (string mod in AudioPart.Host.Mods.SwitchedOnFolders())
        {
            string root = Path.Combine(mod, MusicFolder);
            if (!Directory.Exists(root))
                continue;
            foreach (string dir in Directory.GetDirectories(root))
                foreach (string file in Directory.GetFiles(dir).Where(f => Clips.ClipCache.TypeOf(f) != AudioType.UNKNOWN))
                    yield return (Path.GetFileName(dir), file);
        }
    }

    // Music streams from disk: a track decoded whole would take tens of megabytes.
    private static IEnumerator Stream(string group, string file)
    {
        try
        {
            yield return Load(group, file);
        }
        finally
        {
            // The menu music starts before Keel does: with the last track in, the playing one is decided again.
            if (--loading == 0)
            {
                decidedFor = null;
                AudioHost.Registry?.Recheck();
            }
        }
    }

    private static IEnumerator Load(string group, string file)
    {
        using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, Clips.ClipCache.TypeOf(file));
        if (request.downloadHandler is DownloadHandlerAudioClip handler)
            handler.streamAudio = true;
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            KeelAudio.Warn($"Cannot load the mod track '{file}': {request.error}");
            yield break;
        }
        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
        clip.name = Path.GetFileNameWithoutExtension(file);
        if (!tracks.TryGetValue(group, out List<AudioClip> list))
            tracks[group] = list = new List<AudioClip>();
        list.Add(clip);
    }

    public static IEnumerable<string> Describe()
    {
        if (modMusic != null && modMusic.Value)
            yield return "music from mod folders: " + (tracks.Count == 0 ? "no tracks found" : string.Join(", ", tracks.Select(t => $"{t.Key} {t.Value.Count}")));
        if (ownSonar != null && ownSonar.Value)
            yield return $"own sonar slider: {sonar.Value * 100f:0} %";
        if (quietPause != null && quietPause.Value)
            yield return "quiet in pause: " + (PauseMissing != null ? "off, " + PauseMissing : PauseSound.Held ? "sounds are held now" : "on");
    }
}
