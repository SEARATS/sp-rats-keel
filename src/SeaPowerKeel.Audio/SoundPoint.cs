using System;

namespace SeaPowerKeel.Audio;

/// <summary>
/// One sound of the game, by Keel's name for it (<see cref="SoundPoints"/>). The names stay the same on every game build; what
/// changes between builds is whether Keel can reach the sound there (<see cref="Available"/>).
/// </summary>
public sealed class SoundPoint
{
    internal SoundPoint(string name, SoundDomain domain, SoundVerb[] verbs, bool family = false)
    {
        Verbs = verbs;
        Name = name;
        Domain = domain;
        Family = family;
        Unavailable = "Keel Audio has not started.";
    }

    public string Name { get; }

    public SoundDomain Domain { get; }

    /// <summary>
    /// True for a point that stands for many sounds named below it from the game's data (<c>effect</c>: every effect class of
    /// effects.ini comes as <c>effect.&lt;class&gt;</c>).
    /// </summary>
    public bool Family { get; }

    /// <summary>True when Keel reaches this sound on the running game build.</summary>
    public bool Available => Unavailable == null;

    /// <summary>Why Keel cannot reach it on this build (a game part it needs is missing), or null when it can.</summary>
    public string Unavailable { get; internal set; }

    /// <summary>True when this Keel offers the verb for this point and the point is available.</summary>
    public bool Supports(SoundVerb verb) => Available && Array.IndexOf(Verbs, verb) >= 0;

    /// <summary>The verbs this Keel offers here, on a game build that has the point.</summary>
    public SoundVerb[] Verbs { get; }

    public override string ToString() => Name;
}
