using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeaPowerKeel.Audio.Game;
using SeaPowerKeel.Audio.Playing;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>A line for <see cref="SpeechNet.Say"/>: its clips, who says it, how urgent it is. Only <see cref="Clips"/> is needed.</summary>
public sealed class SpeechLine
{
    /// <summary>Played one after another; a null entry is a pause of <see cref="Gap"/> seconds more.</summary>
    public AudioClip[] Clips;

    /// <summary>Seconds of quiet between two clips.</summary>
    public float Gap = 0.08f;

    /// <summary>1 = most urgent ... 7 = an acknowledgement (the game's own scale for voice lines).</summary>
    public int Priority = 5;

    /// <summary>May stop a less urgent line that is on air (a missile warning over a routine report).</summary>
    public bool CutIn;

    /// <summary>Never cut by a cut-in line, however urgent (a warning on air finishes).</summary>
    public bool Shielded;

    /// <summary>Plays on while the game is paused.</summary>
    public bool ThroughPause;

    /// <summary>Seconds it may wait before it is dropped unspoken (old news); 0 = never.</summary>
    public float StaleAfter = 20f;

    /// <summary>A newer line with the same key takes the place of one still waiting (the latest range, not every one).</summary>
    public string RepeatKey;

    /// <summary>Waits while the game speaks one of its own voice lines or plays a radio sequence.</summary>
    public bool WaitForGame = true;

    /// <summary>The unit speaking, or null (a voice from nowhere: the ship's own crew, a narrator).</summary>
    public Component Speaker;

    /// <summary>Plays at the speaker in the world instead of without a place (radio).</summary>
    public bool AtSpeaker;

    /// <summary>The game group it plays through when no <see cref="ModBus"/> is given.</summary>
    public GameBus Bus = GameBus.Voice;

    public SoundBus ModBus;
    public float Volume = 1f;

    /// <summary>Left (-1) to right (1) for a line without a place, added to its channel's side.</summary>
    public float Pan;

    /// <summary>The channel it goes on (<see cref="SpeechNet.Channel"/>), or null for the net's main channel.</summary>
    public string Channel;

    /// <summary>Seconds of quiet after its last clip, still on air: nothing else starts on its channel before (radio etiquette).</summary>
    public float PauseAfter;

    /// <summary>What it says, for the report and logs.</summary>
    public string Text;
}

/// <summary>What happened to a line given to the speech net.</summary>
public enum SpeechState
{
    Waiting,
    Speaking,
    /// <summary>Said to the end.</summary>
    Spoken,
    /// <summary>Waited longer than its stale time, or a newer line with its repeat key took its place.</summary>
    Dropped,
    /// <summary>A more urgent line cut in.</summary>
    Cut,
    /// <summary>The mod took it back, or the mission ended.</summary>
    Cancelled,
}

/// <summary>A line on the speech net: follow its state, or take it back.</summary>
public sealed class SpeechHandle
{
    internal SpeechHandle(SpeechLine line, string owner)
    {
        Line = line;
        Owner = owner;
    }

    public SpeechLine Line { get; }
    public SpeechState State { get; internal set; }
    internal string Owner { get; }
    internal int Next;            // the clip to play next
    internal float NextAt;        // not before this (a gap)
    internal SoundHandle Sound;   // the clip on air
    internal int Slot;            // its place among the lines on air on its channel (its side)
    private float volume = 1f;

    /// <summary>Times the line's volume, also while it is on air (a mod's volume slider moved).</summary>
    public float Volume
    {
        get => volume;
        set
        {
            volume = Math.Max(0f, value);
            if (Sound != null)
                Sound.Volume = Line.Volume * volume;
        }
    }

    /// <summary>Called once when it goes on air.</summary>
    public event Action<SpeechHandle> OnAir;

    internal void Aired()
    {
        State = SpeechState.Speaking;
        OnAir?.Invoke(this);
    }

