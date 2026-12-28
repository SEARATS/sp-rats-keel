using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using SeaPowerKeel.Checks;
using UnityEngine.SceneManagement;

namespace SeaPowerKeel.Startup;

/// <summary>
/// The place in the game's start-up where Keel can ask for a mod profile: right after the game's own question whether to disable all
/// mods (<c>FileManager.CheckSafeMode</c>), before any data is read. The load screen waits there, and the game itself starts over from
/// there with another mod list, so Keel does it the same way.
/// </summary>
internal static class ProfileQuestion
{
    private static Func<IEnumerator> question;

    /// <summary>Hooks the game's step. Null when done, else why not. <paramref name="ask"/> runs once, and the load screen waits for it.</summary>
    public static string Install(Func<IEnumerator> ask)
    {
        try
        {
            MethodInfo step = AccessTools.Method(AccessTools.TypeByName("SeaPower.FileManager"), "CheckSafeMode");
            if (step == null || step.ReturnType != typeof(IEnumerator))
                return "the game's start-up check of the last start is not in this build";
            question = ask;
            new Harmony("dev.sewerlabs.seapowerkeel.profilequestion").Patch(step,
                postfix: new HarmonyMethod(typeof(ProfileQuestion).GetMethod(nameof(Postfix), BindingFlags.NonPublic | BindingFlags.Static)));
            return null;
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private static void Postfix(ref IEnumerator __result) => __result = Then(__result);

    private static IEnumerator Then(IEnumerator game)
    {
        while (game.MoveNext())
            yield return game.Current;
        // Taken before it runs: the game comes by here again when it starts over, and at each Reload in the Mods menu.
        IEnumerator ask = question?.Invoke();
        question = null;
        while (ask != null && ask.MoveNext())
            yield return ask.Current;
    }

    /// <summary>The game reads its mod list again and starts over, as after its own Disable All Mods.</summary>
    public static void StartOver()
    {
        object files = Reflected.Singleton("SeaPower.FileManager");
        AccessTools.Method(files.GetType(), "RefreshSearchDirectories").Invoke(files, null);
        Type ini = GameState.IniHandlerType;
        AccessTools.Method(ini, "invalidateCache", Type.EmptyTypes)?.Invoke(null, null);
        AccessTools.Method(ini, "invalidateModifierRegistry", Type.EmptyTypes)?.Invoke(null, null);
        SceneManager.LoadScene(0);
    }
}
