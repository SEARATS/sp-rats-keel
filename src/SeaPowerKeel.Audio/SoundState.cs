using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>What changed in <see cref="SoundState"/>.</summary>
public enum SoundStateChange
{
    Paused,
    Underwater,
    TimeCompression,
    Replay,
    /// <summary>A mission finished loading, or began to unload.</summary>
    Mission,
    /// <summary>The listener moved to another unit (the camera's unit changed).</summary>
    Listener,
}

/// <summary>
/// The game's state as sound sees it (<see cref="KeelAudio.State"/>): read it any time, or get a call when it changes. Keel reads
/// it from the game once per frame, only while some mod listens for changes.
/// </summary>
public sealed class SoundState
{
    private readonly Observers<SoundStateChange> changes;

    internal SoundState(Action<string> warn) => changes = new Observers<SoundStateChange>(warn);

    /// <summary>The game is paused.</summary>
    public bool Paused { get; internal set; }

    /// <summary>The camera is under water: the game muffles the Effects and Environment buses.</summary>
    public bool Underwater { get; internal set; }

    /// <summary>The game's time compression (1 = real time). The game's sounds keep their pitch at every speed.</summary>
    public float TimeCompression { get; internal set; } = 1f;

    /// <summary>The game plays back a replay.</summary>
    public bool Replay { get; internal set; }

    /// <summary>A mission is loaded and running (false in the menus, while loading and while unloading).</summary>
    public bool InMission { get; internal set; }

    /// <summary>The game's audio listener (null outside a mission).</summary>
    public Transform Listener { get; internal set; }

    /// <summary>The unit the listener sits on: the game's own component, or null.</summary>
    public Component ListenerUnit { get; internal set; }

    /// <summary>Calls the handler with each change. Dispose to stop.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable OnChange(Action<SoundStateChange> handler) => changes.Add(PointNames.All, handler, KeelAudio.Owner(Assembly.GetCallingAssembly()));

    internal bool Watched => changes.Count > 0;

    internal void Raise(SoundStateChange change) => changes.Raise("state", change);

    internal IEnumerable<string> Describe() => changes.Describe();
}