    /// <summary>True once it was spoken, dropped, cut or taken back.</summary>
    public bool Done => State > SpeechState.Speaking;

    /// <summary>Called once when it is done.</summary>
    public event Action<SpeechHandle> OnDone;

    /// <summary>Takes the line back: off the queue, or off the air. The net also takes back the mod's lines when it calls <see cref="SpeechNet.Clear"/>.</summary>
    public void Cancel() => KeelAudio.Speech.Finish(this, SpeechState.Cancelled);

    internal void Close(SpeechState state)
    {
        State = state;
        OnDone?.Invoke(this);
    }
}

/// <summary>
/// A channel of the speech net: its own side in the stereo picture and its own number of lines on air at once (a radio net on
/// the left, the intercom on the right). A cut-in line cuts only on its own channel, or its own speaker's line wherever that is.
/// </summary>
public sealed class SpeechChannel
{
    internal SpeechChannel(string id) => Id = id;

    public string Id { get; }

    /// <summary>Left (-1) to right (1): where its lines sound, for lines without a place.</summary>
    public float Pan { get; internal set; }

    /// <summary>Lines on air at once on this channel (1 to 8).</summary>
    public int Lines { get; internal set; } = 1;

    /// <summary>How far lines on air together move apart, left and right of <see cref="Pan"/> (0 = all on one spot).</summary>
    public float Spread { get; internal set; }

    /// <summary>Seconds after a line began before another may join it on this channel (varied 0.6 to 1.4 times, like a real net).</summary>
    public float Stagger { get; internal set; }

    internal float JoinAt;      // no second line before this

    /// <summary>Where the line in a slot sounds: slot 0 in the middle of the channel, then left, right, further left ...</summary>
    internal float PanOf(int slot) => Math.Max(-1f, Math.Min(1f, Pan + (slot == 0 ? 0f : (slot % 2 == 1 ? -1f : 1f) * Spread * ((slot + 1) / 2))));

    public override string ToString() => Lines > 1 ? $"{Id} (pan {Pan:0.##}, {Lines} lines)" : $"{Id} (pan {Pan:0.##})";
}

/// <summary>
/// One net for everything spoken: the game's voice lines and radio sequences and every mod's lines. Lines go on channels
/// (<see cref="Channel"/>; the main one if a line names none), each with its side and its number of lines on air at once; one
/// speaker is never on air twice; the most urgent waits first; mod buses with <see cref="SoundBus.Duck"/> get quieter while a line
/// is on air. The game's own lines are not held back (a mod that wants them on its net takes them over:
/// <see cref="KeelAudio.TakeOver"/> on <see cref="SoundPoints.VoiceLine"/>); a mod's line waits for them unless it says otherwise.
/// </summary>
public sealed class SpeechNet
{
    /// <summary>The channel of lines that name none: in the middle, one line at a time.</summary>
    public const string Main = "main";

    private const int MostLines = 8;

    private readonly SpeechQueue<SpeechHandle> queue = new();
    private readonly List<SpeechHandle> onAir = new();
    private readonly Dictionary<string, SpeechChannel> channels = new(StringComparer.OrdinalIgnoreCase) { [Main] = new SpeechChannel(Main) };
    private readonly Action<string> warn;
    private bool gameSpeaking;

    internal SpeechNet(Action<string> warn) => this.warn = warn;

    /// <summary>Seconds the net stood still in pauses with every sound held.</summary>
    internal float Stood;

    /// <summary>The net's own clock: real time without the pauses it stood still in.</summary>
    internal float Now => Time.unscaledTime - Stood;

    /// <summary>A mod's line is on air.</summary>
    public bool Speaking => onAir.Count > 0;

    /// <summary>The game speaks one of its own voice lines or plays a radio sequence (read while mod lines wait).</summary>
    public bool GameSpeaking => gameSpeaking;

    /// <summary>Lines waiting.</summary>
    public int Waiting => queue.Count;

    public IReadOnlyCollection<SpeechChannel> Channels => channels.Values;

