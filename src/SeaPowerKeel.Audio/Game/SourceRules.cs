using System;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;
using UnityEngine.Audio;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// What the game wants from one of its sources, told apart from what Keel wrote there. The game sets volume, pitch, mute and
/// clip from many places, some every frame; Keel writes over them for a mod's rule. A value that differs from what Keel wrote
/// last is the game's new one, so a rule keeps working on top of the game (an engine shaped to half volume still follows its thrust).
/// </summary>
internal sealed class GameSide
{
    private float wroteVolume = float.NaN, wrotePitch = float.NaN;
    private int wroteMute = -1;          // -1 = never, 0 = false, 1 = true
    private AudioClip wroteClip;

    public float Volume { get; private set; }
    public float Pitch { get; private set; } = 1f;
    public bool Mute { get; private set; }
    public AudioClip Clip { get; private set; }

    public void Read(AudioSource s)
    {
        if (s.volume != wroteVolume)     // NaN equals nothing: never written means always the game's
            Volume = s.volume;
        if (s.pitch != wrotePitch)
            Pitch = s.pitch;
        if (wroteMute < 0 || s.mute != (wroteMute == 1))
            Mute = s.mute;
        if (wroteClip == null || s.clip != wroteClip)
        {
            Clip = s.clip;
            wroteClip = null;
        }
    }

    /// <summary>The game lets it be heard: playing, not muted by the game, above zero volume.</summary>
    public bool Audible(AudioSource s) => s.isPlaying && !Mute && Volume > 0.001f && s.enabled;

    /// <summary>A pooled copy the game made with a clip Keel had swapped in: the game's own clip was <paramref name="original"/>.</summary>
    public void Swapped(AudioSource s, AudioClip original)
    {
        Read(s);
        Clip = original;
        wroteClip = s.clip;
    }

    public void WriteVolume(AudioSource s, float v)
    {
        s.volume = v;
        wroteVolume = s.volume;
    }

    public void WritePitch(AudioSource s, float p)
    {
        s.pitch = p;
        wrotePitch = s.pitch;
    }

    public void WriteMute(AudioSource s, bool m)
    {
        s.mute = m;
        wroteMute = m ? 1 : 0;
    }

    public void WriteClip(AudioSource s, AudioClip c)
    {
        s.clip = c;
        wroteClip = c;
    }

    /// <summary>Gives the source back the game's values wherever Keel wrote its own.</summary>
    public void Restore(AudioSource s)
    {
        if (!float.IsNaN(wroteVolume))
            s.volume = Volume;
        if (!float.IsNaN(wrotePitch))
            s.pitch = Pitch;
        if (wroteMute >= 0)
            s.mute = Mute;
        if (wroteClip != null && s.clip == wroteClip)
            s.clip = Clip;
        wroteVolume = wrotePitch = float.NaN;
        wroteMute = -1;
        wroteClip = null;
    }
}

/// <summary>
/// The mods' rules for one of the game's sounds while it plays: decided when it starts, kept up every frame, put back when it
/// stops (or when a rule comes or goes).
/// </summary>
internal sealed class Ruling
{
    private const int FightsBeforeGivingUp = 4;   // the game set its clip back this often within FightWindow seconds
    private const float FightWindow = 2f;

    private AudioClip replacement;
    private bool muted;
    private SoundShape shape;
    private AudioMixerGroup group;
    private float minDistance, maxDistance;
    private SoundRequest layerRequest;
    private SoundHandle layer;
    private TakenSound taken;
    private int fights;
    private float fightsSince;
    private bool gaveUp;

    public static Ruling Decide(SoundEvent sound, AudioSource s, GameSide game, bool swapped)
    {
        var r = new Ruling();
        string name = sound.Name;
        if (swapped)
            r.replacement = s.clip;
        else
            r.Choose(sound, s, game);
        r.muted = SoundRules.Takes(name, SoundVerb.Mute) && SoundRules.Mute.First(name, sound);
        if (SoundRules.Takes(name, SoundVerb.Shape))
            r.Shape(SoundRules.Shape.First(name, sound), s);
        if (SoundRules.Takes(name, SoundVerb.Layer))
            r.Layer(SoundRules.Layer.First(name, sound), s, game);
        if (SoundRules.Takes(name, SoundVerb.TakeOver))
            r.TakeOver(SoundRules.TakeOver.First(name, sound), sound, game);
        return r;
    }

