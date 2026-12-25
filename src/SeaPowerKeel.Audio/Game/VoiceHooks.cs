using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// The game's spoken sound: crew and unit voice lines and mission radio sequences. Lines on air are read by the voice watcher
/// (Watchers.cs); these hooks see a line before the game queues it (Mute, Take over), its clips as it queues them (Replace),
/// and each radio message as its subtitle shows (all verbs, on the sequence player's source).
/// </summary>
internal static class VoiceHooks
{
    private const string Voice = "SeaPower.VoiceMessage", Radio = "SeaPower.RadioSequencePlayer";

    private static readonly MethodInfo copy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

    public static IEnumerable<Hook> Hooks()
    {
        Type me = typeof(VoiceHooks);
        string[] line = { SoundPoints.VoiceLine };
        yield return new Hook(Voice, "SubmitMessage",
            new[] { "System.String", "SeaPower.ObjectBase", "System.String", "System.Int32", "System.String", "System.Boolean", "System.Boolean" },
            me, nameof(Submitting), null, line);
        yield return new Hook(Voice, "AppendMessage", new[] { "System.String", "SeaPower.ObjectBase", "System.String", "System.Int32", "System.String" },
            me, nameof(Appending), null, line);
        yield return new Hook("SeaPower.WeaponBase", "LaunchVoiceover", Array.Empty<string>(), me, nameof(LaunchIn), nameof(LaunchOut), line);
        yield return new Hook(Voice, "QueueTransmission", null, me, nameof(Queued), null, line)
        {
            Needs = new[] { ("SeaPower.VoiceClipData", "_clip"), ("SeaPower.VoiceClipData", "_resourcePath") },
        };
        yield return new Hook("SeaPower.RadioSubtitlePresentation", "Show", new[] { "SeaPower.RadioMessageData" }, me, nameof(MessageShown), null,
            new[] { SoundPoints.RadioSequence })
        {
            Needs = new[] { (Radio, "_source"), (Radio, "_active"), (Radio, "_messageIndex"), ("SeaPower.RadioSequenceData", "Name"), ("SeaPower.RadioMessageData", "Text") },
        };
    }

    private static Component launching;     // the weapon whose launch call the game says right now

    private static void LaunchIn(object __instance) => launching = __instance as Component;

    private static void LaunchOut() => launching = null;

    // SubmitMessage(string clip, ObjectBase speaker, string nation, int number, string format, bool sequence, bool altitude):
    // every new line. False skips it: the game never queues it.
    private static bool Submitting(object[] __args) => Speak(__args, appended: false);

    // AppendMessage(string clip, ObjectBase speaker, string nation, int number, string format): a call added to the line before.
    private static bool Appending(object[] __args) => Speak(__args, appended: true);

    private static bool Speak(object[] a, bool appended)
    {
        const string name = SoundPoints.VoiceLine;
        if (!SoundRules.Mute.Wants(name) && !SoundRules.TakeOver.Wants(name))
            return true;
        try
        {
            var line = new VoiceLine
            {
                Key = a[0] as string,
                Nation = a[2] as string,
                Number = a[3] is int n ? n : -1,
                Format = a[4] as string ?? "",
                Appended = appended,
                Sequence = !appended && a.Length > 5 && a[5] is true,
                Altitude = !appended && a.Length > 6 && a[6] is true,
                Frame = Time.frameCount,
                Weapon = launching,
            };
            SourceTag tag = Tag(line, a[1] as Component);
            SoundEvent sound = SourceRegistry.Sound(tag, SoundEventKind.Queued, null, null);
            if (SoundRules.Takes(name, SoundVerb.Mute) && SoundRules.Mute.First(name, sound))
                return Skipped(tag);
            Action<TakenSound> taker = SoundRules.Takes(name, SoundVerb.TakeOver) ? SoundRules.TakeOver.First(name, sound) : null;
            if (taker == null)
                return true;
            var taken = new TakenSound(sound);
            taken.End();     // the game has nothing left to play: the mod speaks the line
            taker(taken);
            return Skipped(tag);
        }
        catch (Exception ex)
        {
            KeelAudio.Warn($"a voice line went to the game unchanged: a mod's rule threw ({ex.GetType().Name}: {ex.Message}).");
            return true;
        }
    }

    // The game never queues a skipped line, so its Queued report comes from here: observers still hear of it.
    private static bool Skipped(SourceTag tag)
    {
        SourceRegistry.Raise(tag, SoundEventKind.Queued, null, null, Where(tag));
        return false;
    }

    // QueueTransmission(string key, ObjectBase speaker, string nation, List<VoiceClipData> clips): the line as the game will play
    // it, or drop. The list is the game's fresh copy, so a clip a mod replaces is swapped in a copy of its definition.
    private static void Queued(object[] __args) => WeaponHooks.Guard("voice", () =>
    {
        var line = new VoiceLine { Key = __args[0] as string, Nation = __args[2] as string, Frame = Time.frameCount, Weapon = launching };
        SourceTag tag = Tag(line, __args[1] as Component);
        SourceRegistry.Raise(tag, SoundEventKind.Queued, null, null, Where(tag));
        if (SoundRules.Replace.Wants(SoundPoints.VoiceLine) && SoundRules.Takes(SoundPoints.VoiceLine, SoundVerb.Replace) && __args[3] is IList clips)
            ReplaceClips(tag, clips);
    });

    private static void ReplaceClips(SourceTag tag, IList clips)
    {
        for (int i = 0; i < clips.Count; i++)
        {
            object definition = clips[i];
            AudioClip clip = GameTypes.Member(definition, "_clip") as AudioClip;
            string path = GameTypes.Member(definition, "_resourcePath") as string;
            SoundEvent sound = SourceRegistry.Sound(tag, SoundEventKind.Queued, null, clip);
            sound.ClipName = clip != null ? clip.name : string.IsNullOrEmpty(path) ? null : Path.GetFileNameWithoutExtension(path);
            AudioClip replacement = SoundRules.Replace.First(SoundPoints.VoiceLine, sound);
            if (replacement == null)
                continue;
            object own = copy.Invoke(definition, null);
            Set(own, "_clip", replacement);
            Set(own, "_resourcePath", null);    // the game loads a clip by its path and would put its own back
            clips[i] = own;
        }
    }

    // RadioSubtitlePresentation.Show(RadioMessageData message): the sequence player sets this message's clip and plays it right after.
    private static void MessageShown(object[] __args) => WeaponHooks.Guard("radio", () =>
    {
        object player = GameTypes.Single(Radio);
        object message = __args[0];
        var said = new RadioMessage
        {
            Sequence = GameTypes.Member(GameTypes.Member(player, "_active"), "Name") as string,
            Index = GameTypes.Member(player, "_messageIndex") is int i ? i : 0,
            Speaker = GameTypes.Member(message, "SpeakerName") as string,
            Text = GameTypes.Member(message, "Text") as string,
            AudioFile = GameTypes.Member(message, "AudioClip") as string,
        };
        AudioHost.Registry.Retag(GameTypes.Source(player, "_source"), new SourceTag(SoundPoints.RadioSequence, null, GameBus.Voice, said.Sequence, said));
    });

    private static SourceTag Tag(VoiceLine line, Component speaker) => new(SoundPoints.VoiceLine, speaker, GameBus.Voice, line.Key, line);

    private static Vector3 Where(SourceTag tag) =>
        tag.Unit != null ? tag.Unit.transform.position : KeelAudio.State.Listener != null ? KeelAudio.State.Listener.position : Vector3.zero;

    private static void Set(object obj, string field, object value) => GameTypes.Field(obj.GetType(), field)?.SetValue(obj, value);
}
