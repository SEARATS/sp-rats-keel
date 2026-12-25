using System.Collections.Generic;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>What Keel knows about one of the game's sources: its sound point name, its unit, its key, what the game said about it.</summary>
internal sealed class SourceTag(string name, Component unit, GameBus bus, string key = null, object detail = null)
{
    public readonly string Name = name;
    public readonly Component Unit = unit;
    public readonly GameBus Bus = bus;
    public readonly string Key = key;

    /// <summary>A voice line's <see cref="VoiceLine"/> or a radio message's <see cref="RadioMessage"/>, else null.</summary>
    public readonly object Detail = detail;
}

/// <summary>
/// The game's sources Keel watches, each under its sound point. The game starts, stops, mutes and fades its sources from many
/// places, many of them every frame; instead of hooking each place, Keel looks at the watched sources once per frame, after the
/// game wrote them, reports what changed and keeps up the mods' rules (SourceRules.cs). A sound counts as playing while the game
/// lets it be heard: playing, not muted by the game, above zero volume (the game mutes many loops instead of stopping them).
/// - Long-lived sources (unit loops, the sea, music) stay watched until the game destroys them.
/// - One-shots (pooled copies of effect sounds) are watched once: until they stop, or a minute if they never start.
/// Every source a hook names is also tagged, so a pooled copy the game makes of it later, and a mod asking later, find its name.
/// </summary>
internal sealed class SourceRegistry
{
    private const float NeverStartedAfter = 60f;

    private sealed class Entry
    {
        public AudioSource Source;
        public SourceTag Tag;
        public bool Once;
        public float Since;
        public bool Playing;
        public AudioClip Clip;
        public bool Swapped;
        public readonly GameSide Game = new();
        public Ruling Ruling;
    }

    private readonly List<Entry> entries = new();
    private readonly Dictionary<AudioSource, Entry> watched = new();
    private readonly Dictionary<AudioSource, SourceTag> tags = new();
    private readonly Dictionary<string, SoundHandle> loneLayers = new();   // layers on sounds without a source (rain, snow)
    private int sweepAt;
    private bool recheck;

    public int Count => entries.Count;

    /// <summary>True when a mod observes or rules sounds of this name.</summary>
    public static bool Interested(string name) => KeelAudio.Sounds.Wants(name) || SoundRules.Any(name);

    /// <summary>Tags a long-lived source and watches it when a mod asks for its name. A source watched already keeps its entry.</summary>
    public void Add(AudioSource source, SourceTag tag) => Watch(source, tag, once: false);

    /// <summary>
    /// Watches a one-shot (a pooled copy, a source played once) under a tag; a reused source gets the new tag. <paramref name="original"/>:
    /// the game's clip when Keel swapped a mod's clip into the game's template before the copy was made.
    /// </summary>
    public void AddOnce(AudioSource source, SourceTag tag, AudioClip original = null)
    {
        Watch(source, tag, once: true);
        if (original != null && source != null && watched.TryGetValue(source, out Entry e))
        {
            e.Game.Swapped(source, original);
            e.Swapped = true;
        }
    }

    /// <summary>A long-lived source that plays one thing after another (a radio sequence's messages): the new tag ends the old sound.</summary>
    public void Retag(AudioSource source, SourceTag tag)
    {
        if (source == null || tag == null)
            return;
        tags[source] = tag;
        if (!watched.TryGetValue(source, out Entry e))
        {
            Watch(source, tag, once: false);
            return;
        }
        if (e.Playing)
            Stop(e);
        e.Tag = tag;
        e.Playing = false;
    }

    /// <summary>The tag a hook gave this source, or null.</summary>
    public SourceTag TagOf(AudioSource source) => source != null && tags.TryGetValue(source, out SourceTag t) ? t : null;

    /// <summary>True when a playing source counts as heard (for sources Keel does not watch yet).</summary>
    public static bool Audible(AudioSource s) => s.isPlaying && !s.mute && s.volume > 0.001f && s.enabled;

    /// <summary>
    /// A mod asked for something new or dropped a rule: sources tagged before are watched now if asked for, and sounds playing now
    /// are decided again (in the next look, after the game wrote its values).
    /// </summary>
    public void Recheck() => recheck = true;

    private void Watch(AudioSource source, SourceTag tag, bool once)
    {
        if (source == null || tag == null)
            return;
        if (!once)
            tags[source] = tag;
        if (!Interested(tag.Name))
            return;
        if (watched.TryGetValue(source, out Entry known))
        {
            if (!once || known.Tag == tag)
                return;
            if (known.Playing)
                Stop(known);
            known.Tag = tag;
            known.Playing = false;
            known.Swapped = false;
            known.Since = Time.unscaledTime;
            return;
        }
        var e = new Entry { Source = source, Tag = tag, Once = once, Since = Time.unscaledTime };
        entries.Add(e);
        watched[source] = e;
    }

