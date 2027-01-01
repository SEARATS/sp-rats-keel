using HarmonyLib;
using SeapowerUI.ViewModels;

namespace PlayClock;

[HarmonyPatch(typeof(MainGameViewModel), nameof(MainGameViewModel.OnStart))]
internal static class MissionStartPatch
{
    private static void Postfix() => Plugin.MissionStarted();
}

// OnDestroy is private, so nameof does not reach it and the name is a text.
[HarmonyPatch(typeof(MainGameViewModel), "OnDestroy")]
internal static class MissionEndPatch
{
    private static void Postfix() => Plugin.MissionEnded();
}