    /// <summary>The game set another clip while it plays: choose again, unless the game keeps undoing the choice.</summary>
    public void ClipChanged(SoundEvent sound, AudioSource s, GameSide game)
    {
        if (gaveUp || replacement == null)
            return;
        float now = Time.unscaledTime;
        if (now - fightsSince > FightWindow)
        {
            fights = 0;
            fightsSince = now;
        }
        if (++fights > FightsBeforeGivingUp)
        {
            gaveUp = true;
            replacement = null;
            KeelAudio.Warn($"the game keeps setting its own clip on {sound.Name} ({sound.Key}): Replace stands down for this sound.");
            return;
        }
        Choose(sound, s, game);
    }

    /// <summary>Every frame while it plays: the game may have set its values again.</summary>
    public void Enforce(AudioSource s, GameSide game)
    {
        if (shape != null)
        {
            game.WriteVolume(s, Math.Min(1f, game.Volume * shape.Volume * (shape.ModBus?.Volume ?? 1f)));
            game.WritePitch(s, game.Pitch * shape.Pitch);
        }
        if (muted || taken != null)
            game.WriteMute(s, true);
        if (layer != null && layer.Playing)
            layer.Volume = layerRequest.Volume * game.Volume;
        if (taken != null)
            Hand(taken, game);
    }

    public void Release(AudioSource s, GameSide game)
    {
        layer?.Stop();
        layer = null;
        taken?.End();
        taken = null;
        if (shape != null && s != null)
        {
            s.outputAudioMixerGroup = group;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
        }
        if (s != null)
            game.Restore(s);
    }

    private void Choose(SoundEvent sound, AudioSource s, GameSide game)
    {
        if (!SoundRules.Takes(sound.Name, SoundVerb.Replace))
            return;
        replacement = SoundRules.Replace.First(sound.Name, sound);
        if (replacement == null || s.clip == replacement)
            return;
        bool wasPlaying = s.isPlaying;
        game.WriteClip(s, replacement);
        if (wasPlaying)
            s.Play();     // the swap comes in the frame the sound started: heard from its start
    }

    private void Shape(SoundShape given, AudioSource s)
    {
        if (given == null)
            return;
        shape = given;
        group = s.outputAudioMixerGroup;
        minDistance = s.minDistance;
        maxDistance = s.maxDistance;
        if (given.MinDistance.HasValue)
            s.minDistance = given.MinDistance.Value / Playing.Voice.MetresPerUnit;
        if (given.MaxDistance.HasValue)
            s.maxDistance = given.MaxDistance.Value / Playing.Voice.MetresPerUnit;
        if (given.ModBus != null)
            s.outputAudioMixerGroup = given.ModBus.Group;
    }

    private void Layer(SoundRequest given, AudioSource s, GameSide game)
    {
        if (given == null || AudioHost.Current == null)
            return;
        layerRequest = given;
        SoundRequest placed = given.Copy();
        if (placed.Follow == null && !placed.Position.HasValue)
            placed.Follow = s.transform;
        placed.Volume = given.Volume * game.Volume;
        layer = AudioHost.Current.Play(placed, "layer");
    }

    private void TakeOver(Action<TakenSound> taker, SoundEvent sound, GameSide game)
    {
        if (taker == null)
            return;
        taken = new TakenSound(sound);
        Hand(taken, game);
        try
        {
            taker(taken);
        }
        catch (Exception ex)
        {
            KeelAudio.Warn($"a mod's Take over of {sound.Name} threw ({ex.GetType().Name}: {ex.Message}).");
        }
    }

    private static void Hand(TakenSound t, GameSide game)
    {
        t.GameVolume = game.Volume;
        t.GamePitch = game.Pitch;
        t.GameClip = game.Clip;
        t.Playing = true;
    }
}
