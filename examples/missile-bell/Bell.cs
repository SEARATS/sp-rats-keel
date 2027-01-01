using SeaPowerKeel.Audio;
using UnityEngine;

namespace MissileBell;

// Everything that touches Keel Audio is in here. No Harmony patch: Keel knows where the game raises its missile alert.
internal static class Bell
{
    private const float QuietSeconds = 10f;

    private static SoundBus bus;
    private static AudioClip bell;
    private static float nextRing;

    public static void Start()
    {
        if (!KeelAudio.Running)
        {
            Debug.LogWarning("Missile Bell: Keel Audio is not running, no bell");
            return;
        }
        bus = KeelAudio.Buses.Register("com.you.missilebell.bell", "Missile Bell", GameBus.Effects);
        bell = MakeBell();
        KeelAudio.Events.On(GameEventKind.MissionStarted, _ => nextRing = 0f);
        KeelAudio.Events.On(GameEventKind.MissileInbound, Ring);
        Debug.Log("Missile Bell is ready");
    }

    // A salvo raises one alert per missile: one bell is enough for all of them.
    private static void Ring(GameEvent alert)
    {
        if (Time.realtimeSinceStartup < nextRing)
            return;
        nextRing = Time.realtimeSinceStartup + QuietSeconds;
        KeelAudio.Play(new SoundRequest { Clip = bell, ModBus = bus });
        Debug.Log($"Missile Bell rings for {(alert.Unit != null ? alert.Unit.name : "a unit")}");
    }

    // Two fading tones, so the example needs no sound file. From a file: KeelAudio.Clips.Load(path, clip => bell = clip)
    private static AudioClip MakeBell()
    {
        const int rate = 44100;
        var samples = new float[rate];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float tone = Mathf.Sin(2f * Mathf.PI * 880f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 2217f * t);
            samples[i] = 0.3f * tone * Mathf.Exp(-5f * t);
        }
        AudioClip clip = AudioClip.Create("missile-bell", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
