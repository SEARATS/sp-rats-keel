using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SeaPowerKeel.Audio.Playing;

/// <summary>
/// Plays mod sounds on pooled sources under Keel Audio's host object. The host is never destroyed, so a source survives
/// mission changes; a followed unit that goes away only stops the following.
/// </summary>
internal sealed class Player(Transform host)
{
    private readonly Stack<Voice> free = new();
    private readonly List<Voice> busy = new();
    private int made;

    private bool held;

    public int Busy => busy.Count;

    public int Made => made;

    public SoundHandle Play(SoundRequest request, string owner, Transform listener)
    {
        var handle = new SoundHandle(request, owner);
        Voice voice = free.Count > 0 ? free.Pop() : New();
        busy.Add(voice);
        voice.Begin(handle, listener);
        voice.Hold(held);
        return handle;
    }

    public void Tick(float seconds, bool paused)
    {
        // Backwards: a voice that ends leaves the list.
        for (int i = busy.Count - 1; i >= 0; i--)
            busy[i].Tick(seconds, paused);
    }

    /// <summary>Every sound stands still where it is, also one that plays through a pause, or goes on.</summary>
    public void Hold(bool on)
    {
        held = on;
        foreach (Voice v in busy)
            v.Hold(on);
    }

    public void BusChanged(SoundBus bus)
    {
        foreach (Voice v in busy.Where(v => v.Handle?.Request.ModBus == bus))
            v.Apply();
    }

    /// <summary>Every playing sound takes its volume again (the speech net started or ended: ducking).</summary>
    public void ApplyAll()
    {
        foreach (Voice v in busy)
            v.Apply();
    }

    public bool Plays(AudioClip clip) => busy.Any(v => v.Source.clip == clip);

    public IEnumerable<string> Owners() => busy.Where(v => v.Handle != null).GroupBy(v => v.Handle.Owner).Select(g => $"{g.Key}: {g.Count()}");

    internal void Release(Voice voice)
    {
        busy.Remove(voice);
        free.Push(voice);
    }

    private Voice New()
    {
        var go = new GameObject($"Keel Audio voice {++made}");
        go.transform.SetParent(host, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        return new Voice(source, this);
    }
}
