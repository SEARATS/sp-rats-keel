using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Audio.Clips;
using SeaPowerKeel.Audio.Observing;
using SeaPowerKeel.Audio.Playing;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Keel Audio's object in the game, never destroyed: once per frame it reads the game's state, runs the watchers someone needs,
/// looks at the watched sources and moves the mods' own sounds on. With no mod using Keel Audio a frame costs one check.
/// </summary>
internal sealed class AudioHost : MonoBehaviour
{
    private const long ClipBudget = 256L * 1024 * 1024;   // decoded size of loaded files: about 25 minutes of stereo sound

    internal static AudioHost Current { get; private set; }

    internal static readonly SourceRegistry Registry = new();

    private readonly StateWatcher state = new();
    private readonly List<Watcher> running = new();
    private readonly Dictionary<string, int> failures = new();
    private Catalogue catalogue;
    private Player player;
    private string stateMissing;
    private int chooseAt;

    internal Catalogue Catalogue => catalogue;

    internal Player Player => player;

    internal string StateMissing => stateMissing;

    internal void Begin(Catalogue c)
    {
        catalogue = c;
        player = new Player(transform);
        KeelAudio.Clips.Cache = new ClipCache(this, ClipBudget, KeelAudio.Warn, clip => player.Plays(clip));
        stateMissing = state.Missing();
        Current = this;
    }

    internal SoundHandle Play(SoundRequest request, string owner) => player.Play(request, owner, KeelAudio.State.Listener);

    internal void BusChanged(SoundBus bus) => player.BusChanged(bus);

    internal IEnumerable<string> Failures() => failures.Select(f => $"{f.Key} failed {f.Value} time(s), see the log");

    private void Update()
    {
        if (Used() && stateMissing == null)
        {
            Guard("state", state.Tick);
            if (AudioExtras.QuietInPause || PauseSound.Held)
                Guard("pause", () => PauseSound.Tick(AudioExtras.QuietInPause));
        }
        if (Time.frameCount >= chooseAt)
        {
            chooseAt = Time.frameCount + 60;
            running.Clear();
            running.AddRange(catalogue.Watchers.Where(w => w.Missing() == null && w.Wanted()));
        }
        foreach (Watcher w in running)
            Guard(w.GetType().Name, w.Tick);
        if (player.Busy > 0)
            Guard("player", () => player.Tick(Time.deltaTime, KeelAudio.State.Paused));
        if (KeelAudio.Speech.Speaking || KeelAudio.Speech.Waiting > 0)
            Guard("speech", SpeechTick);
    }

    // The net's clock stands still with the held sounds: no line gets stale in a pause, and gaps and turns last as long as ever.
    private static void SpeechTick()
    {
        if (PauseSound.Held)
            KeelAudio.Speech.Stood += Time.unscaledDeltaTime;
        else
            KeelAudio.Speech.Tick(KeelAudio.Speech.Now);
    }

    // After every Update: the game has written its sources for this frame, so the mods' rules go on top of it.
    private void LateUpdate()
    {
        if (Registry.Count > 0)
            Guard("sources", Registry.Poll);
    }

    // The game's state is read only while something depends on it: an observer, a game event handler, a sound playing.
    private bool Used() =>
        KeelAudio.State.Watched || KeelAudio.Sounds.Count > 0 || SoundRules.Count > 0 || KeelAudio.Events.Handlers.Count > 0 || player.Busy > 0
        || AudioExtras.QuietInPause || PauseSound.Held;

    // One part failing (a game build that changed under a watcher) leaves the others running; the first error is logged.
    private void Guard(string part, Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            failures.TryGetValue(part, out int n);
            failures[part] = n + 1;
            if (n == 0)
                AudioPart.Host.Log.Error($"Audio: {part} failed ({ex.GetType().Name}: {ex.Message}); further errors are only counted.\n{ex.StackTrace}");
        }
    }

    private void OnDestroy()
    {
        if (Current == this)
            Current = null;
    }
}