    /// <summary>One look at every watched source, after the game's own updates: starts, clip changes, stops, rules kept up.</summary>
    public void Poll()
    {
        if (recheck)
            Rewatch();
        float now = Time.unscaledTime;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry e = entries[i];
            if (Look(e, now))
                continue;
            entries.RemoveAt(i);
            watched.Remove(e.Source);   // a destroyed source still finds its key: Unity hashes by instance id, and two dead objects compare equal
        }
        if (Time.frameCount >= sweepAt)
        {
            sweepAt = Time.frameCount + 600;
            Sweep();
        }
    }

    // False when the entry is done: its source is gone, or a one-shot has ended.
    private static bool Look(Entry e, float now)
    {
        if (e.Source == null)     // Unity's ==: the game destroyed it (unit gone, mission unloaded)
        {
            if (e.Playing)
                Stop(e);
            return false;
        }
        e.Game.Read(e.Source);
        bool playing = e.Game.Audible(e.Source);
        if (playing != e.Playing)
        {
            e.Playing = playing;
            e.Clip = e.Game.Clip;
            if (playing)
                Start(e);
            else
                Stop(e);
            return playing || !e.Once;
        }
        if (playing && e.Game.Clip != e.Clip)
        {
            e.Clip = e.Game.Clip;
            SoundEvent changed = Event(e, SoundEventKind.Changed);
            e.Ruling?.ClipChanged(changed, e.Source, e.Game);
            Tell(changed);
        }
        if (playing)
            e.Ruling?.Enforce(e.Source, e.Game);
        return !e.Once || playing || now - e.Since < NeverStartedAfter;
    }

    private static void Start(Entry e)
    {
        SoundEvent started = Event(e, SoundEventKind.Started);
        if (SoundRules.Any(e.Tag.Name))
        {
            e.Ruling = Ruling.Decide(started, e.Source, e.Game, e.Swapped);
            e.Ruling.Enforce(e.Source, e.Game);
        }
        Tell(started);
    }

    private static void Stop(Entry e)
    {
        e.Ruling?.Release(e.Source, e.Game);
        e.Ruling = null;
        Tell(Event(e, SoundEventKind.Stopped));
    }

    // Rules came or went: tagged sources asked for now are watched; playing ones are decided again.
    private void Rewatch()
    {
        recheck = false;
        foreach (KeyValuePair<AudioSource, SourceTag> t in new List<KeyValuePair<AudioSource, SourceTag>>(tags))   // Watch writes tags
            if (t.Key != null && !watched.ContainsKey(t.Key))
                Watch(t.Key, t.Value, once: false);
        foreach (Entry e in entries)
        {
            if (!e.Playing || e.Source == null)
                continue;
            e.Ruling?.Release(e.Source, e.Game);
            e.Ruling = SoundRules.Any(e.Tag.Name) ? Ruling.Decide(Event(e, SoundEventKind.Started), e.Source, e.Game, e.Swapped) : null;
        }
    }

    // Tags of destroyed sources go; so do watched entries whose name nobody asks for any more.
    private void Sweep()
    {
        var gone = new List<AudioSource>();
        foreach (AudioSource s in tags.Keys)
            if (s == null)
                gone.Add(s);
        foreach (AudioSource s in gone)
            tags.Remove(s);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (Interested(entries[i].Tag.Name) || entries[i].Ruling != null)
                continue;
            watched.Remove(entries[i].Source);
            entries.RemoveAt(i);
        }
    }

    public void Clear()
    {
        foreach (Entry e in entries)
            e.Ruling?.Release(e.Source, e.Game);
        entries.Clear();
        watched.Clear();
        tags.Clear();
        foreach (SoundHandle h in loneLayers.Values)
            h.Stop();
        loneLayers.Clear();
    }

    private static SoundEvent Event(Entry e, SoundEventKind kind) =>
        Sound(e.Tag, kind, e.Source, e.Clip, e.Source != null ? e.Source.transform.position : null);

    private static Vector3 ListenerPosition => KeelAudio.State.Listener != null ? KeelAudio.State.Listener.position : Vector3.zero;

    /// <summary>A sound event under a tag; without a place: the tag's unit, else the listener.</summary>
    internal static SoundEvent Sound(SourceTag t, SoundEventKind kind, AudioSource source, AudioClip clip, Vector3? at = null) =>
        new(SoundPoints.Find(t.Name), t.Name, kind)
        {
            Key = t.Key ?? (clip != null ? clip.name : null),
            Source = source,
            Clip = clip,
            ClipName = clip != null ? clip.name : null,
            Bus = t.Bus,
            Position = at ?? (t.Unit != null ? t.Unit.transform.position : ListenerPosition),
            Unit = t.Unit,
            Replay = KeelAudio.State.Replay,
            Line = t.Detail as VoiceLine,
            Message = t.Detail as RadioMessage,
        };

    private static void Tell(SoundEvent sound)
    {
        if (KeelAudio.Sounds.Wants(sound.Name))
            KeelAudio.Sounds.Raise(sound.Name, sound);
    }

    /// <summary>
    /// Reports a sound Keel does not watch a source for (voice lines on air, rain, a one-shot click, the video); a layer a mod
    /// put on a sound without a source starts and stops with these reports.
    /// </summary>
    public static void Raise(SourceTag t, SoundEventKind kind, AudioSource source, AudioClip clip, Vector3 at)
    {
        if (!Interested(t.Name))
            return;
        SoundEvent sound = Sound(t, kind, source, clip, at);
        if (source == null && AudioHost.Current != null)
            AudioHost.Registry.LoneLayer(sound);
        Tell(sound);
    }

    private void LoneLayer(SoundEvent sound)
    {
        if (!SoundRules.Takes(sound.Name, SoundVerb.Layer))
            return;
        if (loneLayers.TryGetValue(sound.Name, out SoundHandle playing))
        {
            playing.Stop();
            loneLayers.Remove(sound.Name);
        }
        if (sound.Kind != SoundEventKind.Started)
            return;
        SoundRequest layer = SoundRules.Layer.First(sound.Name, sound);
        if (layer != null)
            loneLayers[sound.Name] = AudioHost.Current.Play(layer.Copy(), "layer");
    }
}
