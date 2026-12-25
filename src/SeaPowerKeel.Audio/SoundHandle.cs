using System;
using SeaPowerKeel.Audio.Playing;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>A sound started with <see cref="KeelAudio.Play"/>. It ends by itself unless it loops; <see cref="Stop"/> ends it now.</summary>
public sealed class SoundHandle
{
    private float volume, pitch;

    internal SoundHandle(SoundRequest request, string owner)
    {
        Request = request;
        Owner = owner;
        volume = request.Volume;
        pitch = request.Pitch;
    }

    internal SoundRequest Request { get; }

    internal string Owner { get; }

    internal Voice Voice;

    /// <summary>A clip of the speech net: the one sound the other buses duck for.</summary>
    internal bool Speech;

    /// <summary>True from <see cref="KeelAudio.Play"/> until it ends or is stopped (also while it waits for its sound to arrive).</summary>
    public bool Playing => Voice != null;

    /// <summary>The source it plays on, or null once it ended. Keel reuses sources: never keep this past the end.</summary>
    public AudioSource Source => Voice?.Source;

    public float Volume
    {
        get => volume;
        set
        {
            volume = Math.Max(0f, value);
            Voice?.Apply();
        }
    }

    public float Pitch
    {
        get => pitch;
        set
        {
            pitch = value;
            Voice?.Apply();
        }
    }

    public void Stop() => Voice?.End();

    /// <summary>Called once when it ends by itself or is stopped.</summary>
    public event Action<SoundHandle> OnEnd;

    internal void Ended() => OnEnd?.Invoke(this);
}