    /// <summary>
    /// Makes a channel or sets it anew: <paramref name="pan"/> left (-1) to right (1), <paramref name="lines"/> on air at once
    /// (1 to 8), <paramref name="spread"/> how far lines on air together move apart, <paramref name="stagger"/> seconds before a
    /// line may join one on air. Channels are shared by id: name yours after your mod (<c>radionet.left</c>); <see cref="Main"/> can be set too.
    /// </summary>
    public SpeechChannel Channel(string id, float pan = 0f, int lines = 1, float spread = 0f, float stagger = 0f)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("A channel needs an id.", nameof(id));
        if (!channels.TryGetValue(id, out SpeechChannel c))
            channels[id] = c = new SpeechChannel(id.Trim());
        c.Pan = Math.Max(-1f, Math.Min(1f, pan));
        c.Lines = Math.Max(1, Math.Min(MostLines, lines));
        c.Spread = Math.Max(0f, Math.Min(1f, spread));
        c.Stagger = Math.Max(0f, stagger);
        return c;
    }

    /// <summary>Puts a line on the net. Returns null and logs why when it has no clip or Keel Audio is not running.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public SpeechHandle Say(SpeechLine line)
    {
        string owner = KeelAudio.Owner(Assembly.GetCallingAssembly());
        if (line?.Clips == null || !line.Clips.Any(c => c != null))
        {
            warn($"{owner} said a line with no clip.");
            return null;
        }
        if (AudioHost.Current == null)
        {
            warn($"{owner} said a line, but Keel Audio is not running.");
            return null;
        }
        var handle = new SpeechHandle(line, owner);
        SpeechHandle replaced = queue.Add(handle, line.Priority, Now, line.StaleAfter, line.RepeatKey, line.CutIn);
        replaced?.Close(SpeechState.Dropped);
        return handle;
    }

    /// <summary>Takes back every line of the calling mod, waiting or on air.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Clear()
    {
        string owner = KeelAudio.Owner(Assembly.GetCallingAssembly());
        foreach (SpeechHandle h in queue.Values.Concat(onAir).Where(h => h.Owner == owner).ToList())
            Finish(h, SpeechState.Cancelled);
    }

    internal void Finish(SpeechHandle h, SpeechState state)
    {
        if (h.Done)
            return;
        queue.Remove(h);
        if (onAir.Remove(h))
        {
            h.Sound?.Stop();
            if (onAir.Count == 0)
                AudioHost.Current?.Player.ApplyAll();     // the ducked buses come back
        }
        h.Close(state);
    }

    internal void Tick(float now)
    {
        foreach (SpeechHandle h in onAir.ToList())
            Advance(h, now);
        if (queue.Count == 0)
            return;
        foreach (SpeechHandle stale in queue.DropStale(now))
            stale.Close(SpeechState.Dropped);
        gameSpeaking = ReadGame();
        SpeechHandle cut = queue.ToCut(onAir.Where(h => !h.Line.Shielded), h => h.Line.Priority, Holds);
        if (cut != null)
            Finish(cut, SpeechState.Cut);
        while (Start(now))
        {
        }
    }

    // Does a line on air keep a waiting one off the air? While its speaker talks only that line does (stopping others would not
    // help, and a channel with room does not either: a speaker is never on air twice); else every line of its full channel.
    private bool Holds(SpeechHandle on, SpeechHandle waiting)
    {
        if (OnAirNow(waiting.Line.Speaker))
            return on.Line.Speaker == waiting.Line.Speaker;
        SpeechChannel c = ChannelOf(waiting);
        return ChannelOf(on) == c && onAir.Count(h => ChannelOf(h) == c) >= c.Lines;
    }

    // One waiting line on air, if one may go: room on its channel, the game quiet (or it does not wait), its speaker not on air.
    private bool Start(float now)
    {
        SpeechHandle next = queue.Next(h => (!h.Line.WaitForGame || !gameSpeaking) && Room(ChannelOf(h), now) && !OnAirNow(h.Line.Speaker));
        if (next == null)
            return false;
        SpeechChannel c = ChannelOf(next);
        next.Slot = FreeSlot(c);
        c.JoinAt = now + c.Stagger * UnityEngine.Random.Range(0.6f, 1.4f);
        onAir.Add(next);
        next.NextAt = now;
        next.Aired();
        if (onAir.Count == 1)
            AudioHost.Current?.Player.ApplyAll();     // duck the other buses
        Advance(next, now);
        return true;
    }

    private SpeechChannel ChannelOf(SpeechHandle h) =>
        h.Line.Channel != null && channels.TryGetValue(h.Line.Channel, out SpeechChannel c) ? c : channels[Main];

    private bool Room(SpeechChannel c, float now)
    {
        int on = onAir.Count(h => ChannelOf(h) == c);
        return on == 0 || (on < c.Lines && now >= c.JoinAt);
    }

    private int FreeSlot(SpeechChannel c)
    {
        int slot = 0;
        while (onAir.Any(h => ChannelOf(h) == c && h.Slot == slot))
            slot++;
        return slot;
    }

    private bool OnAirNow(Component speaker) => speaker != null && onAir.Any(h => h.Line.Speaker == speaker);

    // The next clip once the one before ended and its gap passed; done after the last.
    private void Advance(SpeechHandle h, float now)
    {
        if (h.Sound != null && h.Sound.Playing)
            return;
        if (h.Sound != null)
        {
            h.Sound = null;
            h.NextAt = now + h.Line.Gap;
        }
        if (now < h.NextAt)
            return;
        AudioClip[] clips = h.Line.Clips;
        if (h.Next < clips.Length && clips[h.Next] == null)
        {
            h.Next++;
            h.NextAt = now + h.Line.Gap;
            return;
        }
        if (h.Next == clips.Length && h.Line.PauseAfter > 0f)
        {
            h.Next++;
            h.NextAt = now + h.Line.PauseAfter;
            return;
        }
        if (h.Next >= clips.Length)
        {
            Finish(h, SpeechState.Spoken);
            return;
        }
        h.Sound = AudioHost.Current?.Play(Request(h.Line, clips[h.Next++], h.Volume, ChannelOf(h).PanOf(h.Slot)), h.Owner);
        if (h.Sound != null)
            h.Sound.Speech = true;
    }

    private static SoundRequest Request(SpeechLine line, AudioClip clip, float volume, float side) => new()
    {
        Clip = clip,
        Bus = line.Bus,
        ModBus = line.ModBus,
        Volume = line.Volume * volume,
        Pan = Math.Max(-1f, Math.Min(1f, side + line.Pan)),
        ThroughPause = line.ThroughPause,
        Follow = line.AtSpeaker && line.Speaker != null ? line.Speaker.transform : null,
    };

    // The game's own voice channels and radio sequence player, read only while mod lines wait.
    private static bool ReadGame()
    {
        foreach (object channel in GameTypes.Items(GameTypes.Single("SeaPower.VoiceMessage"), "_channels"))
            if (GameTypes.Source(channel, "Source") is AudioSource s && s != null && s.isPlaying)
                return true;
        return GameTypes.Member(GameTypes.Single("SeaPower.RadioSequencePlayer"), "_active") != null;
    }

    internal IEnumerable<string> Describe()
    {
        if (channels.Count > 1 || channels[Main].Lines > 1)
            yield return "channels: " + string.Join(", ", channels.Values);
        foreach (SpeechHandle h in onAir)
            yield return $"on air ({ChannelOf(h).Id}): {h.Owner}: {h.Line.Text ?? h.Line.Clips.FirstOrDefault(c => c != null)?.name}";
        foreach (IGrouping<string, SpeechHandle> g in queue.Values.GroupBy(h => h.Owner))
            yield return $"waiting: {g.Key}: {g.Count()}";
    }
}
