using UnityEngine;

namespace SeaPowerKeel.Audio.Playing;

/// <summary>One pooled source playing one <see cref="SoundHandle"/>: waits for its sound to arrive, follows its unit, ends.</summary>
internal sealed class Voice(AudioSource source, Player player)
{
    private const float SpeedOfSound = 343f;   // m/s in air, the speed the game's own arrival delay uses

    /// <summary>Metres in one Unity unit of the game's world (the game's own factor).</summary>
    internal const float MetresPerUnit = 67.200066f;

    private SoundHandle handle;
    private float wait;              // seconds until the sound arrives
    private bool started;
    private bool held;               // stands still with everything else (Player.Hold)

    public AudioSource Source => source;

    public SoundHandle Handle => handle;

    public void Begin(SoundHandle h, Transform listener)
    {
        handle = h;
        h.Voice = this;
        SoundRequest r = h.Request;
        source.clip = r.Clip;
        if (r.Clip == null)
            source.resource = r.Resource;
        source.outputAudioMixerGroup = r.ModBus != null ? r.ModBus.Group : KeelAudio.Buses.Group(r.Bus);
        source.priority = r.ModBus != null ? SoundBus.SourcePriority(r.ModBus.Priority) : 128;
        source.loop = r.Loop;
        source.ignoreListenerPause = r.ThroughPause;
        bool placed = r.Position.HasValue || r.Follow != null;
        source.spatialBlend = placed ? 1f : 0f;
        source.panStereo = placed ? 0f : r.Pan;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = r.MinDistance / MetresPerUnit;
        source.maxDistance = r.MaxDistance / MetresPerUnit;
        source.transform.position = Place();
        wait = placed && r.SpeedOfSound && listener != null
            ? Vector3.Distance(source.transform.position, listener.position) * MetresPerUnit / SpeedOfSound
            : 0f;
        started = false;
        Apply();
    }

    public void Hold(bool on)
    {
        if (held == on)
            return;
        held = on;
        if (!started)
            return;
        if (on)
            source.Pause();
        else
            source.UnPause();
    }

    public void Apply()
    {
        if (handle == null)
            return;
        SoundBus modBus = handle.Request.ModBus;
        float bus = modBus == null ? 1f : modBus.Volume * (KeelAudio.Speech.Speaking && !handle.Speech ? modBus.Duck : 1f);
        source.volume = handle.Volume * bus;
        source.pitch = handle.Pitch;
    }

    /// <summary>
    /// One frame of game time (the arrival delay runs faster under time compression, as the game's own does): false once the
    /// sound is over and the source went back to the pool.
    /// </summary>
    public bool Tick(float seconds, bool paused)
    {
        if (handle == null)
            return false;
        paused &= !handle.Request.ThroughPause;
        if (handle.Request.Follow != null)
            source.transform.position = handle.Request.Follow.position;
        if (held)
            return true;
        if (!started)
        {
            if (!paused)
                wait -= seconds;
            if (wait > 0f)
                return true;
            source.Play();
            started = true;
            return true;
        }
        if (!source.isPlaying && !paused && !handle.Request.Loop)
        {
            End();
            return false;
        }
        return true;
    }

    public void End()
    {
        if (handle == null)
            return;
        source.Stop();
        held = false;
        source.clip = null;
        source.resource = null;
        SoundHandle ended = handle;
        handle.Voice = null;
        handle = null;
        player.Release(this);
        ended.Ended();
    }

    private Vector3 Place()
    {
        SoundRequest r = handle.Request;
        return r.Follow != null ? r.Follow.position : r.Position ?? Vector3.zero;
    }
}
