using System;
using System.Reflection;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.Audio.Game;

/// <summary>Keel Audio as a part of Keel. Keel starts it before any mod, because mods use it from their first line.</summary>
internal sealed class AudioPart : IKeelPart
{
    /// <summary>What Keel lends; null outside the game (the offline checks).</summary>
    internal static IKeelHost Host { get; private set; }

    public string Id => "keel-audio";

    // Not the assembly's version: that one never changes, for the mods built against it.
    public Version Version { get; } = Version.Parse(typeof(AudioPart).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);

    public void Start(IKeelHost host)
    {
        Host = host;
        AudioBoot.Start(host);
    }
}
