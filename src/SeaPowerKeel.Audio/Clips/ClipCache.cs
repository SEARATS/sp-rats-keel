using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SeaPowerKeel.Audio.Clips;

/// <summary>
/// Clips loaded from files, shared by every mod: one load per file, kept within a memory budget. Loading runs as a coroutine on
/// Keel Audio's host object, so the callback comes on the main thread.
/// </summary>
internal sealed class ClipCache(MonoBehaviour host, long budgetBytes, Action<string> warn, Func<AudioClip, bool> playing)
{
    private readonly Dictionary<string, AudioClip> loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Action<AudioClip>>> waiting = new(StringComparer.OrdinalIgnoreCase);
    private readonly ClipBudget budget = new(budgetBytes);
    private readonly Dictionary<AudioClip, int> held = new();    // clips a mod keeps for a while (a call being built): never unloaded

    public long UsedBytes => budget.Used;

    public int Count => loaded.Count;

    public AudioClip Cached(string path)
    {
        string key = Key(path);
        if (key == null || !loaded.TryGetValue(key, out AudioClip clip) || clip == null)
            return null;
        budget.Touch(key);
        return clip;
    }

    public void Load(string path, Action<AudioClip> done)
    {
        string key = Key(path);
        AudioType type = key == null ? AudioType.UNKNOWN : TypeOf(key);
        if (type == AudioType.UNKNOWN)
        {
            warn($"Cannot load '{path}': Keel Audio reads .wav, .ogg and .mp3 files.");
            done?.Invoke(null);
            return;
        }
        AudioClip hit = Cached(key);
        if (hit != null)
        {
            done?.Invoke(hit);
            return;
        }
        if (waiting.TryGetValue(key, out List<Action<AudioClip>> callers))
        {
            callers.Add(done);
            return;
        }
        waiting[key] = new List<Action<AudioClip>> { done };
        host.StartCoroutine(Fetch(key, type));
    }

    private IEnumerator Fetch(string key, AudioType type)
    {
        AudioClip clip = null;
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(key).AbsoluteUri, type))
        {
            if (request.downloadHandler is DownloadHandlerAudioClip clipHandler)
            {
                clipHandler.compressed = false;     // decoded: a mod may read and process the samples (GetData)
                clipHandler.streamAudio = false;
            }
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                clip = DownloadHandlerAudioClip.GetContent(request);
            else
                warn($"Cannot load '{key}': {request.error}");
        }
        if (clip != null)
        {
            clip.name = Path.GetFileNameWithoutExtension(key);
            loaded[key] = clip;
            budget.Add(key, (long)clip.samples * clip.channels * 2);   // decoded 16-bit samples
            FitBudget();
        }
        List<Action<AudioClip>> callers = waiting[key];
        waiting.Remove(key);
        foreach (Action<AudioClip> done in callers)
        {
            try { done?.Invoke(clip); }
            catch (Exception ex) { warn($"A clip callback for '{key}' threw: {ex.Message}"); }
        }
    }

    // A clip that some source still plays stays, even over the budget; the rest go least recently asked for first.
    private void FitBudget()
    {
        foreach (string key in budget.Over(k => loaded.TryGetValue(k, out AudioClip c) && c != null && (playing(c) || held.ContainsKey(c))))
        {
            if (loaded.TryGetValue(key, out AudioClip clip) && clip != null)
                UnityEngine.Object.Destroy(clip);
            loaded.Remove(key);
            budget.Remove(key);
        }
    }

    /// <summary>Keeps a loaded clip from being unloaded until the result is disposed (counted: several holds, several disposes).</summary>
    public IDisposable Hold(AudioClip clip)
    {
        if (clip == null)
            return new Release(null);
        held.TryGetValue(clip, out int n);
        held[clip] = n + 1;
        return new Release(() =>
        {
            if (!held.TryGetValue(clip, out int left))
                return;
            if (left <= 1)
                held.Remove(clip);
            else
                held[clip] = left - 1;
        });
    }

    private sealed class Release(Action release) : IDisposable
    {
        private Action release = release;

        public void Dispose()
        {
            release?.Invoke();
            release = null;
        }
    }

    private static string Key(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try { return Path.GetFullPath(path); }
        catch (Exception) { return null; }
    }

    internal static AudioType TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".wav" => AudioType.WAV,
        ".ogg" => AudioType.OGGVORBIS,
        ".mp3" => AudioType.MPEG,
        _ => AudioType.UNKNOWN,
    };
}
