namespace SeaPowerKeel.Audio;

/// <summary>The parts of the game's sound. Each sound point belongs to one.</summary>
public enum SoundDomain
{
    /// <summary>Loops a unit makes while it exists: engines, props, flow, rotors, active sonar, land and sea life.</summary>
    Units,
    /// <summary>Loops of weapons in flight or in the water, launcher hatches, countermeasures.</summary>
    Weapons,
    /// <summary>One-shots and effect loops: guns, launches, explosions, hits, splashes, crashes, fires, sinking.</summary>
    Effects,
    /// <summary>The sea, the underwater ambience and the weather.</summary>
    Environment,
    /// <summary>Crew and unit voice lines, mission radio sequences.</summary>
    Voice,
    /// <summary>The game's music.</summary>
    Music,
    /// <summary>Sounds of the screens around the 3D view: message teletype, sensor filter click, editor audition, videos.</summary>
    Interface,
}

/// <summary>What a mod can do with a sound point. <see cref="SoundPoint.Supports"/> says which ones this Keel offers.</summary>
public enum SoundVerb
{
    /// <summary>Get an event when the sound starts, stops or changes.</summary>
    Observe,
    /// <summary>Give other clips for it.</summary>
    Replace,
    /// <summary>Silence it; the game's logic around it keeps running.</summary>
    Mute,
    /// <summary>Change its volume, pitch, distance curve, filter or bus.</summary>
    Shape,
    /// <summary>Add own sounds tied to it.</summary>
    Layer,
    /// <summary>Play it in the mod's own way: the game's source stays silent and hands over its state.</summary>
    TakeOver,
}

/// <summary>What happened to a sound.</summary>
public enum SoundEventKind
{
    /// <summary>The game put it in a queue (voice lines): it plays later or not at all.</summary>
    Queued,
    /// <summary>It started playing.</summary>
    Started,
    /// <summary>Its clip changed while it plays.</summary>
    Changed,
    /// <summary>It stopped, ended or its source went away.</summary>
    Stopped,
}
