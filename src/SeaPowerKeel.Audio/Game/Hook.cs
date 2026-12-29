using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// One Harmony patch on one game method, found by name, and the sound points or game events it serves. Keel Audio holds no
/// reference to the game's DLL: a method a game build renamed or lacks makes only the names it serves unavailable.
/// </summary>
internal sealed class Hook
{
    private readonly string typeName, methodName;
    private readonly string[] argTypes;
    private readonly MethodInfo prefix, postfix;
    private readonly Action adopt;

    // argTypes: the target's parameter types by full name, or null when the name alone is unique.
    // adopt: runs once the hook is placed and registers what the game made before (a mod subscribing in a mission).
    public Hook(string typeName, string methodName, string[] argTypes, Type patches, string prefix, string postfix, string[] serves, Action adopt = null)
    {
        this.typeName = typeName;
        this.methodName = methodName;
        this.argTypes = argTypes;
        this.prefix = prefix == null ? null : patches.GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        this.postfix = postfix == null ? null : patches.GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        this.adopt = adopt;
        Serves = serves;
    }

    /// <summary>The sound point and game event names this hook is needed for.</summary>
    public string[] Serves { get; }

    /// <summary>Members the patch reads (type, member): a build that lacks one makes the hook unavailable, not silent.</summary>
    public (string type, string member)[] Needs { get; set; } = Array.Empty<(string, string)>();

    /// <summary>Null when the target is there, else why not.</summary>
    public string Missing { get; private set; }

    public bool Placed { get; private set; }

    public string Where => $"{typeName}.{methodName}";

    private MethodInfo target;

    /// <summary>Finds the target without patching it, so Keel knows at start what this build offers.</summary>
    public void Resolve()
    {
        Type type = GameTypes.Get(typeName);
        if (type == null)
        {
            Missing = $"the game has no {typeName}";
            return;
        }
        Type[] args = argTypes?.Select(GameTypes.Get).ToArray();
        if (args != null && args.Contains(null))
        {
            Missing = $"the game has no {Where}({string.Join(", ", argTypes)})";
            return;
        }
        // Declared on this type only: patching a base method found through a subclass would hook every other subclass too.
        try
        {
            const BindingFlags here = GameTypes.Any | BindingFlags.DeclaredOnly;
            target = args == null ? type.GetMethod(methodName, here) : type.GetMethod(methodName, here, null, args, null);
        }
        catch (AmbiguousMatchException)
        {
            target = null;
        }
        Missing = target == null ? $"the game has no {Where}" + (argTypes == null ? "" : $"({string.Join(", ", argTypes)})") : null;
        foreach ((string owner, string member) in Needs)
            if (Missing == null && !GameTypes.Has(owner, member))
                Missing = $"the game has no {owner}.{member}";
    }

    public void Place(Harmony harmony)
    {
        if (Placed || Missing != null)
            return;
        try
        {
            harmony.Patch(target, prefix == null ? null : new HarmonyMethod(prefix), postfix == null ? null : new HarmonyMethod(postfix));
            Placed = true;
        }
        catch (Exception ex)
        {
            Missing = $"{Where} could not be hooked: {ex.Message}";
            return;
        }
        try
        {
            adopt?.Invoke();
        }
        catch (Exception ex)
        {
            AudioPart.Host.Log.Warn($"Audio: what the game made before {Where} was hooked is not watched: {ex.Message}");
        }
    }
}
