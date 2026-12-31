using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Keel extra "Everything goes quiet in pause": while the game is paused no sound plays, and each goes on where it stopped. The
/// game's own option (Mute Sound When Paused) leaves out its voice lines, its radio sequences and every sound a mod plays through
/// the pause; those are held here too. The replay runs its own sound while the mission stands still, so it is left alone.
/// </summary>
internal static class PauseSound
{
    private const string Voice = "SeaPower.VoiceMessage", Radio = "SeaPower.RadioSequencePlayer", Options = "SeaPower.OptionsManager";

    private static bool replay;

    /// <summary>The sounds stand still now.</summary>
    public static bool Held { get; private set; }

    /// <summary>What this build lacks for it, or null.</summary>
    public static string Missing() =>
        new[] { (Voice, "Suspended"), (Radio, "Suspended"), (Options, "MuteSoundInPause") }
            .Where(m => !GameTypes.Has(m.Item1, m.Item2)).Select(m => $"the game has no {m.Item1}.{m.Item2}").FirstOrDefault();

    /// <summary>Every frame while the extra is on or sounds are held, after the game's state was read.</summary>
    public static void Tick(bool wanted)
    {
        SoundState s = KeelAudio.State;
        if (s.Replay)
        {
            replay = true;
            return;
        }
        bool hold = wanted && s.Paused && s.InMission;
        // Leaving the replay switches the voices on again, also in a mission that is still paused.
        if (hold == Held && !replay)
            return;
        replay = false;
        if (!hold && !Held)
            return;
        Held = hold;
        // Let go in a mission still paused (the box was unticked): the game's own option decides again.
        AudioListener.pause = hold || (s.Paused && s.InMission && GameTypes.Member(GameTypes.Single(Options), "MuteSoundInPause") is true);
        Suspend(Voice, hold);
        Suspend(Radio, hold);
        AudioHost.Current?.Player.Hold(hold);
    }

    private static void Suspend(string type, bool on)
    {
        FieldInfo field = GameTypes.Field(GameTypes.Get(type), "Suspended");
        field?.SetValue(null, on);
    }
}
