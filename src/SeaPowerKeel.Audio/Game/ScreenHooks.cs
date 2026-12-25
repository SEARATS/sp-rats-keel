using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// The hooks outside the 3D world's sound: music tracks, the screens' sounds, the tutorial video and the game's volume
/// sliders. Voice lines and radio sequences: VoiceHooks.cs.
/// </summary>
internal static class ScreenHooks
{
    /// <summary>The name a bus hook serves: placed when a mod listens for volume changes.</summary>
    internal const string Buses = "buses";

    private static bool videoOn;

    public static IEnumerable<Hook> Hooks()
    {
        Type me = typeof(ScreenHooks);
        yield return new Hook("SeaPower.MusicManager", "CreateAudioSource", null, me, null, nameof(TrackMade), new[] { SoundPoints.Music }, AdoptMusic);
        yield return new Hook("SeaPower.RichMissionMessages", "CreateNavalMessageTeletypeAudioSource", Array.Empty<string>(), me, null, nameof(TeletypeMade),
            new[] { SoundPoints.Teletype });
        yield return new Hook("FullscreenShaderToggleCycle", "CycleMaterial", Array.Empty<string>(), me, nameof(FilterSwitching), nameof(FilterSwitched), new[] { SoundPoints.SensorFilter });
        yield return new Hook("SeapowerUI.ViewModels.EffectsTabViewModel", "Audition", new[] { "System.String" }, me, null, nameof(Auditioned),
            new[] { SoundPoints.EditorAudition });
        yield return new Hook("SeapowerUI.TutorialMenuView", "OnMouseDownPlayMedia", null, me, null, nameof(VideoPlays), new[] { SoundPoints.TutorialVideo });
        foreach (string stop in new[] { "OnMouseDownPauseMedia", "OnMouseDownStopMedia", "Element_MediaEnded", "SetMediaElementSource" })
            yield return new Hook("SeapowerUI.TutorialMenuView", stop, null, me, null, nameof(VideoStops), new[] { SoundPoints.TutorialVideo });
        yield return new Hook("SeaPower.OptionsManager", "ApplyOptions", Array.Empty<string>(), me, null, nameof(VolumesApplied), new[] { Buses });
    }

    // CreateAudioSource(MusicClipData data, bool loop) adds a new source and fades it in over the one before.
    private static void TrackMade(object __instance, object[] __args) => WeaponHooks.Guard("music", () =>
        AudioHost.Registry.Add(GameTypes.Items(__instance, "_audioSources").LastOrDefault() as AudioSource, MusicTag(__args[0])));

    private static void AdoptMusic()
    {
        object music = GameTypes.Single("SeaPower.MusicManager");
        foreach (object s in GameTypes.Items(music, "_audioSources"))
            AudioHost.Registry.Add(s as AudioSource, MusicTag(GameTypes.Member(music, "_selectedMusic")));
    }

    private static SourceTag MusicTag(object track) =>
        new(SoundPoints.Music, null, GameBus.Music, $"{GameTypes.Member(track, "_side")}/{GameTypes.Member(track, "_name")}");

    private static void TeletypeMade(AudioSource __result) =>
        AudioHost.Registry.AddOnce(__result, new SourceTag(SoundPoints.Teletype, null, GameBus.Effects));

    private static AudioClip silence;

    /// <summary>A clip of nothing, for a mod that mutes a sound the game plays as a one-shot.</summary>
    private static AudioClip Silence => silence != null ? silence : silence = AudioClip.Create("Keel Audio silence", 256, 1, 44100, false);

    // The click is a PlayOneShot of switchSound on the camera's source: a mod's clip (or silence) goes into the field for the call.
    private static void FilterSwitching(object __instance, out AudioClip __state)
    {
        __state = null;
        const string name = SoundPoints.SensorFilter;
        if (!SoundRules.Any(name) || GameTypes.Member(__instance, "switchSound") is not AudioClip click)
            return;
        SoundEvent sound = SourceRegistry.Sound(new SourceTag(name, null, GameBus.Master), SoundEventKind.Started, null, click);
        AudioClip use = SoundRules.Takes(name, SoundVerb.Mute) && SoundRules.Mute.First(name, sound) ? Silence
            : SoundRules.Takes(name, SoundVerb.Replace) ? SoundRules.Replace.First(name, sound) : null;
        if (use == null)
            return;
        __state = click;
        GameTypes.Field(__instance.GetType(), "switchSound")?.SetValue(__instance, use);
    }

    // isPlaying does not show a one-shot: the click is reported as started only.
    private static void FilterSwitched(object __instance, AudioClip __state) => WeaponHooks.Guard("sensor filter", () =>
    {
        AudioSource source = GameTypes.Source(__instance, "audioSource");
        AudioClip click = GameTypes.Member(__instance, "switchSound") as AudioClip;
        if (__state != null)
            GameTypes.Field(__instance.GetType(), "switchSound")?.SetValue(__instance, __state);
        if (source != null && click != null)
            SourceRegistry.Raise(new SourceTag(SoundPoints.SensorFilter, null, GameBus.Master), SoundEventKind.Started, source, click, source.transform.position);
    });

    // The editor's audition source has no mixer group: only the master volume applies to it.
    private static void Auditioned(object __instance, object[] __args) =>
        AudioHost.Registry.AddOnce(GameTypes.Source(__instance, "_audition"), new SourceTag(SoundPoints.EditorAudition, null, GameBus.Master, __args[0] as string));

    // The tutorial video's sound is played by the UI (Noesis), outside the game's mixer: only its start and stop are known.
    private static void VideoPlays() => Video(true);

    private static void VideoStops() => Video(false);

    private static void Video(bool on)
    {
        if (on == videoOn)
            return;
        videoOn = on;
        SourceRegistry.Raise(new SourceTag(SoundPoints.TutorialVideo, null, GameBus.Master), on ? SoundEventKind.Started : SoundEventKind.Stopped, null, null, Vector3.zero);
    }

    private static void VolumesApplied()
    {
        AudioExtras.VolumesApplied();
        KeelAudio.Buses.Changed();
    }
}
