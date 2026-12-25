using System;
using System.Collections.Generic;
using SeaPowerKeel.Audio.Clips;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>
/// Clips for every mod (<see cref="KeelAudio.Clips"/>): the game's own, files from a mod's folder through one shared cache, and
/// clips a mod made itself.
/// </summary>
public sealed class SoundClips
{
    private readonly Dictionary<string, AudioClip> game = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioClip> given = new(StringComparer.Ordinal);
    private readonly Action<string> warn;
    internal ClipCache Cache;     // set when Keel Audio starts: loading needs its host object

    internal SoundClips(Action<string> warn) => this.warn = warn;

    /// <summary>
    /// A clip the game ships, by its path in the game's resources (<c>audio/alarms/Alarm01</c>), also the many it ships and
    /// never plays; null when there is none. The game keeps these loaded; never destroy one.
    /// </summary>
    public AudioClip Game(string resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath))
            return null;
        if (game.TryGetValue(resourcePath, out AudioClip known) && known != null)
            return known;
        AudioClip clip = Resources.Load<AudioClip>(resourcePath);
        if (clip != null)
            game[resourcePath] = clip;
        return clip;
    }

    /// <summary>
    /// Loads a .wav, .ogg or .mp3 file once for all mods and calls <paramref name="done"/> on the main thread with the clip, or with
    /// null when it cannot be read (the reason is in the log). Keel may unload a clip nobody asked for in a while once the cache
    /// is full: keep the path, and ask again (<see cref="Cached"/>) each time you play it.
    /// </summary>
    public void Load(string path, Action<AudioClip> done)
    {
        if (Cache == null)
        {
            warn($"Cannot load '{path}': Keel Audio has not started.");
            done?.Invoke(null);
            return;
        }
        Cache.Load(path, done);
    }

    /// <summary>
    /// Keeps a clip from <see cref="Load"/> loaded until the result is disposed: for a sound a mod builds from several files
    /// (a radio call), so none goes while the others load. Loaded clips are decoded, so <c>GetData</c> works on them.
    /// </summary>
    public IDisposable Hold(AudioClip clip) => Cache != null ? Cache.Hold(clip) : throw new InvalidOperationException("Keel Audio has not started.");

    /// <summary>A file's clip when it is loaded already, else null (then <see cref="Load"/> it).</summary>
    public AudioClip Cached(string path) => Cache?.Cached(path);

    /// <summary>Keeps a clip the mod made itself (decoded from its own pack ...) under a key, for <see cref="Get"/>. Never unloaded.</summary>
    public void Add(string key, AudioClip clip)
    {
        if (string.IsNullOrEmpty(key))
            throw new ArgumentException("A clip needs a key.", nameof(key));
        given[key] = clip;
    }

    /// <summary>A clip given with <see cref="Add"/>, or null.</summary>
    public AudioClip Get(string key) => key != null && given.TryGetValue(key, out AudioClip clip) ? clip : null;

    internal string Describe() => Cache == null ? "not started"
        : $"{Cache.Count} files loaded ({Cache.UsedBytes / (1024 * 1024)} MB), {given.Count} clips given by mods, {game.Count} game clips asked for";
}
