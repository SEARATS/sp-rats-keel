namespace SeaPowerKeel.Loading;

/// <summary>
/// When Keel stops waiting for the game's start-up load screen: when it is done, or after <paramref name="limit"/> seconds of loading (a
/// load that hangs). Time next to an open box does not count, also not the time since the last look before it: the game can freeze for
/// minutes and then ask. After the answer it loads again, so the time starts anew. Kept apart from Unity so it can be tested offline.
/// </summary>
internal sealed class LoadScreenWait(double limit)
{
    private double loading, lastLook;
    private bool hadBox;

    /// <summary>One look at the load screen, <paramref name="now"/> seconds after the wait began: true when the wait is over.</summary>
    public bool Over(double now, bool done, bool box)
    {
        // The game itself says "Done" only once its boxes are closed: a box left behind after that must not hold the mods.
        if (done)
            return true;
        loading = box || hadBox ? 0 : loading + now - lastLook;
        lastLook = now;
        hadBox = box;
        return !box && loading >= limit;
    }
}
